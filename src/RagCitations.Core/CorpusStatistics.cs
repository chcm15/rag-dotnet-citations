namespace RagCitations.Core;

/// <summary>
/// Document frequency of each term over the indexed chunks. The engine fits it on ingestion and
/// when it loads an index; the local embedding generator and the extractive answerer read it to
/// give rare terms more weight than common ones.
/// </summary>
public sealed class CorpusStatistics
{
    private sealed record Snapshot(Dictionary<string, int> DocumentFrequency, int DocumentCount);

    private volatile Snapshot _snapshot = new([], 0);

    public int DocumentCount => _snapshot.DocumentCount;

    public void Fit(IEnumerable<string> documents)
    {
        var frequency = new Dictionary<string, int>(StringComparer.Ordinal);
        var count = 0;
        foreach (var document in documents)
        {
            count++;
            foreach (var term in TextAnalyzer.Terms(document).Distinct())
            {
                frequency[term] = frequency.GetValueOrDefault(term) + 1;
            }
        }

        _snapshot = new Snapshot(frequency, count);
    }

    /// <summary>Smoothed inverse document frequency. Returns 1 for every term before <see cref="Fit"/>.</summary>
    public double Idf(string term)
    {
        var snapshot = _snapshot;
        return Math.Log((snapshot.DocumentCount + 1.0) / (snapshot.DocumentFrequency.GetValueOrDefault(term) + 1.0)) + 1.0;
    }
}
