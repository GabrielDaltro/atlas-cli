using System.Net;
using System.Text;
using System.Text.Json;
using AtlasCli.Cli;

namespace AtlasCli.Tests.Cli;

public sealed class JiraCliApplicationTests
{
    [Fact]
    public async Task ShouldCreateCardInSprintWhenSprintIsOnLaterBoardPage()
    {
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": false, "values": [{ "id": 100, "state": "active" }] }"""),
            JsonResponse("""{ "isLast": true, "values": [{ "id": 123, "state": "future" }] }"""),
            JsonResponse(
                """
                [
                  { "id": "customfield_99999", "name": "Sprint" },
                  { "id": "customfield_10104", "name": "Iteração", "schema": { "custom": "com.pyxis.greenhopper.jira:gh-sprint" } }
                ]
                """),
            new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{ "key": "DYN-124" }""", Encoding.UTF8, "application/json")
            });

        var exitCode = await CliApplication.RunAsync(
            [
                "jira", "create-card", "--board-id", "45", "--sprint-id", "123", "--project", "DYN",
                "--issue-type", "Task", "--summary", "Revisar importação",
                "--description", "Primeira linha\r\n\r\nSegunda linha", "--output", "json"
            ],
            CardCreationEnvironment(),
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        using var result = JsonDocument.Parse(standardOutput.ToString());
        var data = result.RootElement.GetProperty("data");
        Assert.Equal("DYN-124", data.GetProperty("key").GetString());
        Assert.Equal("https://company.atlassian.net/browse/DYN-124", data.GetProperty("url").GetString());
        Assert.Equal(45L, data.GetProperty("boardId").GetInt64());
        Assert.Equal(123L, data.GetProperty("sprintId").GetInt64());
        var sprintRequests = httpHandler.Requests.Where(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/rest/agile/1.0/board/45/sprint", StringComparison.Ordinal));
        Assert.Contains(sprintRequests, request => request.RequestUri!.Query.Contains("startAt=1", StringComparison.Ordinal));
        var post = Assert.Single(httpHandler.Requests, request => request.Method == HttpMethod.Post);
        Assert.Equal("https://api.atlassian.com/ex/jira/cloud-id/rest/api/3/issue", post.RequestUri!.AbsoluteUri);
        Assert.Equal(
            Convert.ToBase64String(Encoding.UTF8.GetBytes("developer@example.com:create-token")),
            post.Headers.Authorization?.Parameter);
        using var requestBody = JsonDocument.Parse(Assert.Single(httpHandler.RequestBodies));
        var fields = requestBody.RootElement.GetProperty("fields");
        Assert.Equal("DYN", fields.GetProperty("project").GetProperty("key").GetString());
        Assert.Equal("Task", fields.GetProperty("issuetype").GetProperty("name").GetString());
        Assert.Equal("Revisar importação", fields.GetProperty("summary").GetString());
        Assert.Equal(123L, fields.GetProperty("customfield_10104").GetInt64());
        var description = fields.GetProperty("description");
        Assert.Equal("doc", description.GetProperty("type").GetString());
        var paragraphs = description.GetProperty("content");
        Assert.Equal("Primeira linha", paragraphs[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(0, paragraphs[1].GetProperty("content").GetArrayLength());
        Assert.Equal("Segunda linha", paragraphs[2].GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task ShouldRejectCardCreationWhenSprintIsNotOnBoard()
    {
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": true, "values": [{ "id": 100, "state": "active" }] }"""));

        var exitCode = await CliApplication.RunAsync(
            [
                "jira-create-card", "--board-id", "45", "--sprint-id", "123", "--project", "DYN",
                "--issue-type", "Task", "--summary", "Revisar importação", "--output", "json"
            ],
            CardCreationEnvironment(),
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(3, exitCode);
        Assert.Equal(string.Empty, standardOutput.ToString());
        using var result = JsonDocument.Parse(standardError.ToString());
        var error = result.RootElement.GetProperty("error");
        Assert.Equal(ErrorCodes.ResourceNotFound, error.GetProperty("code").GetString());
        Assert.Contains("Sprint 123", error.GetProperty("message").GetString());
        Assert.DoesNotContain(httpHandler.Requests, request => request.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ShouldReturnAuthenticationErrorWithoutRetryWhenJiraRejectsCardCreation()
    {
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": true, "values": [{ "id": 123, "state": "active" }] }"""),
            JsonResponse("""[{ "id": "customfield_10104", "schema": { "custom": "com.pyxis.greenhopper.jira:gh-sprint" } }]"""),
            new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{ "errorMessages": ["Create issues permission required."] }""",
                    Encoding.UTF8, "application/json")
            });

        var exitCode = await CliApplication.RunAsync(
            [
                "jira-create-card", "--board-id", "45", "--sprint-id", "123", "--project", "DYN",
                "--issue-type", "Task", "--summary", "Revisar importação", "--output", "json"
            ],
            CardCreationEnvironment(),
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, standardOutput.ToString());
        using var result = JsonDocument.Parse(standardError.ToString());
        var error = result.RootElement.GetProperty("error");
        Assert.Equal(ErrorCodes.AuthenticationOrConfigurationError, error.GetProperty("code").GetString());
        Assert.Contains("Create issues permission required.", error.GetProperty("message").GetString());
        Assert.Single(httpHandler.Requests, request => request.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ShouldReturnIssueContentWhenJiraCardIsRequested()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse(
                """
                {
                  "key": "DYN-123",
                  "fields": {
                    "summary": "Implementar leitura do Jira",
                    "description": {
                      "type": "doc",
                      "content": [
                        { "type": "paragraph", "content": [{ "type": "text", "text": "Descricao do card." }] }
                      ]
                    },
                    "issuetype": { "name": "Story" },
                    "status": { "name": "Em andamento" },
                    "priority": { "name": "Alta" },
                    "assignee": { "displayName": "Ana Silva", "accountId": "ana-id" },
                    "reporter": { "displayName": "Bruno Lima", "accountId": "bruno-id" },
                    "labels": ["backend", "cli"],
                    "components": [{ "name": "Platform" }],
                    "created": "2026-07-20T10:00:00.000-0300",
                    "updated": "2026-07-20T11:00:00.000-0300",
                    "attachment": [
                      {
                        "id": "10001",
                        "filename": "evidencia.pdf",
                        "mimeType": "application/pdf",
                        "size": 400,
                        "created": "2026-07-20T10:00:00.000-0300",
                        "author": { "displayName": "Ana Silva", "accountId": "ana-id" },
                        "content": "https://company.atlassian.net/secure/attachment/10001/evidencia.pdf"
                      }
                    ]
                  }
                }
                """),
            JsonResponse(
                """
                {
                  "startAt": 0,
                  "maxResults": 100,
                  "total": 1,
                  "comments": [
                    {
                      "id": "9001",
                      "author": { "displayName": "Carla Souza", "accountId": "carla-id" },
                      "body": {
                        "type": "doc",
                        "content": [
                          { "type": "paragraph", "content": [{ "type": "text", "text": "Comentario do card." }] }
                        ]
                      },
                      "created": "2026-07-20T12:00:00.000-0300",
                      "updated": "2026-07-20T12:00:00.000-0300"
                    }
                  ]
                }
                """));

        var exitCode = await CliApplication.RunAsync(
            ["jira-get-issue", "--issue", "DYN-123", "--output", "json"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        using var json = JsonDocument.Parse(standardOutput.ToString());
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("DYN-123", data.GetProperty("key").GetString());
        Assert.Equal("Descricao do card.", data.GetProperty("description").GetString());
        Assert.Equal("Comentario do card.", data.GetProperty("comments")[0].GetProperty("body").GetString());
        Assert.Equal("evidencia.pdf", data.GetProperty("attachments")[0].GetProperty("fileName").GetString());
        Assert.Equal(3, httpHandler.Requests.Count);
        Assert.Contains("/_edge/tenant_info", httpHandler.Requests[0].RequestUri!.ToString());
        Assert.Contains("/ex/jira/cloud-id/rest/api/3/issue/DYN-123?fields=", httpHandler.Requests[1].RequestUri!.ToString());
        Assert.Contains("/ex/jira/cloud-id/rest/api/3/issue/DYN-123/comment?startAt=0&maxResults=100", httpHandler.Requests[2].RequestUri!.ToString());
        Assert.Equal("api.atlassian.com", httpHandler.Requests[1].RequestUri!.Host);
        Assert.Equal("Basic", httpHandler.Requests[1].Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task ShouldReturnAllBoardCardsWhenJiraPaginatesResults()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_BOARD_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse(
                """
                {
                  "isLast": false,
                  "nextPageToken": "page-2",
                  "issues": [
                    {
                      "key": "DYN-101",
                      "fields": {
                        "summary": "Primeiro card",
                        "issuetype": { "name": "Story" },
                        "status": { "name": "Em andamento" },
                        "priority": { "name": "Alta" },
                        "assignee": { "displayName": "Ana Silva", "accountId": "ana-id" },
                        "updated": "2026-08-30T10:00:00.000-0300"
                      }
                    }
                  ]
                }
                """),
            JsonResponse(
                """
                {
                  "isLast": true,
                  "issues": [
                    {
                      "key": "DYN-102",
                      "fields": {
                        "summary": "Segundo card",
                        "issuetype": { "name": "Bug" },
                        "status": { "name": "Em andamento" },
                        "assignee": { "displayName": "Ana Silva", "accountId": "ana-id" },
                        "updated": "2026-08-31T10:00:00.000-0300"
                      }
                    }
                  ]
                }
                """));

        var exitCode = await CliApplication.RunAsync(
            [
                "jira-list-board-cards",
                "--board-id", "45",
                "--assignee", "ana@example.com",
                "--status", "Em andamento",
                "--sprint", "Sprint 10",
                "--output", "json"
            ],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        using var json = JsonDocument.Parse(standardOutput.ToString());
        var firstPageUrl = Uri.UnescapeDataString(httpHandler.Requests[1].RequestUri!.ToString());
        var secondPageUrl = Uri.UnescapeDataString(httpHandler.Requests[2].RequestUri!.ToString());
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, json.RootElement.GetProperty("count").GetInt32());
        Assert.Equal("DYN-101", json.RootElement.GetProperty("data")[0].GetProperty("key").GetString());
        Assert.Equal("DYN-102", json.RootElement.GetProperty("data")[1].GetProperty("key").GetString());
        Assert.Contains("/ex/jira/cloud-id/rest/software/1.0/board/45/issue?", firstPageUrl);
        Assert.Contains("jql=assignee = \"ana@example.com\" AND status = \"Em andamento\" AND sprint = \"Sprint 10\"", firstPageUrl);
        Assert.Contains("fields=summary,issuetype,status,priority,assignee,updated", firstPageUrl);
        Assert.Contains("nextPageToken=page-2", secondPageUrl);
    }

    [Fact]
    public async Task ShouldUseBoardApiTokenWhenBoardCardsAreRequested()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "issue-token",
            ["JIRA_BOARD_API_TOKEN"] = "board-token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": true, "issues": [] }"""));

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "currentUser()", "--output", "json"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        var expectedAuthenticationParameter = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("developer@example.com:board-token"));
        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.Equal(expectedAuthenticationParameter, httpHandler.Requests[1].Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task ShouldUseNumericSprintIdWhenSprintFilterIsNumeric()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_BOARD_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": true, "issues": [] }"""));

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "ana@example.com", "--sprint", "123", "--output", "json"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        var requestUrl = Uri.UnescapeDataString(httpHandler.Requests[1].RequestUri!.ToString());
        Assert.Equal(0, exitCode);
        Assert.Contains("jql=assignee = \"ana@example.com\" AND sprint = 123", requestUrl);
    }

    [Fact]
    public async Task ShouldEscapeAssigneeWhenAssigneeContainsJqlQuotes()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_BOARD_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "isLast": true, "issues": [] }"""));

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "Ana \"Admin\"", "--output", "json"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        var requestUrl = Uri.UnescapeDataString(httpHandler.Requests[1].RequestUri!.ToString());
        Assert.Equal(0, exitCode);
        Assert.Contains("jql=assignee = \"Ana \\\"Admin\\\"\"", requestUrl);
    }

    [Fact]
    public async Task ShouldReturnBoardCardsTableWhenTableOutputIsRequested()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_BOARD_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse(
                """
                {
                  "isLast": true,
                  "issues": [
                    {
                      "key": "DYN-101",
                      "fields": {
                        "summary": "Card da tabela",
                        "issuetype": { "name": "Story" },
                        "status": { "name": "Aberto" },
                        "assignee": { "displayName": "Ana Silva" }
                      }
                    }
                  ]
                }
                """));

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "ana@example.com"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.Contains("KEY\tSUMMARY\tTYPE\tSTATUS\tPRIORITY\tASSIGNEE\tUPDATED\tURL", standardOutput.ToString());
        Assert.Contains("DYN-101\tCard da tabela\tStory\tAberto\t-\tAna Silva\t-\thttps://company.atlassian.net/browse/DYN-101", standardOutput.ToString());
    }

    [Fact]
    public async Task ShouldPrintBoardCardsHelpWhenBoardCardsHelpIsRequested()
    {
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--help"],
            new DictionaryEnvironment(new Dictionary<string, string>()),
            standardOutput,
            standardError);

        Assert.Equal(0, exitCode);
        Assert.Contains("read:board-scope:jira-software", standardOutput.ToString());
        Assert.Contains("--assignee <usuario>", standardOutput.ToString());
        Assert.Equal(string.Empty, standardError.ToString());
    }

    [Fact]
    public async Task ShouldReturnConfigurationErrorWhenBoardBaseUrlIsMissing()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_BOARD_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "ana@example.com", "--output", "json"],
            environment,
            standardOutput,
            standardError);

        using var json = JsonDocument.Parse(standardError.ToString());
        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, standardOutput.ToString());
        Assert.Equal(ErrorCodes.AuthenticationOrConfigurationError, json.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("JIRA_BASE_URL", json.RootElement.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task ShouldReturnConfigurationErrorWhenBoardApiTokenIsMissing()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "issue-token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();

        var exitCode = await CliApplication.RunAsync(
            ["jira-list-board-cards", "--board-id", "45", "--assignee", "currentUser()", "--output", "json"],
            environment,
            standardOutput,
            standardError);

        using var json = JsonDocument.Parse(standardError.ToString());
        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, standardOutput.ToString());
        Assert.Contains("JIRA_BOARD_API_TOKEN", json.RootElement.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task ShouldReturnAuthenticationErrorWhenJiraReturnsUnauthorized()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("{ \"errorMessages\": [\"Unauthorized\"] }", Encoding.UTF8, "application/json")
            },
            new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("{ \"errorMessages\": [\"Unauthorized\"] }", Encoding.UTF8, "application/json")
            });

        var exitCode = await CliApplication.RunAsync(
            ["jira-get-issue", "--issue", "DYN-123", "--output", "json"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        using var json = JsonDocument.Parse(standardError.ToString());
        Assert.Equal(2, exitCode);
        Assert.Equal(string.Empty, standardOutput.ToString());
        Assert.Equal(ErrorCodes.AuthenticationOrConfigurationError, json.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task ShouldUseCardUrlAsBaseWhenJiraBaseUrlIsNotConfigured()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            JsonResponse("""{ "key": "DYN-123", "fields": {} }"""),
            JsonResponse("""{ "total": 0, "comments": [] }"""));

        var exitCode = await CliApplication.RunAsync(
            ["jira-get-issue", "--issue", "https://company.atlassian.net/browse/DYN-123"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.Equal("company.atlassian.net", httpHandler.Requests[0].RequestUri!.Host);
        Assert.Equal("api.atlassian.com", httpHandler.Requests[1].RequestUri!.Host);
    }

    [Fact]
    public async Task ShouldUseSiteApiWhenScopedApiProxyRejectsLegacyToken()
    {
        var environment = new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_API_TOKEN"] = "legacy-token"
        });
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        using var httpHandler = new QueueHttpMessageHandler(
            TenantInfoResponse(),
            new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("{ \"errorMessages\": [\"Unauthorized\"] }", Encoding.UTF8, "application/json")
            },
            JsonResponse("""{ "key": "DYN-123", "fields": {} }"""),
            JsonResponse("""{ "total": 0, "comments": [] }"""));

        var exitCode = await CliApplication.RunAsync(
            ["jira-get-issue", "--issue", "DYN-123"],
            environment,
            standardOutput,
            standardError,
            httpHandler);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, standardError.ToString());
        Assert.Equal("api.atlassian.com", httpHandler.Requests[1].RequestUri!.Host);
        Assert.Equal("company.atlassian.net", httpHandler.Requests[2].RequestUri!.Host);
        Assert.Equal("company.atlassian.net", httpHandler.Requests[3].RequestUri!.Host);
    }

    private static DictionaryEnvironment CardCreationEnvironment()
    {
        return new DictionaryEnvironment(new Dictionary<string, string>
        {
            ["JIRA_BASE_URL"] = "https://company.atlassian.net",
            ["JIRA_EMAIL"] = "developer@example.com",
            ["JIRA_CREATE_CARD_API_TOKEN"] = "create-token"
        });
    }

    private static HttpResponseMessage TenantInfoResponse()
    {
        return JsonResponse("""{ "cloudId": "cloud-id" }""");
    }

    private static HttpResponseMessage JsonResponse(string content)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };
    }

    private sealed class QueueHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses;
        private readonly List<HttpRequestMessage> _requests = [];
        private readonly List<string> _requestBodies = [];

        public QueueHttpMessageHandler(params HttpResponseMessage[] responses)
        {
            _responses = new Queue<HttpResponseMessage>(responses);
        }

        public IReadOnlyList<HttpRequestMessage> Requests => _requests;
        public IReadOnlyList<string> RequestBodies => _requestBodies;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Add(request);
            if (request.Content is not null)
            {
                _requestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            return _responses.Dequeue();
        }
    }
}
