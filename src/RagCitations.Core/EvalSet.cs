using System.Text.Json;

namespace RagCitations.Core;

public sealed record EvalQuestion(string Question, string ExpectedFile);

/// <summary>
/// Synthetic questions used by the tests and by the CLI "eval" command: in-scope questions with
/// the file that holds the answer, and out-of-scope questions that must lead to abstention.
/// </summary>
public sealed record EvalSet(IReadOnlyList<EvalQuestion> InScope, IReadOnlyList<string> OutOfScope)
{
    public static EvalSet Load(string path) =>
        JsonSerializer.Deserialize<EvalSet>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException($"Arquivo de avaliação inválido: {path}");
}
