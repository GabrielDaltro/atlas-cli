namespace AtlasCli.Cli;

public sealed record JiraCommandLineParseResult(
    bool IsHelp,
    JiraCommandKind? HelpCommand,
    JiraCommandOptions? Options,
    CliError? Error,
    OutputFormat OutputFormat);
