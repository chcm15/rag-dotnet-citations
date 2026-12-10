using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace RagCitations.Tests;

/// <summary>Runs the real API in memory with offline providers and a temporary database.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = TestData.NewDbPath();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton(TestData.OfflineOptions(_dbPath)));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestData.TryDelete(_dbPath);
    }
}

public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Ask_returns_answer_citations_and_scores()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/ask", new { question = "Quantas vezes posso renovar um empréstimo?" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.False(body.GetProperty("abstained").GetBoolean());
        Assert.Contains("[1]", body.GetProperty("answer").GetString());

        var citation = body.GetProperty("citations")[0];
        Assert.Equal("03-emprestimos.md", citation.GetProperty("file").GetString());
        Assert.Equal("Empréstimo de itens > Renovação", citation.GetProperty("section").GetString());
        Assert.True(citation.GetProperty("score").GetDouble() > 0);

        var sources = body.GetProperty("sources").EnumerateArray().ToList();
        Assert.NotEmpty(sources);
        Assert.All(sources, s => Assert.True(s.TryGetProperty("score", out _)));
    }

    [Fact]
    public async Task Out_of_scope_question_abstains()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/ask", new { question = "Qual é a receita de bolo de cenoura?" }, ct);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("abstained").GetBoolean());
        Assert.Empty(body.GetProperty("citations").EnumerateArray());
    }

    [Fact]
    public async Task Empty_question_is_rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/ask", new { question = "  " }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
