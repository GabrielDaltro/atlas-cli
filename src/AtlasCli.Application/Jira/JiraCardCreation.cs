namespace AtlasCli.Application.Jira;

public sealed record JiraCardCreation(
    long BoardId,
    long SprintId,
    string ProjectKey,
    string IssueType,
    string Summary,
    string? Description);
