using Microsoft.Extensions.AI;
using RagCitations.Core;

namespace RagCitations.Tests;

public class GenerationTests(IndexedCorpusFixture fixture) : IClassFixture<IndexedCorpusFixture>
{
    private const string Question = "Qual é o prazo de empréstimo de livros?";

    [Fact]
    public async Task Offline_answer_cites_the_source_that_holds_the_fact()
    {
        var result = await fixture.Engine.AskAsync(Question, TestContext.Current.CancellationToken);

        Assert.False(result.Abstained);
        Assert.Equal(AnswerModes.Generated, result.Mode);
        Assert.Contains("14 dias", result.Answer);
        Assert.True(CitationValidator.Check(result.Answer, result.Sources.Count).IsValid);
        var citation = Assert.Single(result.Citations);
        Assert.Equal("03-emprestimos.md", citation.File);
        Assert.Equal("Empréstimo de itens > Prazos de empréstimo", citation.Section);
    }

    [Fact]
    public async Task Answer_without_citation_is_retried_once()
    {
        var chat = new ScriptedChatClient("O prazo é de 14 dias corridos.", "O prazo é de 14 dias corridos [1].");
        var engine = fixture.CreateEngine(chat);

        var result = await engine.AskAsync(Question, TestContext.Current.CancellationToken);

        Assert.Equal(2, chat.Calls);
        Assert.Equal(AnswerModes.GeneratedAfterRetry, result.Mode);
        Assert.Equal("O prazo é de 14 dias corridos [1].", result.Answer);
        Assert.Single(result.Warnings);
        Assert.Equal(1, Assert.Single(result.Citations).Number);
    }

    [Fact]
    public async Task Invalid_citation_twice_falls_back_to_the_extractive_answer()
    {
        var chat = new ScriptedChatClient("O prazo é de 14 dias [9].", "O prazo é de 14 dias [7].");
        var engine = fixture.CreateEngine(chat);

        var result = await engine.AskAsync(Question, TestContext.Current.CancellationToken);

        Assert.Equal(2, chat.Calls);
        Assert.Equal(AnswerModes.ExtractiveFallback, result.Mode);
        Assert.Equal(2, result.Warnings.Count);
        Assert.Contains("14 dias", result.Answer);
        Assert.DoesNotContain("[9]", result.Answer);
        Assert.True(CitationValidator.Check(result.Answer, result.Sources.Count).IsValid);
    }

    [Fact]
    public async Task Model_may_abstain_when_the_sources_do_not_answer()
    {
        var engine = fixture.CreateEngine(new ScriptedChatClient(RagPrompt.NotFoundAnswer));

        var result = await engine.AskAsync(Question, TestContext.Current.CancellationToken);

        Assert.True(result.Abstained);
        Assert.Equal(AnswerModes.AbstainedByModel, result.Mode);
        Assert.Empty(result.Citations);
    }

    [Fact]
    public async Task Low_score_abstains_without_calling_the_model()
    {
        var chat = new ScriptedChatClient("Resposta qualquer [1].");
        var engine = fixture.CreateEngine(chat);

        var result = await engine.AskAsync("Qual é a capital da Austrália?", TestContext.Current.CancellationToken);

        Assert.True(result.Abstained);
        Assert.Equal(0, chat.Calls);
    }

    [Fact]
    public void Prompt_can_be_read_back_into_question_and_sources()
    {
        PromptSource[] sources =
        [
            new(1, "a.md", "A > Prazos", "Livros ficam 14 dias.\nRevistas ficam 7 dias."),
            new(2, "b.md", "B > Reservas", "Cada leitor pode ter duas reservas."),
        ];

        var messages = RagPrompt.Build("Quanto tempo fico com um livro?", sources);

        Assert.Equal(ChatRole.System, messages[0].Role);
        Assert.True(RagPrompt.TryParse(messages[1].Text, out var question, out var parsed));
        Assert.Equal("Quanto tempo fico com um livro?", question);
        Assert.Equal(sources, parsed);
    }

    [Fact]
    public async Task Extractive_client_answers_from_the_numbered_sources_in_the_prompt()
    {
        PromptSource[] sources =
        [
            new(1, "a.md", "Horário", "A biblioteca abre às 9h."),
            new(2, "b.md", "Reservas", "Cada leitor pode ter até duas reservas ativas."),
        ];
        var client = new ExtractiveChatClient();

        var response = await client.GetResponseAsync(
            RagPrompt.Build("Quantas reservas cada leitor pode ter?", sources),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Cada leitor pode ter até duas reservas ativas [2].", response.Text);
    }
}
