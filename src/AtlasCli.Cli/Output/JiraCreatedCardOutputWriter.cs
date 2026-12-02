using System.Text.Json;
using AtlasCli.Application.Jira;

namespace AtlasCli.Cli.Output;

public static class JiraCreatedCardOutputWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static async Task WriteAsync(JiraCreatedCard card, OutputFormat outputFormat, TextWriter writer)
    {
        if (outputFormat is OutputFormat.Json)
        {
            await writer.WriteLineAsync(JsonSerializer.Serialize(new { ok = true, data = card }, JsonOptions));
            return;
        }

        await writer.WriteLineAsync("KEY\tBOARD ID\tSPRINT ID\tURL");
        await writer.WriteLineAsync($"{card.Key}\t{card.BoardId}\t{card.SprintId}\t{card.Url}");
    }
}
