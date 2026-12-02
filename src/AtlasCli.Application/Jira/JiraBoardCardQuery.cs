namespace AtlasCli.Application.Jira;

public sealed record JiraBoardCardQuery(
    long BoardId,
    string Assignee,
    string? Status,
    string? Sprint);
