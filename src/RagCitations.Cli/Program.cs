using System.Globalization;
using System.Text;
using RagCitations.Core;

Console.OutputEncoding = Encoding.UTF8;
EnvFile.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var options = RagOptions.FromSettings(Environment.GetEnvironmentVariable);
var engine = RagFactory.CreateEngine(options);

switch (args)
{
    case ["ingest"]:
    {
        var result = await engine.IngestAsync();
        Console.WriteLine($"Indexados {result.Chunks} trechos de {result.Files} arquivos em {Path.GetFullPath(options.DbPath)}.");
        Console.WriteLine($"Embeddings: {result.EmbeddingModel}");
        return 0;
    }

    case ["ask", .. var words] when words.Length > 0:
    {
        if (!engine.TryLoadIndex(out var problem))
        {
            Console.Error.WriteLine(problem);
            return 1;
        }

        Print(await engine.AskAsync(string.Join(' ', words)));
        return 0;
    }

    case ["eval", .. var rest] when rest.Length <= 1:
    {
        if (!engine.TryLoadIndex(out var problem))
        {
            Console.Error.WriteLine(problem);
            return 1;
        }

        var path = rest.Length == 1 ? rest[0] : Path.Combine("data", "eval", "perguntas.json");
        await Evaluate(EvalSet.Load(path));
        return 0;
    }

    default:
        Console.WriteLine("""
            Uso:
              dotnet run --project src/RagCitations.Cli -- ingest
              dotnet run --project src/RagCitations.Cli -- ask "Qual é o prazo de empréstimo de livros?"
              dotnet run --project src/RagCitations.Cli -- eval [arquivo.json]
            """);
        return 1;
}

static string F(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);

void Print(AskResult result)
{
    Console.WriteLine($"Pergunta: {result.Question}");
    Console.WriteLine();
    Console.WriteLine(result.Answer);
    Console.WriteLine();
    Console.WriteLine($"Modo: {result.Mode} | embeddings: {engine.EmbeddingModel} | geração: {engine.ChatModel}");

    foreach (var warning in result.Warnings)
    {
        Console.WriteLine($"Aviso: {warning}");
    }

    if (result.Citations.Count > 0)
    {
        Console.WriteLine("Citações:");
        foreach (var c in result.Citations)
        {
            Console.WriteLine($"  [{c.Number}] {c.File} | {c.Section}");
        }
    }

    Console.WriteLine($"Trechos recuperados (limiar {F(result.MinScore)}):");
    foreach (var s in result.Sources)
    {
        Console.WriteLine($"  [{s.Number}] {F(s.Score)}  {s.File} | {s.Section}");
    }
}

// Runs the synthetic question set end to end and prints retrieval, citation and abstention counts.
async Task Evaluate(EvalSet set)
{
    int top1 = 0, top3 = 0, answered = 0, citedExpected = 0, refused = 0;
    var notes = new List<string>();

    foreach (var item in set.InScope)
    {
        var result = await engine.AskAsync(item.Question);
        var files = result.Sources.Select(s => s.File).ToList();
        top1 += files.FirstOrDefault() == item.ExpectedFile ? 1 : 0;
        top3 += files.Take(3).Contains(item.ExpectedFile) ? 1 : 0;

        if (result.Abstained)
        {
            notes.Add($"recusada, melhor score {F(result.Sources.FirstOrDefault()?.Score ?? 0)}: {item.Question}");
            continue;
        }

        answered++;
        if (result.Citations.Any(c => c.File == item.ExpectedFile))
        {
            citedExpected++;
        }
        else
        {
            notes.Add($"resposta sem citação do arquivo esperado: {item.Question}");
        }
    }

    foreach (var question in set.OutOfScope)
    {
        var result = await engine.AskAsync(question);
        if (result.Abstained)
        {
            refused++;
        }
        else
        {
            notes.Add($"respondida fora do escopo, melhor score {F(result.Sources[0].Score)}: {question}");
        }
    }

    var total = set.InScope.Count;
    Console.WriteLine($"Embeddings: {engine.EmbeddingModel} | geração: {engine.ChatModel} | limiar: {F(options.MinScore)}");
    Console.WriteLine($"Recuperação: arquivo esperado no top-1 em {top1}/{total} e no top-3 em {top3}/{total}");
    Console.WriteLine($"Respondidas no escopo: {answered}/{total}");
    Console.WriteLine($"Respostas que citam o arquivo esperado: {citedExpected}/{answered}");
    Console.WriteLine($"Recusadas fora do escopo: {refused}/{set.OutOfScope.Count}");
    foreach (var note in notes)
    {
        Console.WriteLine($"  - {note}");
    }
}
