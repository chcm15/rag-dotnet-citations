using Microsoft.Extensions.AI;

namespace RagCitations.Core;

/// <summary>
/// Offline, deterministic embedding generator. Each stemmed term is hashed into a fixed number of
/// buckets (the "hashing trick"), weighted by TF/IDF and the vector is L2-normalized.
/// It only captures word overlap, not meaning, which is enough for a small corpus and for tests.
/// </summary>
public sealed class HashingEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public const int DefaultDimensions = 2048;

    private readonly int _dimensions;
    private readonly CorpusStatistics? _statistics;
    private readonly EmbeddingGeneratorMetadata _metadata;

    /// <param name="statistics">Source of IDF weights. Without it, every term weighs the same.</param>
    /// <param name="dimensions">Vector size. More buckets mean fewer hash collisions.</param>
    public HashingEmbeddingGenerator(CorpusStatistics? statistics = null, int dimensions = DefaultDimensions)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dimensions, 16);
        _statistics = statistics;
        _dimensions = dimensions;
        _metadata = new EmbeddingGeneratorMetadata("local-hashing", null, $"hashing-tfidf-{dimensions}", dimensions);
    }

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var embeddings = values.Select(v => new Embedding<float>(Embed(v)) { ModelId = _metadata.DefaultModelId });
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings));
    }

    public float[] Embed(string text)
    {
        var vector = new float[_dimensions];
        foreach (var term in TextAnalyzer.Terms(text).GroupBy(t => t, StringComparer.Ordinal))
        {
            var (bucket, sign) = Hash(term.Key);
            var termFrequency = 1.0 + Math.Log(term.Count());
            var idf = _statistics?.Idf(term.Key) ?? 1.0;
            vector[bucket] += (float)(sign * termFrequency * idf);
        }

        var norm = Math.Sqrt(vector.Sum(v => (double)v * v));
        if (norm > 0)
        {
            for (var i = 0; i < vector.Length; i++)
            {
                vector[i] = (float)(vector[i] / norm);
            }
        }

        return vector;
    }

    /// <summary>FNV-1a hash: low bits pick the bucket, the top bit picks the sign to reduce collision bias.</summary>
    private (int Bucket, int Sign) Hash(string term)
    {
        var hash = 2166136261u;
        foreach (var c in term)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return ((int)(hash % (uint)_dimensions), (hash >> 31) == 0 ? 1 : -1);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is not null ? null
        : serviceType == typeof(EmbeddingGeneratorMetadata) ? _metadata
        : serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose()
    {
    }
}
