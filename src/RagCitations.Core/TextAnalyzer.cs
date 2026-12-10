using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RagCitations.Core;

/// <summary>
/// Portuguese text helpers shared by the local embedding generator and the extractive answerer.
/// </summary>
public static partial class TextAnalyzer
{
    /// <summary>Terms are cut to this many characters: a crude stemmer that groups "emprestimo", "emprestar" and "emprestado".</summary>
    private const int StemLength = 5;

    private static readonly HashSet<string> StopWords = new[]
    {
        "a", "à", "ao", "aos", "as", "às", "o", "os", "um", "uma", "uns", "umas",
        "de", "da", "das", "do", "dos", "em", "na", "nas", "no", "nos", "num", "numa",
        "por", "pela", "pelas", "pelo", "pelos", "para", "pra", "com", "sem", "sob", "sobre",
        "e", "ou", "mas", "nem", "que", "se", "qual", "quais", "quem", "quanto", "quanta", "quantos", "quantas",
        "como", "quando", "onde", "porque", "eu", "você", "voce", "vocês", "ele", "ela", "eles", "elas",
        "nós", "me", "te", "lhe", "meu", "minha", "meus", "minhas", "seu", "sua", "seus", "suas",
        "este", "esta", "estes", "estas", "esse", "essa", "esses", "essas", "isso", "isto",
        "aquele", "aquela", "ser", "é", "são", "foi", "era", "está", "estão", "estar", "fica", "ficam",
        "ter", "tem", "têm", "tenho", "há", "haver", "posso", "pode", "podem", "faço", "fazer", "faz",
        "devo", "deve", "devem", "preciso", "precisa", "mais", "menos", "muito", "já", "não", "sim",
        "também", "só", "até", "depois", "antes", "cada", "outro", "outra", "todo", "toda", "todos", "todas",
    }.Select(Fold).ToHashSet(StringComparer.Ordinal);

    /// <summary>Lowercase and strip accents, so "Empréstimo" and "emprestimo" match.</summary>
    public static string Fold(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Normalized, stemmed terms without stop words.</summary>
    public static List<string> Terms(string text)
    {
        var terms = new List<string>();
        foreach (Match match in WordPattern().Matches(Fold(text)))
        {
            var word = match.Value;
            if (word.Length < 2 || StopWords.Contains(word))
            {
                continue;
            }

            terms.Add(Stem(word));
        }

        return terms;
    }

    public static string Stem(string word)
    {
        if (word.All(char.IsAsciiDigit))
        {
            return word;
        }

        if (word.EndsWith("oes", StringComparison.Ordinal))
        {
            word = word[..^3] + "ao"; // devolucoes -> devolucao
        }
        else if (word.Length > 3 && word.EndsWith('s'))
        {
            word = word[..^1]; // livros -> livro
        }

        return word.Length > StemLength ? word[..StemLength] : word;
    }

    /// <summary>Splits text into sentences, also breaking on line ends and removing list markers.</summary>
    public static List<string> SplitSentences(string text)
    {
        var sentences = new List<string>();
        foreach (var rawLine in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = ListMarkerPattern().Replace(rawLine.Trim(), "");
            foreach (var sentence in SentenceEndPattern().Split(line))
            {
                if (sentence.Trim() is { Length: > 0 } trimmed)
                {
                    sentences.Add(trimmed);
                }
            }
        }

        return sentences;
    }

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"^([-*+]|\d+[.)])\s+")]
    private static partial Regex ListMarkerPattern();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEndPattern();
}
