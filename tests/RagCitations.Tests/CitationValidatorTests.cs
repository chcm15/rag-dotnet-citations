using RagCitations.Core;

namespace RagCitations.Tests;

public class CitationValidatorTests
{
    [Theory]
    [InlineData("O prazo é de 14 dias [1].", 3, true)]
    [InlineData("O prazo é de 14 dias [1] e a renovação é feita no balcão [2].", 2, true)]
    [InlineData("O prazo é de 14 dias [1, 2].", 2, true)]
    [InlineData("O prazo é de 14 dias.", 3, false)]
    [InlineData("O prazo é de 14 dias [4].", 3, false)]
    [InlineData("O prazo é de 14 dias [0].", 3, false)]
    [InlineData("O prazo é de 14 dias [1] e a multa não existe [5].", 3, false)]
    public void Answer_is_valid_only_with_existing_citations(string answer, int sourceCount, bool expected)
    {
        Assert.Equal(expected, CitationValidator.Check(answer, sourceCount).IsValid);
    }

    [Fact]
    public void Reports_invalid_numbers()
    {
        var check = CitationValidator.Check("Texto [1]. Outro [7]. Mais um [7].", sourceCount: 2);

        Assert.Equal([1], check.Valid);
        Assert.Equal([7], check.Invalid);
        Assert.Contains("[7]", check.Problem);
    }

    [Fact]
    public void Reports_missing_citations()
    {
        var check = CitationValidator.Check("Resposta sem nenhuma fonte.", sourceCount: 3);

        Assert.False(check.HasCitations);
        Assert.Equal("a resposta não tem citações", check.Problem);
    }

    [Fact]
    public void Keeps_the_order_of_first_appearance_without_duplicates()
    {
        var check = CitationValidator.Check("A [2]. B [1]. C [2].", sourceCount: 3);

        Assert.Equal([2, 1], check.Valid);
        Assert.Null(check.Problem);
    }
}
