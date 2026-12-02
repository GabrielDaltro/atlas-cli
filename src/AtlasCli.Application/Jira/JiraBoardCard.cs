namespace AtlasCli.Application.Jira;

public sealed record JiraBoardCard(
    string Key,
    string Summary,
    string IssueType,
    string Status,
    string? Priority,
    JiraUser? Assignee,
    DateTimeOffset? UpdatedAt,
    string Url);
