using System.Text.Json;
using AtlasCli.Application.Jira;

namespace AtlasCli.Cli.Output;

public static class JiraBoardCardOutputWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static async Task WriteAsync(
        IReadOnlyList<JiraBoardCard> cards,
        OutputFormat outputFormat,
        TextWriter writer)
    {
        if (outputFormat is OutputFormat.Json)
        {
            var payload = new
            {
                ok = true,
                count = cards.Count,
                data = cards
            };

            await writer.WriteLineAsync(JsonSerializer.Serialize(payload, JsonOptions));
            return;
        }

        await writer.WriteLineAsync("KEY\tSUMMARY\tTYPE\tSTATUS\tPRIORITY\tASSIGNEE\tUPDATED\tURL");

        foreach (var card in cards)
        {
            var updatedAt = card.UpdatedAt?.ToString("yyyy-MM-dd HH:mm:ss zzz") ?? "-";
            await writer.WriteLineAsync(
                $"{card.Key}\t{SingleLine(card.Summary)}\t{SingleLine(card.IssueType)}\t{SingleLine(card.Status)}\t{SingleLine(card.Priority ?? "-")}\t{SingleLine(card.Assignee?.DisplayName ?? "-")}\t{updatedAt}\t{card.Url}");
        }
    }

    private static string SingleLine(string value)
    {
        return value.ReplaceLineEndings(" ").Trim();
    }
}
