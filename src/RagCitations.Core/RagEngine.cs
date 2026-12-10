using Microsoft.Extensions.AI;

namespace RagCitations.Core;

public sealed record IngestResult(int Files, int Chunks, string EmbeddingModel);

/// <summary>A retrieved chunk with its rank number (as used in [n]) and cosine score.</summary>
public sealed record SourceInfo(int Number, string File, string Section, int Position, double Score);

public sealed record AskResult(
    string Question,
    string Answer,
    bool Abstained,
    string Mode,
    IReadOnlyList<SourceInfo> Citations,
    IReadOnlyList<SourceInfo> Sources,
    double MinScore,
    IReadOnlyList<string> Warnings);

/// <summary>How the final answer was produced.</summary>
public static class AnswerModes
{
    public const string Generated = "generated";
    public const string GeneratedAfterRetry = "generated-after-retry";
    public const string ExtractiveFallback = "extractive-fallback";
    public const string AbstainedLowScore = "abstained-low-score";
    public const string AbstainedByModel = "abstained-by-model";
}

/// <summary>
/// The RAG pipeline: ingestion (chunk, embed, store) and questions
/// (retrieve, abstain or generate, validate citations, retry or fall back).
/// </summary>
public sealed class RagEngine
{
    private readonly RagOptions _options;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embedder;
    private readonly IChatClient _chat;
    private readonly SqliteVectorStore _store;
    private readonly CorpusStatistics _statistics;
    private bool _ready;

    /// <param name="statistics">
    /// Term statistics refreshed from the indexed chunks. Pass the same instance given to the local
    /// embedding generator and extractive client, as <see cref="RagFactory"/> does.
    /// </param>
    public RagEngine(
        RagOptions options,
        IEmbeddingGenerator<string, Embedding<float>> embedder,
        IChatClient chat,
        SqliteVectorStore store,
        CorpusStatistics statistics)
    {
        _options = options;
        _embedder = embedder;
        _chat = chat;
        _store = store;
        _statistics = statistics;
    }

    public string EmbeddingModel =>
        _embedder.GetService<EmbeddingGeneratorMetadata>() is { } m ? $"{m.ProviderName}/{m.DefaultModelId}" : "unknown";

    public string ChatModel =>
        _chat.GetService<ChatClientMetadata>() is { } m ? $"{m.ProviderName}/{m.DefaultModelId}" : "unknown";

    public async Task<IngestResult> IngestAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_options.DocsDir))
        {
            throw new DirectoryNotFoundException($"Pasta de documentos não encontrada: {Path.GetFullPath(_options.DocsDir)}");
        }

        var chunker = new MarkdownChunker(_options.ChunkMaxChars, _options.ChunkOverlapChars);
        var files = Directory.GetFiles(_options.DocsDir, "*.md").Order(StringComparer.Ordinal).ToList();
        var chunks = files
            .SelectMany(path => chunker.Split(Path.GetFileName(path), File.ReadAllText(path)))
            .ToList();

        // Fitted before embedding: the local generator weighs terms by these statistics.
        _statistics.Fit(chunks.Select(c => c.EmbeddingText));

        var items = new List<StoredChunk>();
        foreach (var batch in chunks.Chunk(64))
        {
            var embeddings = await _embedder.GenerateAsync(batch.Select(c => c.EmbeddingText), cancellationToken: cancellationToken);
            items.AddRange(batch.Zip(embeddings, (chunk, embedding) => new StoredChunk(chunk, embedding.Vector.ToArray())));
        }

        _store.ReplaceAll(items, EmbeddingModel);
        _ready = true;
        return new IngestResult(files.Count, items.Count, EmbeddingModel);
    }

    /// <summary>Loads an existing index. Fails when it is empty or was built with another embedding model.</summary>
    public bool TryLoadIndex(out string problem)
    {
        problem = "";
        var items = _store.LoadAll();
        if (items.Count == 0)
        {
            problem = "O índice está vazio. Rode a ingestão primeiro.";
            return false;
        }

        var storedModel = _store.GetEmbeddingModel();
        if (storedModel != EmbeddingModel)
        {
            problem = $"O índice foi criado com '{storedModel}', mas o modelo de embeddings atual é '{EmbeddingModel}'. Rode a ingestão de novo.";
            return false;
        }

        // Same texts as in the ingestion, so query vectors match the stored ones.
        _statistics.Fit(items.Select(i => i.Chunk.EmbeddingText));
        _ready = true;
        return true;
    }

    /// <summary>Embeds the question and returns the most similar chunks, best first.</summary>
    public async Task<List<ScoredChunk>> RetrieveAsync(string question, int topK, CancellationToken cancellationToken = default)
    {
        if (!_ready && !TryLoadIndex(out var problem))
        {
            throw new InvalidOperationException(problem);
        }

        var queryVector = await _embedder.GenerateVectorAsync(question, cancellationToken: cancellationToken);
        return _store.Search(queryVector.Span, topK);
    }

    public async Task<AskResult> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        question = question.ReplaceLineEndings(" ").Trim();
        var hits = await RetrieveAsync(question, _options.TopK, cancellationToken);
        var sources = hits
            .Select((hit, i) => new SourceInfo(i + 1, hit.Chunk.File, hit.Chunk.Section, hit.Chunk.Position, Math.Round(hit.Score, 4)))
            .ToList();
        var warnings = new List<string>();

        if (hits.Count == 0 || hits[0].Score < _options.MinScore)
        {
            return Abstain(question, sources, AnswerModes.AbstainedLowScore, warnings);
        }

        var promptSources = hits
            .Select((hit, i) => new PromptSource(i + 1, hit.Chunk.File, hit.Chunk.Section, hit.Chunk.Text))
            .ToList();
        var messages = RagPrompt.Build(question, promptSources);

        var answer = await GenerateAsync(messages, cancellationToken);
        if (IsNotFound(answer))
        {
            return Abstain(question, sources, AnswerModes.AbstainedByModel, warnings);
        }

        var mode = AnswerModes.Generated;
        var check = CitationValidator.Check(answer, sources.Count);
        if (!check.IsValid)
        {
            // One retry: show the model its answer and what was wrong with it.
            warnings.Add($"Primeira resposta rejeitada: {check.Problem}.");
            messages.Add(new ChatMessage(ChatRole.Assistant, answer));
            messages.Add(new ChatMessage(ChatRole.User, RagPrompt.Correction(check, sources.Count)));

            answer = await GenerateAsync(messages, cancellationToken);
            if (IsNotFound(answer))
            {
                return Abstain(question, sources, AnswerModes.AbstainedByModel, warnings);
            }

            mode = AnswerModes.GeneratedAfterRetry;
            check = CitationValidator.Check(answer, sources.Count);
        }

        if (!check.IsValid)
        {
            warnings.Add($"Segunda resposta rejeitada: {check.Problem}. Usando a resposta extrativa.");
            answer = ExtractiveAnswerer.Compose(question, promptSources, _statistics);
            mode = AnswerModes.ExtractiveFallback;
            check = CitationValidator.Check(answer, sources.Count);
        }

        var citations = check.Valid.Select(n => sources[n - 1]).ToList();
        return new AskResult(question, answer, false, mode, citations, sources, _options.MinScore, warnings);
    }

    private async Task<string> GenerateAsync(List<ChatMessage> messages, CancellationToken cancellationToken)
    {
        var response = await _chat.GetResponseAsync(messages, cancellationToken: cancellationToken);
        return response.Text.Trim();
    }

    private static bool IsNotFound(string answer) =>
        TextAnalyzer.Fold(answer).TrimEnd('.', ' ') == TextAnalyzer.Fold(RagPrompt.NotFoundAnswer).TrimEnd('.', ' ');

    private AskResult Abstain(string question, List<SourceInfo> sources, string mode, List<string> warnings) =>
        new(question, RagPrompt.NotFoundAnswer, true, mode, [], sources, _options.MinScore, warnings);
}
