using AtlasCli.Application.Jira;

namespace AtlasCli.Cli;

public sealed record JiraCommandOptions(
    JiraCommandKind Command,
    string? Issue,
    long? BoardId,
    string? Assignee,
    string? Status,
    string? Sprint,
    OutputFormat OutputFormat,
    JiraCardCreation? CardCreation = null);
