namespace RagCitations.Core;

/// <summary>
/// Builds an answer without an LLM: picks source sentences that cover the question terms and
/// appends the source number to each one. Used as the offline default and as the fallback when
/// an LLM answer fails citation validation.
/// </summary>
public static class ExtractiveAnswerer
{
    public static string Compose(
        string question,
        IReadOnlyList<PromptSource> sources,
        CorpusStatistics? statistics = null,
        int maxSentences = 3)
    {
        var candidates = new List<(string Sentence, int Source, HashSet<string> Terms)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            foreach (var sentence in TextAnalyzer.SplitSentences(source.Text))
            {
                // Overlapping chunks repeat sentences; keep only the first occurrence.
                if (seen.Add(TextAnalyzer.Fold(sentence)))
                {
                    candidates.Add((sentence, source.Number, TextAnalyzer.Terms(sentence).ToHashSet(StringComparer.Ordinal)));
                }
            }
        }

        if (candidates.Count == 0)
        {
            return RagPrompt.NotFoundAnswer;
        }

        // Greedy coverage: each step takes the sentence that adds the most weight of question terms
        // not covered yet. Rare terms weigh more (IDF), and ties go to the better ranked source.
        // A further sentence must add at least 70% of the first one's weight, which keeps
        // sentences that only share a stray word out of the answer.
        var uncovered = TextAnalyzer.Terms(question).ToHashSet(StringComparer.Ordinal);
        double Gain(HashSet<string> terms) => terms.Where(uncovered.Contains).Sum(t => statistics?.Idf(t) ?? 1.0);

        var picked = new List<(string Sentence, int Source)>();
        double firstGain = 0;
        while (picked.Count < maxSentences && candidates.Count > 0)
        {
            var best = candidates.MaxBy(c => Gain(c.Terms));
            var gain = Gain(best.Terms);
            if (picked.Count == 0)
            {
                firstGain = gain;
            }
            else if (gain < firstGain * 0.7 || gain == 0)
            {
                break;
            }

            picked.Add((best.Sentence, best.Source));
            uncovered.ExceptWith(best.Terms);
            candidates.Remove(best);
        }

        return string.Join(" ", picked.Select(p => $"{p.Sentence.TrimEnd('.', ';', ':', ' ')} [{p.Source}]."));
    }
}
