using System.Text.Encodings.Web;
using RagCitations.Core;

EnvFile.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var builder = WebApplication.CreateBuilder(args);

// Keep accents and ">" readable in the JSON. The response is consumed as JSON, never embedded in HTML.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
builder.Services.AddSingleton(sp => RagOptions.FromSettings(key => sp.GetRequiredService<IConfiguration>()[key]));
builder.Services.AddSingleton(sp => RagFactory.CreateEngine(sp.GetRequiredService<RagOptions>()));

var app = builder.Build();

// Index on startup when the database is empty or was built with another embedding model.
var engine = app.Services.GetRequiredService<RagEngine>();
if (!engine.TryLoadIndex(out var problem))
{
    app.Logger.LogInformation("{Problem} Indexando os documentos...", problem);
    var ingest = await engine.IngestAsync();
    app.Logger.LogInformation("Indexados {Chunks} trechos de {Files} arquivos.", ingest.Chunks, ingest.Files);
}

app.MapPost("/ask", async (AskRequest request, RagEngine rag, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["question"] = ["Informe a pergunta."],
        });
    }

    return Results.Ok(await rag.AskAsync(request.Question, cancellationToken));
});

app.Run();

public sealed record AskRequest(string? Question);
