using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace RagCitations.Core;

/// <summary>
/// Offline <see cref="IChatClient"/>. It reads the numbered sources from the same prompt a real
/// model would receive and answers with <see cref="ExtractiveAnswerer"/>. Deterministic, no network.
/// </summary>
public sealed class ExtractiveChatClient(CorpusStatistics? statistics = null) : IChatClient
{
    private static readonly ChatClientMetadata Metadata = new("local-extractive", null, "extractive");

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var answer = RagPrompt.NotFoundAnswer;
        foreach (var message in messages.Where(m => m.Role == ChatRole.User))
        {
            if (RagPrompt.TryParse(message.Text, out var question, out var sources))
            {
                answer = ExtractiveAnswerer.Compose(question, sources, statistics);
                break;
            }
        }

        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)) { ModelId = Metadata.DefaultModelId });
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(ChatClientMetadata) ? Metadata
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }
}
