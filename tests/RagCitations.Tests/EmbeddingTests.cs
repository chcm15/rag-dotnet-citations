using RagCitations.Core;

namespace RagCitations.Tests;

public class EmbeddingTests
{
    private readonly HashingEmbeddingGenerator _generator = new();

    [Fact]
    public void Same_text_gives_the_same_unit_vector()
    {
        var first = _generator.Embed("O prazo de empréstimo de livros é de 14 dias.");
        var second = _generator.Embed("O prazo de empréstimo de livros é de 14 dias.");

        Assert.Equal(first, second);
        Assert.Equal(1.0, Math.Sqrt(first.Sum(v => (double)v * v)), precision: 5);
    }

    [Fact]
    public void Accents_and_case_do_not_change_the_vector()
    {
        Assert.Equal(_generator.Embed("Empréstimo de LIVROS"), _generator.Embed("emprestimo de livros"));
    }

    [Fact]
    public void Related_texts_score_higher_than_unrelated_ones()
    {
        var question = _generator.Embed("Qual é o prazo para devolver um livro?");
        var related = _generator.Embed("O prazo de devolução de livros é de 14 dias.");
        var unrelated = _generator.Embed("A receita de bolo leva cenoura e farinha.");

        var relatedScore = SqliteVectorStore.CosineSimilarity(question, related);
        var unrelatedScore = SqliteVectorStore.CosineSimilarity(question, unrelated);

        Assert.True(relatedScore > 0.3, $"Score relacionado: {relatedScore}");
        Assert.True(unrelatedScore < 0.1, $"Score não relacionado: {unrelatedScore}");
    }

    [Fact]
    public async Task Generates_through_the_IEmbeddingGenerator_abstraction()
    {
        var embeddings = await _generator.GenerateAsync(["primeiro texto", "segundo texto"], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, embeddings.Count);
        Assert.All(embeddings, e => Assert.Equal(HashingEmbeddingGenerator.DefaultDimensions, e.Vector.Length));
    }
}
