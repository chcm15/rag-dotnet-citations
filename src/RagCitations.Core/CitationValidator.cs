using System.Text.RegularExpressions;

namespace RagCitations.Core;

/// <summary>Result of checking the [n] markers of an answer against the retrieved sources.</summary>
/// <param name="Valid">Cited source numbers that exist, in order of first appearance.</param>
/// <param name="Invalid">Cited numbers that do not match any retrieved source.</param>
public sealed record CitationCheck(IReadOnlyList<int> Valid, IReadOnlyList<int> Invalid)
{
    public bool HasCitations => Valid.Count + Invalid.Count > 0;

    /// <summary>An answer is valid when it cites at least one source and every citation exists.</summary>
    public bool IsValid => Valid.Count > 0 && Invalid.Count == 0;

    public string? Problem =>
        !HasCitations ? "a resposta não tem citações"
        : Invalid.Count > 0 ? "citações sem fonte correspondente: " + string.Join(", ", Invalid.Select(n => $"[{n}]"))
        : null;
}

public static partial class CitationValidator
{
    /// <summary>Accepts [1], [12] and grouped forms such as [1, 2].</summary>
    public static CitationCheck Check(string answer, int sourceCount)
    {
        var valid = new List<int>();
        var invalid = new List<int>();

        foreach (Match match in MarkerPattern().Matches(answer))
        {
            foreach (var part in match.Groups[1].Value.Split(','))
            {
                var number = int.Parse(part.Trim());
                var target = number >= 1 && number <= sourceCount ? valid : invalid;
                if (!target.Contains(number))
                {
                    target.Add(number);
                }
            }
        }

        return new CitationCheck(valid, invalid);
    }

    [GeneratedRegex(@"\[(\d{1,6}(?:\s*,\s*\d{1,6})*)\]")]
    private static partial Regex MarkerPattern();
}
