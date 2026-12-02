namespace AtlasCli.Application.Jira;

public sealed record JiraCreatedCard(string Key, long BoardId, long SprintId, string Url);
