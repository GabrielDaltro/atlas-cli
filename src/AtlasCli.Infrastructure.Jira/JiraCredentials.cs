using System.Text;

namespace AtlasCli.Infrastructure.Jira;

public sealed record JiraCredentials(string Email, string ApiToken)
{
    public const string ApiTokenEnvironmentVariable = "JIRA_API_TOKEN";

    public string ToBasicAuthenticationParameter()
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{ApiToken}"));
    }

    public static bool TryFromEnvironment(
        Func<string, string?> getEnvironmentVariable,
        out JiraCredentials? credentials,
        out string? errorMessage)
    {
        var email = getEnvironmentVariable("JIRA_EMAIL");
        var apiToken = getEnvironmentVariable(ApiTokenEnvironmentVariable);

        credentials = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(email))
        {
            errorMessage = "Configure JIRA_EMAIL para autenticar no Jira.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(apiToken))
        {
            errorMessage = $"Configure {ApiTokenEnvironmentVariable} com um API token do Jira.";
            return false;
        }

        credentials = new JiraCredentials(email, apiToken);
        return true;
    }
}
