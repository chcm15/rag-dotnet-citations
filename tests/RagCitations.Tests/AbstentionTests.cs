using RagCitations.Core;

namespace RagCitations.Tests;

public class AbstentionTests(IndexedCorpusFixture fixture) : IClassFixture<IndexedCorpusFixture>
{
    public static TheoryData<string> OutOfScopeQuestions() => new(TestData.Eval.OutOfScope);

    [Theory]
    [MemberData(nameof(OutOfScopeQuestions))]
    public async Task Out_of_scope_question_gets_no_answer(string question)
    {
        var result = await fixture.Engine.AskAsync(question, TestContext.Current.CancellationToken);

        Assert.True(result.Abstained);
        Assert.Equal(AnswerModes.AbstainedLowScore, result.Mode);
        Assert.Equal(RagPrompt.NotFoundAnswer, result.Answer);
        Assert.Empty(result.Citations);
        Assert.NotEmpty(result.Sources);
        Assert.True(result.Sources[0].Score < result.MinScore);
    }

    [Fact]
    public async Task Most_in_scope_questions_are_answered()
    {
        var answered = 0;
        foreach (var item in TestData.Eval.InScope)
        {
            var result = await fixture.Engine.AskAsync(item.Question, TestContext.Current.CancellationToken);
            answered += result.Abstained ? 0 : 1;
        }

        var total = TestData.Eval.InScope.Count;
        Assert.True(answered * 10 >= total * 9, $"Respondidas {answered} de {total}.");
    }

    [Fact]
    public async Task Threshold_is_configurable()
    {
        var strict = fixture.CreateEngine(minScore: 1.01);
        var permissive = fixture.CreateEngine(minScore: 0);
        var ct = TestContext.Current.CancellationToken;

        var inScope = await strict.AskAsync("Qual é o prazo de empréstimo de livros?", ct);
        var outOfScope = await permissive.AskAsync("Como faço para trocar o óleo do carro?", ct);

        Assert.True(inScope.Abstained);
        Assert.False(outOfScope.Abstained);
    }
}
