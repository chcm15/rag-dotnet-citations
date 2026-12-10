using RagCitations.Core;

namespace RagCitations.Tests;

public class ChunkerTests
{
    [Fact]
    public void Splits_by_headings_and_keeps_the_heading_path()
    {
        const string markdown = """
            # Regulamento

            Texto de abertura.

            ## Prazos

            Livros ficam 14 dias.

            ### Renovação

            Cada item pode ser renovado duas vezes.

            ## Reservas

            Cada leitor pode ter duas reservas.
            """;

        var chunks = new MarkdownChunker().Split("regras.md", markdown);

        string[] expectedSections = ["Regulamento", "Regulamento > Prazos", "Regulamento > Prazos > Renovação", "Regulamento > Reservas"];
        Assert.Equal(expectedSections, chunks.Select(c => c.Section));
        Assert.Equal([0, 1, 2, 3], chunks.Select(c => c.Position));
        Assert.All(chunks, c => Assert.Equal("regras.md", c.File));
        Assert.Equal("Livros ficam 14 dias.", chunks[1].Text);
    }

    [Fact]
    public void Skips_sections_without_text()
    {
        var chunks = new MarkdownChunker().Split("a.md", "# Título\n\n## Vazia\n\n## Cheia\n\nTexto da seção.");

        var chunk = Assert.Single(chunks);
        Assert.Equal("Título > Cheia", chunk.Section);
    }

    [Fact]
    public void Long_section_is_split_within_the_limit_and_chunks_overlap()
    {
        var sentences = Enumerable.Range(1, 20)
            .Select(i => $"Frase número {i:00} com algumas palavras para ocupar espaço.")
            .ToList();
        var markdown = "# Seção\n\n" + string.Join(" ", sentences);

        var chunks = new MarkdownChunker(maxChars: 200, overlapChars: 60).Split("longo.md", markdown);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 200, $"Trecho com {c.Text.Length} caracteres."));
        for (var i = 1; i < chunks.Count; i++)
        {
            var previousLast = chunks[i - 1].Text.Split('\n')[^1];
            var currentFirst = chunks[i].Text.Split('\n')[0];
            Assert.Equal(previousLast, currentFirst);
        }

        var allText = string.Join('\n', chunks.Select(c => c.Text));
        Assert.All(sentences, s => Assert.Contains(s, allText));
    }

    [Fact]
    public void Sentence_longer_than_the_limit_is_cut_at_word_boundaries()
    {
        var words = Enumerable.Range(1, 60).Select(i => $"palavra{i}").ToList();
        var markdown = "# Seção\n\n" + string.Join(" ", words);

        var chunks = new MarkdownChunker(maxChars: 100, overlapChars: 0).Split("longo.md", markdown);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 100));
        var rebuilt = string.Join(" ", chunks.Select(c => c.Text.Replace('\n', ' ')));
        Assert.Equal(string.Join(" ", words), rebuilt);
    }

    [Fact]
    public void Corpus_chunks_respect_the_limit_and_carry_their_source()
    {
        var chunker = new MarkdownChunker(maxChars: 800, overlapChars: 150);
        var files = Directory.GetFiles(TestData.DocsDir, "*.md");

        var chunks = files.SelectMany(f => chunker.Split(Path.GetFileName(f), File.ReadAllText(f))).ToList();

        Assert.Equal(8, files.Length);
        Assert.All(chunks, c =>
        {
            Assert.InRange(c.Text.Length, 1, 800);
            Assert.EndsWith(".md", c.File);
            Assert.False(string.IsNullOrWhiteSpace(c.Section));
        });
    }
}
