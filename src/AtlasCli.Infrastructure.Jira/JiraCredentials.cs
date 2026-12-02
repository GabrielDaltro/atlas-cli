using System.Text;

namespace AtlasCli.Infrastructure.Jira;

public sealed record JiraCredentials(string Email, string ApiToken)
{
    public const string IssueApiTokenEnvironmentVariable = "JIRA_API_TOKEN";
    public const string BoardApiTokenEnvironmentVariable = "JIRA_BOARD_API_TOKEN";
    public const string CreateCardApiTokenEnvironmentVariable = "JIRA_CREATE_CARD_API_TOKEN";

    public string ToBasicAuthenticationParameter()
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{ApiToken}"));
    }

    public static bool TryFromEnvironment(
        Func<string, string?> getEnvironmentVariable,
        string apiTokenEnvironmentVariable,
        out JiraCredentials? credentials,
        out string? errorMessage)
    {
        var email = getEnvironmentVariable("JIRA_EMAIL");
        var apiToken = getEnvironmentVariable(apiTokenEnvironmentVariable);

        credentials = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(email))
        {
            errorMessage = "Configure JIRA_EMAIL para autenticar no Jira.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(apiToken))
        {
            var access = apiTokenEnvironmentVariable == CreateCardApiTokenEnvironmentVariable ? "leitura e escrita" : "leitura";
            errorMessage = $"Configure {apiTokenEnvironmentVariable} com um API token de {access} do Jira.";
            return false;
        }

        credentials = new JiraCredentials(email, apiToken);
        return true;
    }
}
