namespace AtlasCli.Cli;

public sealed record PullRequestCommandOptions(
    PullRequestCommandKind Command,
    string? Repository,
    string? PullRequest,
    string? Url,
    bool IncludeSystem,
    bool LatestCommitPipeline,
    int? BuildNumber,
    OutputFormat OutputFormat);
