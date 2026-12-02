using AtlasCli.Infrastructure.Bitbucket;
using AtlasCli.Tests.Cli;

namespace AtlasCli.Tests.Bitbucket;

public sealed class BitbucketCredentialsTests
{
    [Fact]
    public void ShouldLoadWorkspaceScopedCredentialsWhenConfigured()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["BITBUCKET_DYNAMOXTEAM_EMAIL"] = "developer@example.com",
            ["BITBUCKET_DYNAMOXTEAM_TOKEN"] = "token"
        });

        var loaded = BitbucketCredentials.TryFromEnvironment(
            environment.GetVariable,
            "dynamoxteam",
            out var credentials,
            out var error);

        Assert.True(loaded);
        Assert.Null(error);
        Assert.Equal("developer@example.com", credentials!.Login);
        Assert.Equal("token", credentials.Token);
    }

    [Fact]
    public void ShouldAskForWorkspaceTokenWhenTokenIsMissing()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["BITBUCKET_DYNAMOXTEAM_EMAIL"] = "developer@example.com"
        });

        var loaded = BitbucketCredentials.TryFromEnvironment(
            environment.GetVariable,
            "dynamoxteam",
            out var credentials,
            out var error);

        Assert.False(loaded);
        Assert.Null(credentials);
        Assert.Equal("Configure BITBUCKET_DYNAMOXTEAM_TOKEN com um token de leitura do Bitbucket para o workspace dynamoxteam.", error);
    }

    [Fact]
    public void ShouldConvertHyphenatedWorkspaceToEnvironmentKeyWhenWorkspaceHasHyphen()
    {
        var key = BitbucketCredentials.ToEnvironmentKey("my-team");

        Assert.Equal("MY_TEAM", key);
    }

    [Fact]
    public void ShouldRejectGlobalCredentialsWhenWorkspaceScopedCredentialsAreMissing()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["BITBUCKET_EMAIL"] = "developer@example.com",
            ["BITBUCKET_TOKEN"] = "global-token"
        });

        var loaded = BitbucketCredentials.TryFromEnvironment(
            environment.GetVariable,
            "dynamoxteam",
            out var credentials,
            out var error);

        Assert.False(loaded);
        Assert.Null(credentials);
        Assert.Equal("Configure BITBUCKET_DYNAMOXTEAM_EMAIL para autenticar no workspace dynamoxteam.", error);
    }
}
