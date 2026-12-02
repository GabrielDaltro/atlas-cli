using System.Net;
using System.Text;
using AtlasCli.Application.Bitbucket;
using AtlasCli.Infrastructure.Bitbucket;

namespace AtlasCli.Tests.Bitbucket;

public sealed class BitbucketClientTests
{
    [Fact]
    public async Task ShouldFollowRedirectWithoutForwardingAuthorizationWhenPipelineStepLogRedirectsToDifferentOrigin()
    {
        using var redirectResponse = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
        redirectResponse.Headers.Location = new Uri("https://pipeline-logs.example.com/step.log?signature=abc123");
        using var httpHandler = new QueueHttpMessageHandler(
            redirectResponse,
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("build failed", Encoding.UTF8, "text/plain")
            });
        using var httpClient = new HttpClient(httpHandler);
        var client = new BitbucketClient(
            httpClient,
            apiBaseUrl: null,
            new BitbucketCredentials("developer@example.com", "token"));

        var log = await client.GetPipelineStepLogAsync(
            new RepositoryReference("workspace", "repo"),
            "{pipeline-2697}",
            "{step-1}");

        Assert.Equal("build failed", log);
        Assert.Equal(2, httpHandler.Requests.Count);
        Assert.Equal("Basic", httpHandler.Requests[0].Headers.Authorization?.Scheme);
        Assert.Equal("https://pipeline-logs.example.com/step.log?signature=abc123", httpHandler.Requests[1].RequestUri?.ToString());
        Assert.Null(httpHandler.Requests[1].Headers.Authorization);
    }

    private sealed class QueueHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses;
        private readonly List<HttpRequestMessage> _requests = [];

        public QueueHttpMessageHandler(params HttpResponseMessage[] responses)
        {
            _responses = new Queue<HttpResponseMessage>(responses);
        }

        public IReadOnlyList<HttpRequestMessage> Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }
    }
}
