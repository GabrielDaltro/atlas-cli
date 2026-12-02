using AtlasCli.Application.Jira;

namespace AtlasCli.Cli;

public static class JiraCommandLine
{
    public static bool IsJiraInvocation(string[] args)
    {
        return args.Length > 0
            && (IsCommand(args[0], "jira-get-issue")
                || IsCommand(args[0], "jira-list-board-cards")
                || IsCommand(args[0], "jira-create-card")
                || IsCommand(args[0], "jira"));
    }

    public static JiraCommandLineParseResult Parse(string[] args)
    {
        if (args.Length is 0 || args[0] is "--help" or "-h" or "help")
        {
            return Help(null);
        }

        JiraCommandKind command;
        var index = 0;

        if (IsCommand(args[0], "jira-get-issue"))
        {
            command = JiraCommandKind.GetIssue;
            index = 1;
        }
        else if (IsCommand(args[0], "jira-list-board-cards"))
        {
            command = JiraCommandKind.ListBoardCards;
            index = 1;
        }
        else if (IsCommand(args[0], "jira-create-card"))
        {
            command = JiraCommandKind.CreateCard;
            index = 1;
        }
        else if (args.Length >= 2 && IsCommand(args[0], "jira") && IsCommand(args[1], "get-issue"))
        {
            command = JiraCommandKind.GetIssue;
            index = 2;
        }
        else if (args.Length >= 2 && IsCommand(args[0], "jira") && IsCommand(args[1], "list-board-cards"))
        {
            command = JiraCommandKind.ListBoardCards;
            index = 2;
        }
        else if (args.Length >= 2 && IsCommand(args[0], "jira") && IsCommand(args[1], "create-card"))
        {
            command = JiraCommandKind.CreateCard;
            index = 2;
        }
        else if (IsCommand(args[0], "jira")
                 && args.Length >= 2
                 && args[1] is "--help" or "-h" or "help")
        {
            return Help(null);
        }
        else if (IsCommand(args[0], "jira"))
        {
            return Failure("Comando Jira nao reconhecido.", OutputFormat.Table);
        }
        else
        {
            return Failure($"Comando '{args[0]}' nao reconhecido.", OutputFormat.Table);
        }

        string? issue = null;
        long? boardId = null;
        string? assignee = null;
        string? status = null;
        string? sprint = null;
        long? sprintId = null;
        string? project = null;
        string? issueType = null;
        string? summary = null;
        string? description = null;
        var outputFormat = OutputFormat.Table;

        for (var i = index; i < args.Length; i++)
        {
            var argument = args[i];
            if (argument is "--help" or "-h")
            {
                return Help(command, outputFormat);
            }

            switch (argument)
            {
                case "--issue" when command is JiraCommandKind.GetIssue:
                case "--url" when command is JiraCommandKind.GetIssue:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out issue, out var issueError))
                    {
                        return issueError;
                    }

                    break;

                case "--board-id" when command is JiraCommandKind.ListBoardCards or JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out var boardIdValue, out var boardIdError))
                    {
                        return boardIdError;
                    }

                    if (!long.TryParse(boardIdValue, out var parsedBoardId) || parsedBoardId <= 0)
                    {
                        return Failure("--board-id deve ser um numero positivo.", outputFormat);
                    }

                    boardId = parsedBoardId;
                    break;

                case "--sprint-id" when command is JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out var sprintIdValue, out var sprintIdError))
                    {
                        return sprintIdError;
                    }

                    if (!long.TryParse(sprintIdValue, out var parsedSprintId) || parsedSprintId <= 0)
                    {
                        return Failure("--sprint-id deve ser um numero positivo.", outputFormat);
                    }

                    sprintId = parsedSprintId;
                    break;

                case "--project" when command is JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out project, out var projectError))
                    {
                        return projectError;
                    }

                    break;

                case "--issue-type" when command is JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out issueType, out var issueTypeError))
                    {
                        return issueTypeError;
                    }

                    break;

                case "--summary" when command is JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out summary, out var summaryError))
                    {
                        return summaryError;
                    }

                    break;

                case "--description" when command is JiraCommandKind.CreateCard:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out description, out var descriptionError))
                    {
                        return descriptionError;
                    }

                    break;

                case "--assignee" when command is JiraCommandKind.ListBoardCards:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out assignee, out var assigneeError))
                    {
                        return assigneeError;
                    }

                    break;

                case "--status" when command is JiraCommandKind.ListBoardCards:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out status, out var statusError))
                    {
                        return statusError;
                    }

                    break;

                case "--sprint" when command is JiraCommandKind.ListBoardCards:
                    if (!TryReadValue(args, ref i, argument, outputFormat, out sprint, out var sprintError))
                    {
                        return sprintError;
                    }

                    break;

                case "--output":
                    if (!TryReadValue(args, ref i, argument, outputFormat, out var output, out var outputError))
                    {
                        return outputError;
                    }

                    if (!TryParseOutput(output, out outputFormat))
                    {
                        return Failure("--output deve ser 'table' ou 'json'.", outputFormat);
                    }

                    break;

                default:
                    return Failure($"Parametro '{argument}' nao reconhecido.", outputFormat);
            }
        }

        if (command is JiraCommandKind.GetIssue && string.IsNullOrWhiteSpace(issue))
        {
            return Failure("Informe --issue <chave-ou-url-do-card>.", outputFormat);
        }

        if (command is JiraCommandKind.ListBoardCards or JiraCommandKind.CreateCard && boardId is null)
        {
            return Failure("Informe --board-id <id-do-board>.", outputFormat);
        }

        if (command is JiraCommandKind.ListBoardCards && string.IsNullOrWhiteSpace(assignee))
        {
            return Failure("Informe --assignee <usuario>.", outputFormat);
        }

        JiraCardCreation? cardCreation = null;
        if (command is JiraCommandKind.CreateCard)
        {
            if (sprintId is null)
            {
                return Failure("Informe --sprint-id <id-da-sprint>.", outputFormat);
            }

            if (string.IsNullOrWhiteSpace(project))
            {
                return Failure("Informe --project <chave-do-projeto>.", outputFormat);
            }

            if (string.IsNullOrWhiteSpace(issueType))
            {
                return Failure("Informe --issue-type <nome-ou-id-do-tipo>.", outputFormat);
            }

            if (string.IsNullOrWhiteSpace(summary))
            {
                return Failure("Informe --summary <titulo>.", outputFormat);
            }

            cardCreation = new JiraCardCreation(
                boardId!.Value, sprintId.Value, project.Trim(), issueType.Trim(), summary.Trim(), description);
        }

        return new JiraCommandLineParseResult(
            IsHelp: false,
            HelpCommand: null,
            Options: new JiraCommandOptions(
                command,
                issue,
                boardId,
                assignee,
                status,
                sprint,
                outputFormat,
                cardCreation),
            Error: null,
            OutputFormat: outputFormat);
    }

    private static bool TryReadValue(
        string[] args,
        ref int index,
        string option,
        OutputFormat outputFormat,
        out string? value,
        out JiraCommandLineParseResult error)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = null;
            error = Failure($"Parametro '{option}' exige um valor.", outputFormat);
            return false;
        }

        value = args[++index];
        error = default!;
        return true;
    }

    private static bool TryParseOutput(string? value, out OutputFormat outputFormat)
    {
        outputFormat = OutputFormat.Table;

        if (string.Equals(value, "table", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "json", StringComparison.OrdinalIgnoreCase))
        {
            outputFormat = OutputFormat.Json;
            return true;
        }

        return false;
    }

    private static bool IsCommand(string value, string expected)
    {
        return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static JiraCommandLineParseResult Help(
        JiraCommandKind? command,
        OutputFormat outputFormat = OutputFormat.Table)
    {
        return new JiraCommandLineParseResult(true, command, null, null, outputFormat);
    }

    private static JiraCommandLineParseResult Failure(string message, OutputFormat outputFormat)
    {
        return new JiraCommandLineParseResult(
            IsHelp: false,
            HelpCommand: null,
            Options: null,
            Error: new CliError(ErrorCodes.ValidationError, message),
            OutputFormat: outputFormat);
    }
}
