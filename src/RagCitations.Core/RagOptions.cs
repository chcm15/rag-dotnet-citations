using System.Globalization;

namespace RagCitations.Core;

/// <summary>
/// Runtime settings. Every value has an offline default; the LLM settings are optional.
/// </summary>
public sealed record RagOptions
{
    public string DocsDir { get; init; } = Path.Combine("data", "docs");
    public string DbPath { get; init; } = "rag.db";
    public int TopK { get; init; } = 4;

    /// <summary>Below this cosine score for the best chunk, the engine abstains.</summary>
    public double MinScore { get; init; } = 0.15;

    public int ChunkMaxChars { get; init; } = 800;
    public int ChunkOverlapChars { get; init; } = 150;

    public string? LlmBaseUrl { get; init; }
    public string? LlmApiKey { get; init; }
    public string? LlmModel { get; init; }
    public string? LlmEmbeddingModel { get; init; }

    public bool UseRemoteChat => !string.IsNullOrWhiteSpace(LlmBaseUrl) && !string.IsNullOrWhiteSpace(LlmModel);
    public bool UseRemoteEmbeddings => !string.IsNullOrWhiteSpace(LlmBaseUrl) && !string.IsNullOrWhiteSpace(LlmEmbeddingModel);

    /// <summary>
    /// Builds options from key/value settings (environment variables or IConfiguration).
    /// Empty values fall back to the defaults.
    /// </summary>
    public static RagOptions FromSettings(Func<string, string?> read)
    {
        string? Get(string key) => string.IsNullOrWhiteSpace(read(key)) ? null : read(key)!.Trim();

        var defaults = new RagOptions();
        return new RagOptions
        {
            DocsDir = Get("RAG_DOCS_DIR") ?? defaults.DocsDir,
            DbPath = Get("RAG_DB_PATH") ?? defaults.DbPath,
            TopK = Get("RAG_TOP_K") is { } k ? int.Parse(k, CultureInfo.InvariantCulture) : defaults.TopK,
            MinScore = Get("RAG_MIN_SCORE") is { } s ? double.Parse(s, CultureInfo.InvariantCulture) : defaults.MinScore,
            LlmBaseUrl = Get("LLM_BASE_URL"),
            LlmApiKey = Get("LLM_API_KEY"),
            LlmModel = Get("LLM_MODEL"),
            LlmEmbeddingModel = Get("LLM_EMBEDDING_MODEL"),
        };
    }
}
