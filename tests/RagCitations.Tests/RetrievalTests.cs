namespace RagCitations.Tests;

public class RetrievalTests(IndexedCorpusFixture fixture) : IClassFixture<IndexedCorpusFixture>
{
    public static TheoryData<string, string> InScopeQuestions()
    {
        var data = new TheoryData<string, string>();
        foreach (var item in TestData.Eval.InScope)
        {
            data.Add(item.Question, item.ExpectedFile);
        }

        return data;
    }

    [Fact]
    public void Ingestion_indexes_every_document()
    {
        Assert.Equal(8, fixture.Ingest.Files);
        Assert.True(fixture.Ingest.Chunks > fixture.Ingest.Files);
    }

    [Theory]
    [MemberData(nameof(InScopeQuestions))]
    public async Task Expected_document_is_in_the_top_3(string question, string expectedFile)
    {
        var hits = await fixture.Engine.RetrieveAsync(question, 3, TestContext.Current.CancellationToken);

        Assert.Contains(expectedFile, hits.Select(h => h.Chunk.File));
    }

    [Fact]
    public async Task Results_are_sorted_by_score()
    {
        var hits = await fixture.Engine.RetrieveAsync("Como agendar a sala multiuso?", 5, TestContext.Current.CancellationToken);

        Assert.Equal(hits.OrderByDescending(h => h.Score).Select(h => h.Score), hits.Select(h => h.Score));
    }
}
