using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace RagCitations.Core;

/// <summary>
/// Picks the providers. Offline by default; an OpenAI compatible endpoint is used only when
/// LLM_BASE_URL plus LLM_MODEL (chat) or LLM_EMBEDDING_MODEL (embeddings) are set.
/// </summary>
public static class RagFactory
{
    /// <param name="chatOverride">Replaces the configured chat client (used by tests).</param>
    public static RagEngine CreateEngine(RagOptions options, IChatClient? chatOverride = null)
    {
        var statistics = new CorpusStatistics();

        IEmbeddingGenerator<string, Embedding<float>> embedder = options.UseRemoteEmbeddings
            ? CreateOpenAIClient(options).GetEmbeddingClient(options.LlmEmbeddingModel).AsIEmbeddingGenerator()
            : new HashingEmbeddingGenerator(statistics);

        var chat = chatOverride ?? (options.UseRemoteChat
            ? CreateOpenAIClient(options).GetChatClient(options.LlmModel).AsIChatClient()
            : new ExtractiveChatClient(statistics));

        return new RagEngine(options, embedder, chat, new SqliteVectorStore(options.DbPath), statistics);
    }

    private static OpenAIClient CreateOpenAIClient(RagOptions options)
    {
        // Local servers often need no key, but the client requires a non-empty credential.
        var key = string.IsNullOrWhiteSpace(options.LlmApiKey) ? "not-set" : options.LlmApiKey;
        return new OpenAIClient(new ApiKeyCredential(key), new OpenAIClientOptions { Endpoint = new Uri(options.LlmBaseUrl!) });
    }
}
