using AtlasCli.Cli;

namespace AtlasCli.Tests.Cli;

public sealed class JiraCommandLineTests
{
    [Fact]
    public void ShouldParseJiraIssueCommandWhenIssueKeyIsProvided()
    {
        var result = JiraCommandLine.Parse(["jira-get-issue", "--issue", "DYN-123", "--output", "json"]);

        Assert.False(result.IsHelp);
        Assert.Null(result.Error);
        Assert.Equal(JiraCommandKind.GetIssue, result.Options!.Command);
        Assert.Equal("DYN-123", result.Options!.Issue);
        Assert.Equal(OutputFormat.Json, result.Options.OutputFormat);
    }

    [Fact]
    public void ShouldRejectJiraIssueCommandWhenIssueIsMissing()
    {
        var result = JiraCommandLine.Parse(["jira-get-issue"]);

        Assert.False(result.IsHelp);
        Assert.Equal(ErrorCodes.ValidationError, result.Error!.Code);
        Assert.Equal("Informe --issue <chave-ou-url-do-card>.", result.Error.Message);
    }

    [Fact]
    public void ShouldParseBoardCardsCommandWhenRequiredArgumentsAreProvided()
    {
        var result = JiraCommandLine.Parse(
            [
                "jira-list-board-cards",
                "--board-id", "45",
                "--assignee", "developer@example.com",
                "--status", "Em andamento",
                "--sprint", "Sprint 10",
                "--output", "json"
            ]);

        Assert.False(result.IsHelp);
        Assert.Null(result.Error);
        Assert.Equal(JiraCommandKind.ListBoardCards, result.Options!.Command);
        Assert.Equal(45L, result.Options.BoardId);
        Assert.Equal("developer@example.com", result.Options.Assignee);
        Assert.Equal("Em andamento", result.Options.Status);
        Assert.Equal("Sprint 10", result.Options.Sprint);
        Assert.Equal(OutputFormat.Json, result.Options.OutputFormat);
    }

    [Fact]
    public void ShouldRejectBoardCardsCommandWhenBoardIdIsMissing()
    {
        var result = JiraCommandLine.Parse(
            ["jira-list-board-cards", "--assignee", "developer@example.com"]);

        Assert.False(result.IsHelp);
        Assert.Equal(ErrorCodes.ValidationError, result.Error!.Code);
        Assert.Equal("Informe --board-id <id-do-board>.", result.Error.Message);
    }

    [Fact]
    public void ShouldRejectBoardCardsCommandWhenAssigneeIsMissing()
    {
        var result = JiraCommandLine.Parse(["jira-list-board-cards", "--board-id", "45"]);

        Assert.False(result.IsHelp);
        Assert.Equal(ErrorCodes.ValidationError, result.Error!.Code);
        Assert.Equal("Informe --assignee <usuario>.", result.Error.Message);
    }

    [Fact]
    public void ShouldRejectBoardCardsCommandWhenBoardIdIsInvalid()
    {
        var result = JiraCommandLine.Parse(
            ["jira-list-board-cards", "--board-id", "invalid", "--assignee", "developer@example.com"]);

        Assert.False(result.IsHelp);
        Assert.Equal(ErrorCodes.ValidationError, result.Error!.Code);
        Assert.Equal("--board-id deve ser um numero positivo.", result.Error.Message);
    }

    [Fact]
    public void ShouldReturnBoardCardsHelpWhenCommandHelpIsProvided()
    {
        var result = JiraCommandLine.Parse(["jira-list-board-cards", "--help"]);

        Assert.True(result.IsHelp);
        Assert.Equal(JiraCommandKind.ListBoardCards, result.HelpCommand);
    }
}
