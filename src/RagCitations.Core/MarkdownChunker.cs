using System.Text.RegularExpressions;

namespace RagCitations.Core;

/// <summary>A piece of a source document, with enough metadata to cite it.</summary>
/// <param name="File">Source file name, for example "03-emprestimos.md".</param>
/// <param name="Section">Heading path, for example "Empréstimo de itens > Renovação".</param>
/// <param name="Position">Order of the chunk inside its file, starting at 0.</param>
/// <param name="Text">Chunk body, one sentence per line.</param>
public sealed record TextChunk(string File, string Section, int Position, string Text)
{
    /// <summary>Text sent to the embedding model. The heading path adds context the body may lack.</summary>
    public string EmbeddingText => $"{Section}\n{Text}";
}

/// <summary>
/// Splits markdown by headings. Sections longer than the limit are packed sentence by sentence
/// into several chunks, and each new chunk repeats the last sentences of the previous one.
/// </summary>
public sealed partial class MarkdownChunker
{
    private readonly int _maxChars;
    private readonly int _overlapChars;

    public MarkdownChunker(int maxChars = 800, int overlapChars = 150)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 50);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapChars);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(overlapChars, maxChars);
        _maxChars = maxChars;
        _overlapChars = overlapChars;
    }

    public List<TextChunk> Split(string fileName, string markdown)
    {
        var chunks = new List<TextChunk>();
        var headings = new List<(int Level, string Text)>();
        var body = new List<string>();

        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var heading = HeadingPattern().Match(line);
            if (!heading.Success)
            {
                body.Add(line);
                continue;
            }

            AddSection(chunks, fileName, SectionPath(fileName, headings), body);
            body.Clear();

            var level = heading.Groups[1].Value.Length;
            headings.RemoveAll(h => h.Level >= level);
            headings.Add((level, heading.Groups[2].Value.Trim()));
        }

        AddSection(chunks, fileName, SectionPath(fileName, headings), body);
        return chunks;
    }

    private static string SectionPath(string fileName, List<(int Level, string Text)> headings) =>
        headings.Count == 0
            ? Path.GetFileNameWithoutExtension(fileName)
            : string.Join(" > ", headings.Select(h => h.Text));

    private void AddSection(List<TextChunk> chunks, string fileName, string section, List<string> body)
    {
        var units = TextAnalyzer.SplitSentences(string.Join('\n', body))
            .SelectMany(SplitLongSentence)
            .ToList();

        var current = new List<string>();
        foreach (var unit in units)
        {
            if (current.Count > 0 && Length(current) + 1 + unit.Length > _maxChars)
            {
                chunks.Add(new TextChunk(fileName, section, chunks.Count, string.Join('\n', current)));
                current = OverlapTail(current);
                if (Length(current) + 1 + unit.Length > _maxChars)
                {
                    current.Clear();
                }
            }

            current.Add(unit);
        }

        if (current.Count > 0)
        {
            chunks.Add(new TextChunk(fileName, section, chunks.Count, string.Join('\n', current)));
        }
    }

    /// <summary>Last sentences of a chunk whose total length fits in the overlap budget.</summary>
    private List<string> OverlapTail(List<string> units)
    {
        var tail = new List<string>();
        for (var i = units.Count - 1; i >= 0; i--)
        {
            if (Length(tail) + units[i].Length + (tail.Count > 0 ? 1 : 0) > _overlapChars)
            {
                break;
            }

            tail.Insert(0, units[i]);
        }

        return tail;
    }

    /// <summary>A sentence longer than the limit is cut at word boundaries.</summary>
    private IEnumerable<string> SplitLongSentence(string sentence)
    {
        if (sentence.Length <= _maxChars)
        {
            yield return sentence;
            yield break;
        }

        var piece = new List<string>();
        foreach (var word in sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (piece.Count > 0 && Length(piece) + 1 + word.Length > _maxChars)
            {
                yield return string.Join(' ', piece);
                piece.Clear();
            }

            piece.Add(word.Length > _maxChars ? word[.._maxChars] : word);
        }

        if (piece.Count > 0)
        {
            yield return string.Join(' ', piece);
        }
    }

    private static int Length(List<string> units) =>
        units.Count == 0 ? 0 : units.Sum(u => u.Length) + units.Count - 1;

    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*\s*$")]
    private static partial Regex HeadingPattern();
}
