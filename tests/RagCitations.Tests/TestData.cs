using Microsoft.Extensions.AI;
using RagCitations.Core;

namespace RagCitations.Tests;

internal static class TestData
{
    public static string DocsDir => Path.Combine(AppContext.BaseDirectory, "data", "docs");

    public static EvalSet Eval { get; } = EvalSet.Load(Path.Combine(AppContext.BaseDirectory, "data", "eval", "perguntas.json"));

    /// <summary>A fresh database file under the test output folder (bin/), one per fixture.</summary>
    public static string NewDbPath() => Path.Combine(AppContext.BaseDirectory, "test-dbs", $"{Guid.NewGuid():N}.db");

    /// <summary>
    /// Offline options built explicitly, never from the environment, so tests cannot reach a real
    /// LLM even when the machine has LLM_* variables set.
    /// </summary>
    public static RagOptions OfflineOptions(string dbPath, double? minScore = null) => new()
    {
        DocsDir = DocsDir,
        DbPath = dbPath,
        MinScore = minScore ?? new RagOptions().MinScore,
        LlmBaseUrl = null,
        LlmApiKey = null,
        LlmModel = null,
        LlmEmbeddingModel = null,
    };

    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover temp file is harmless.
        }
    }
}

/// <summary>Builds the index once per test class, in a temporary SQLite file.</summary>
public sealed class IndexedCorpusFixture : IAsyncLifetime
{
    public string DbPath { get; } = TestData.NewDbPath();

    public RagEngine Engine { get; private set; } = null!;

    public IngestResult Ingest { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Engine = RagFactory.CreateEngine(TestData.OfflineOptions(DbPath));
        Ingest = await Engine.IngestAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A new engine over the same index, with a scripted chat client or another threshold.</summary>
    public RagEngine CreateEngine(IChatClient? chat = null, double? minScore = null)
    {
        var engine = RagFactory.CreateEngine(TestData.OfflineOptions(DbPath, minScore), chat);
        Assert.True(engine.TryLoadIndex(out var problem), problem);
        return engine;
    }

    public ValueTask DisposeAsync()
    {
        TestData.TryDelete(DbPath);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Fake chat client that returns pre-defined replies, one per call, and counts the calls.</summary>
public sealed class ScriptedChatClient(params string[] replies) : IChatClient
{
    public int Calls { get; private set; }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var reply = replies[Math.Min(Calls, replies.Length - 1)];
        Calls++;
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
