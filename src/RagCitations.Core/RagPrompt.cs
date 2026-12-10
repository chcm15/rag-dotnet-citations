using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace RagCitations.Core;

/// <summary>A retrieved chunk as shown to the model, numbered from 1.</summary>
public sealed record PromptSource(int Number, string File, string Section, string Text);

/// <summary>
/// Builds the grounded prompt. The format is plain text so that a real LLM and the offline
/// extractive client read exactly the same input.
/// </summary>
public static partial class RagPrompt
{
    public const string NotFoundAnswer = "Não encontrei essa informação nos documentos.";

    public const string SystemInstructions = $"""
        Você responde perguntas usando somente as fontes numeradas enviadas pelo usuário.
        Cite cada afirmação com o número da fonte entre colchetes, por exemplo [1] ou [2].
        Use apenas números de fontes que existem na lista.
        Se as fontes não tiverem a resposta, responda exatamente: {NotFoundAnswer}
        Responda em português do Brasil, em no máximo quatro frases.
        """;

    private const string QuestionPrefix = "Pergunta: ";

    public static List<ChatMessage> Build(string question, IReadOnlyList<PromptSource> sources)
    {
        var user = new StringBuilder("Fontes:\n\n");
        foreach (var source in sources)
        {
            user.Append($"[{source.Number}] arquivo: {source.File} | seção: {source.Section}\n");
            user.Append(source.Text.Trim()).Append("\n\n");
        }

        user.Append(QuestionPrefix).Append(question);
        return [new ChatMessage(ChatRole.System, SystemInstructions), new ChatMessage(ChatRole.User, user.ToString())];
    }

    /// <summary>Message sent when the previous answer broke the citation rule.</summary>
    public static string Correction(CitationCheck check, int sourceCount) =>
        $"Sua resposta anterior foi rejeitada: {check.Problem}. " +
        $"Responda de novo usando somente as fontes [1] a [{sourceCount}] e cite pelo menos uma delas.";

    /// <summary>Reads a prompt produced by <see cref="Build"/> back into question and sources.</summary>
    public static bool TryParse(string userText, out string question, out List<PromptSource> sources)
    {
        question = "";
        sources = [];

        var text = userText.ReplaceLineEndings("\n");
        var questionStart = text.LastIndexOf("\n" + QuestionPrefix, StringComparison.Ordinal);
        if (questionStart < 0)
        {
            return false;
        }

        question = text[(questionStart + 1 + QuestionPrefix.Length)..].Trim();
        var parsed = new List<PromptSource>();
        PromptSource? current = null;
        var body = new StringBuilder();

        foreach (var line in text[..questionStart].Split('\n'))
        {
            var header = SourceHeaderPattern().Match(line);
            if (header.Success)
            {
                AddCurrent();
                current = new PromptSource(int.Parse(header.Groups[1].Value), header.Groups[2].Value, header.Groups[3].Value, "");
                body.Clear();
            }
            else if (current is not null && line.Length > 0)
            {
                body.Append(line).Append('\n');
            }
        }

        AddCurrent();
        sources = parsed;
        return question.Length > 0 && sources.Count > 0;

        void AddCurrent()
        {
            if (current is not null)
            {
                parsed.Add(current with { Text = body.ToString().Trim() });
            }
        }
    }

    [GeneratedRegex(@"^\[(\d+)\] arquivo: (.+?) \| seção: (.+)$")]
    private static partial Regex SourceHeaderPattern();
}
