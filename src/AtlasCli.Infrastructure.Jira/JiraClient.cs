using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AtlasCli.Application.Jira;

namespace AtlasCli.Infrastructure.Jira;

public sealed class JiraClient : IJiraIssueGateway, IJiraBoardGateway
{
    private const string IssueFields = "summary,description,issuetype,status,priority,assignee,reporter,labels,components,attachment,created,updated";
    private const string BoardCardFields = "summary,issuetype,status,priority,assignee,updated";
    private const string SprintFieldSchema = "com.pyxis.greenhopper.jira:gh-sprint";

    private readonly HttpClient _httpClient;
    private readonly Uri _siteBaseUrl;
    private readonly JiraCredentials _credentials;
    private Uri? _requestBaseUrl;
    private bool _usesAtlassianApiProxy;

    public JiraClient(HttpClient httpClient, Uri baseUrl, JiraCredentials credentials)
    {
        _httpClient = httpClient;
        _siteBaseUrl = NormalizeBaseUrl(baseUrl);
        _credentials = credentials;
    }

    public async Task<JiraIssue> GetIssueAsync(string issueKey, CancellationToken cancellationToken = default)
    {
        var issue = await GetIssueDocumentAsync(issueKey, cancellationToken);
        var comments = await GetCommentsAsync(issueKey, cancellationToken);

        var fields = issue.GetProperty("fields");
        return new JiraIssue(
            GetString(issue, "key") ?? issueKey,
            GetString(fields, "summary") ?? string.Empty,
            ToPlainText(GetPropertyOrDefault(fields, "description")),
            GetString(GetPropertyOrDefault(fields, "issuetype"), "name") ?? string.Empty,
            GetString(GetPropertyOrDefault(fields, "status"), "name") ?? string.Empty,
            GetString(GetPropertyOrDefault(fields, "priority"), "name"),
            MapUser(GetPropertyOrDefault(fields, "assignee")),
            MapUser(GetPropertyOrDefault(fields, "reporter")),
            GetStringArray(GetPropertyOrDefault(fields, "labels")),
            GetNamedArray(GetPropertyOrDefault(fields, "components")),
            GetDateTimeOffset(fields, "created"),
            GetDateTimeOffset(fields, "updated"),
            comments,
            GetAttachments(GetPropertyOrDefault(fields, "attachment")),
            new Uri(_siteBaseUrl, $"browse/{Uri.EscapeDataString(GetString(issue, "key") ?? issueKey)}").ToString());
    }

    public async Task<IReadOnlyList<JiraBoardCard>> ListBoardCardsAsync(
        JiraBoardCardQuery query,
        CancellationToken cancellationToken = default)
    {
        var cards = new List<JiraBoardCard>();
        string? nextPageToken = null;

        while (true)
        {
            var relativeUrl = BuildBoardCardsUrl(query, nextPageToken);
            var page = await GetDocumentAsync(
                relativeUrl,
                query.BoardId.ToString(CultureInfo.InvariantCulture),
                "cards do board",
                cancellationToken);

            var issues = GetPropertyOrDefault(page, "issues");
            if (issues.ValueKind is JsonValueKind.Array)
            {
                cards.AddRange(issues.EnumerateArray().Select(MapBoardCard));
            }

            if (GetBoolean(page, "isLast"))
            {
                return cards;
            }

            nextPageToken = GetString(page, "nextPageToken");
            if (string.IsNullOrWhiteSpace(nextPageToken))
            {
                return cards;
            }
        }
    }

    public async Task<JiraCreatedCard> CreateCardAsync(
        JiraCardCreation creation,
        CancellationToken cancellationToken = default)
    {
        await EnsureBoardSprintExistsAsync(creation.BoardId, creation.SprintId, cancellationToken);
        var sprintFieldId = await GetSprintFieldIdAsync(cancellationToken);
        var fields = new Dictionary<string, object>
        {
            ["project"] = new { key = creation.ProjectKey },
            ["issuetype"] = long.TryParse(creation.IssueType, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                ? (object)new { id = creation.IssueType }
                : new { name = creation.IssueType },
            ["summary"] = creation.Summary,
            [sprintFieldId] = creation.SprintId
        };

        if (!string.IsNullOrWhiteSpace(creation.Description))
        {
            fields["description"] = new
            {
                type = "doc",
                version = 1,
                content = creation.Description.ReplaceLineEndings("\n").Split('\n').Select(line => new
                {
                    type = "paragraph",
                    content = line.Length == 0 ? [] : new[] { new { type = "text", text = line } }
                }).ToArray()
            };
        }

        var baseUrl = await GetRequestBaseUrlAsync(cancellationToken);
        var response = await SendAsync(
            HttpMethod.Post, baseUrl, "rest/api/3/issue", cancellationToken, JsonContent.Create(new { fields }));

        if (!response.IsSuccessStatusCode)
        {
            throw new JiraApiException(response.StatusCode,
                BuildErrorMessage(creation.ProjectKey, "card no projeto", response.StatusCode, response.Content, "criar"));
        }

        var key = GetString(ParseDocument(response.Content), "key");
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new JiraApiException(response.StatusCode,
                "Jira confirmou a criacao do card, mas nao retornou a chave. Verifique a sprint antes de repetir o comando.");
        }

        var url = new Uri(_siteBaseUrl, $"browse/{Uri.EscapeDataString(key)}").ToString();
        return new JiraCreatedCard(key, creation.BoardId, creation.SprintId, url);
    }

    private async Task EnsureBoardSprintExistsAsync(long boardId, long sprintId, CancellationToken cancellationToken)
    {
        var boardReference = boardId.ToString(CultureInfo.InvariantCulture);
        var startAt = 0;

        while (true)
        {
            var page = await GetDocumentAsync(
                $"rest/agile/1.0/board/{boardReference}/sprint?state=active,future&startAt={startAt}&maxResults=50",
                boardReference,
                "sprints do board",
                cancellationToken);

            var sprints = GetPropertyOrDefault(page, "values");
            if (sprints.ValueKind is not JsonValueKind.Array)
            {
                throw new JiraApiException(System.Net.HttpStatusCode.OK,
                    $"Jira retornou uma lista invalida de sprints para o board {boardId}.");
            }

            if (sprints.EnumerateArray().Any(sprint =>
                GetInt64(sprint, "id") == sprintId && GetString(sprint, "state") is "active" or "future"))
            {
                return;
            }

            if (GetBoolean(page, "isLast") || sprints.GetArrayLength() == 0)
            {
                throw new JiraApiException(System.Net.HttpStatusCode.NotFound,
                    $"Sprint {sprintId} nao encontrada entre as sprints ativas ou futuras do board {boardId}.");
            }

            startAt += sprints.GetArrayLength();
        }
    }

    private async Task<string> GetSprintFieldIdAsync(CancellationToken cancellationToken)
    {
        var fields = await GetDocumentAsync("rest/api/3/field", "Sprint", "campo", cancellationToken);
        if (fields.ValueKind is JsonValueKind.Array)
        {
            foreach (var field in fields.EnumerateArray())
            {
                var id = GetString(field, "id");
                if (id?.StartsWith("customfield_", StringComparison.Ordinal) == true
                    && GetString(GetPropertyOrDefault(field, "schema"), "custom") == SprintFieldSchema)
                {
                    return id;
                }
            }
        }

        throw new JiraApiException(System.Net.HttpStatusCode.NotFound,
            "O campo Sprint nao foi encontrado entre os campos visiveis para a conta Jira.");
    }

    private async Task<JsonElement> GetIssueDocumentAsync(string issueKey, CancellationToken cancellationToken)
    {
        var relativeUrl = $"rest/api/3/issue/{Uri.EscapeDataString(issueKey)}?fields={Uri.EscapeDataString(IssueFields)}";
        return await GetDocumentAsync(relativeUrl, issueKey, "card", cancellationToken);
    }

    private async Task<IReadOnlyList<JiraComment>> GetCommentsAsync(string issueKey, CancellationToken cancellationToken)
    {
        var comments = new List<JiraComment>();
        var startAt = 0;

        while (true)
        {
            var relativeUrl = $"rest/api/3/issue/{Uri.EscapeDataString(issueKey)}/comment?startAt={startAt}&maxResults=100";
            var page = await GetDocumentAsync(relativeUrl, issueKey, "comentarios", cancellationToken);

            if (!page.TryGetProperty("comments", out var pageComments) || pageComments.ValueKind is not JsonValueKind.Array)
            {
                return comments;
            }

            foreach (var comment in pageComments.EnumerateArray())
            {
                comments.Add(new JiraComment(
                    GetString(comment, "id") ?? string.Empty,
                    MapUser(GetPropertyOrDefault(comment, "author")),
                    ToPlainText(GetPropertyOrDefault(comment, "body")),
                    GetDateTimeOffset(comment, "created"),
                    GetDateTimeOffset(comment, "updated")));
            }

            var total = GetInt32(page, "total");
            if (comments.Count >= total || pageComments.GetArrayLength() is 0)
            {
                return comments;
            }

            startAt += pageComments.GetArrayLength();
        }
    }

    private string BuildBoardCardsUrl(JiraBoardCardQuery query, string? nextPageToken)
    {
        var parameters = new List<string>
        {
            "maxResults=100",
            $"jql={Uri.EscapeDataString(BuildBoardCardsJql(query))}",
            $"fields={Uri.EscapeDataString(BoardCardFields)}"
        };

        if (!string.IsNullOrWhiteSpace(nextPageToken))
        {
            parameters.Add($"nextPageToken={Uri.EscapeDataString(nextPageToken)}");
        }

        return $"rest/software/1.0/board/{query.BoardId.ToString(CultureInfo.InvariantCulture)}/issue?{string.Join("&", parameters)}";
    }

    private static string BuildBoardCardsJql(JiraBoardCardQuery query)
    {
        var assigneeValue = string.Equals(query.Assignee.Trim(), "currentUser()", StringComparison.OrdinalIgnoreCase)
            ? "currentUser()"
            : QuoteJqlValue(query.Assignee);
        var clauses = new List<string> { $"assignee = {assigneeValue}" };

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            clauses.Add($"status = {QuoteJqlValue(query.Status)}");
        }

        if (!string.IsNullOrWhiteSpace(query.Sprint))
        {
            var sprintValue = long.TryParse(query.Sprint, out var sprintId) && sprintId > 0
                ? sprintId.ToString(CultureInfo.InvariantCulture)
                : QuoteJqlValue(query.Sprint);
            clauses.Add($"sprint = {sprintValue}");
        }

        return string.Join(" AND ", clauses);
    }

    private static string QuoteJqlValue(string value)
    {
        var escapedValue = value.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escapedValue}\"";
    }

    private async Task<JsonElement> GetDocumentAsync(
        string relativeUrl,
        string resourceReference,
        string resourceName,
        CancellationToken cancellationToken)
    {
        var requestBaseUrl = await GetRequestBaseUrlAsync(cancellationToken);
        var response = await SendAsync(HttpMethod.Get, requestBaseUrl, relativeUrl, cancellationToken);

        if (!response.IsSuccessStatusCode
            && _usesAtlassianApiProxy
            && response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            var directResponse = await SendAsync(HttpMethod.Get, _siteBaseUrl, relativeUrl, cancellationToken);
            if (directResponse.IsSuccessStatusCode)
            {
                _requestBaseUrl = _siteBaseUrl;
                _usesAtlassianApiProxy = false;
                return ParseDocument(directResponse.Content);
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new JiraApiException(
                response.StatusCode,
                BuildErrorMessage(resourceReference, resourceName, response.StatusCode, response.Content));
        }

        return ParseDocument(response.Content);
    }

    private async Task<JiraHttpResponse> SendAsync(
        HttpMethod method,
        Uri baseUrl,
        string relativeUrl,
        CancellationToken cancellationToken,
        HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(baseUrl, relativeUrl)) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", _credentials.ToBasicAuthenticationParameter());

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
        return new JiraHttpResponse(response.StatusCode, responseContent);
    }

    private async Task<Uri> GetRequestBaseUrlAsync(CancellationToken cancellationToken)
    {
        if (_requestBaseUrl is not null)
        {
            return _requestBaseUrl;
        }

        var cloudId = await TryGetCloudIdAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(cloudId))
        {
            _requestBaseUrl = new Uri($"https://api.atlassian.com/ex/jira/{Uri.EscapeDataString(cloudId)}/", UriKind.Absolute);
            _usesAtlassianApiProxy = true;
            return _requestBaseUrl;
        }

        _requestBaseUrl = _siteBaseUrl;
        _usesAtlassianApiProxy = false;
        return _requestBaseUrl;
    }

    private async Task<string?> TryGetCloudIdAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_siteBaseUrl, "_edge/tenant_info"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
            return GetString(document.RootElement, "cloudId");
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement ParseDocument(string content)
    {
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
    }

    private IReadOnlyList<JiraAttachment> GetAttachments(JsonElement attachments)
    {
        if (attachments.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        return attachments.EnumerateArray()
            .Select(attachment =>
            {
                var id = GetString(attachment, "id") ?? string.Empty;
                var contentUrl = GetString(attachment, "content")
                    ?? new Uri(_siteBaseUrl, $"rest/api/3/attachment/content/{Uri.EscapeDataString(id)}").ToString();

                return new JiraAttachment(
                    id,
                    GetString(attachment, "filename") ?? string.Empty,
                    GetString(attachment, "mimeType"),
                    GetInt64(attachment, "size"),
                    GetDateTimeOffset(attachment, "created"),
                    MapUser(GetPropertyOrDefault(attachment, "author")),
                    contentUrl);
            })
            .ToArray();
    }

    private static Uri NormalizeBaseUrl(Uri baseUrl)
    {
        if (!baseUrl.IsAbsoluteUri || baseUrl.Scheme is not ("https" or "http"))
        {
            throw new ArgumentException("JIRA_BASE_URL deve ser uma URL HTTP ou HTTPS valida.", nameof(baseUrl));
        }

        var value = baseUrl.ToString().TrimEnd('/');
        const string apiSuffix = "/rest/api/3";

        if (value.EndsWith(apiSuffix, StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^apiSuffix.Length];
        }

        return new Uri($"{value}/", UriKind.Absolute);
    }

    private JiraBoardCard MapBoardCard(JsonElement issue)
    {
        var key = GetString(issue, "key") ?? string.Empty;
        var fields = GetPropertyOrDefault(issue, "fields");

        return new JiraBoardCard(
            key,
            GetString(fields, "summary") ?? string.Empty,
            GetString(GetPropertyOrDefault(fields, "issuetype"), "name") ?? string.Empty,
            GetString(GetPropertyOrDefault(fields, "status"), "name") ?? string.Empty,
            GetString(GetPropertyOrDefault(fields, "priority"), "name"),
            MapUser(GetPropertyOrDefault(fields, "assignee")),
            GetDateTimeOffset(fields, "updated"),
            new Uri(_siteBaseUrl, $"browse/{Uri.EscapeDataString(key)}").ToString());
    }

    private static string BuildErrorMessage(
        string resourceReference, string resourceName, System.Net.HttpStatusCode statusCode, string content,
        string operation = "consultar")
    {
        var details = TryGetErrorDetails(content);
        var suffix = string.IsNullOrWhiteSpace(details) ? string.Empty : $" Detalhes: {details}";
        return $"Jira retornou {(int)statusCode} ao {operation} {resourceName} {resourceReference}.{suffix}";
    }

    private static string? TryGetErrorDetails(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            var messages = new List<string>();

            if (root.TryGetProperty("errorMessages", out var errorMessages) && errorMessages.ValueKind is JsonValueKind.Array)
            {
                messages.AddRange(errorMessages.EnumerateArray()
                    .Where(item => item.ValueKind is JsonValueKind.String)
                    .Select(item => item.GetString()!)
                    .Where(message => !string.IsNullOrWhiteSpace(message)));
            }

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind is JsonValueKind.Object)
            {
                messages.AddRange(errors.EnumerateObject()
                    .Select(property => property.Value.GetString())
                    .Where(message => !string.IsNullOrWhiteSpace(message))!);
            }

            return messages.Count is 0 ? null : string.Join(" ", messages);
        }
        catch (JsonException)
        {
            return content.Trim();
        }
    }

    private static JiraUser? MapUser(JsonElement user)
    {
        if (user.ValueKind is not JsonValueKind.Object)
        {
            return null;
        }

        var displayName = GetString(user, "displayName");
        return string.IsNullOrWhiteSpace(displayName)
            ? null
            : new JiraUser(displayName, GetString(user, "accountId"));
    }

    private static IReadOnlyList<string> GetStringArray(JsonElement values)
    {
        return values.ValueKind is not JsonValueKind.Array
            ? []
            : values.EnumerateArray()
                .Where(value => value.ValueKind is JsonValueKind.String)
                .Select(value => value.GetString())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!)
                .ToArray();
    }

    private static IReadOnlyList<string> GetNamedArray(JsonElement values)
    {
        return values.ValueKind is not JsonValueKind.Array
            ? []
            : values.EnumerateArray()
                .Select(value => GetString(value, "name"))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!)
                .ToArray();
    }

    private static JsonElement GetPropertyOrDefault(JsonElement element, string propertyName)
    {
        return element.ValueKind is JsonValueKind.Object && element.TryGetProperty(propertyName, out var value)
            ? value
            : default;
    }

    private static string? GetString(JsonElement element, string propertyName)
    {
        return GetPropertyOrDefault(element, propertyName).ValueKind is JsonValueKind.String
            ? GetPropertyOrDefault(element, propertyName).GetString()
            : null;
    }

    private static int GetInt32(JsonElement element, string propertyName)
    {
        var property = GetPropertyOrDefault(element, propertyName);
        return property.ValueKind is JsonValueKind.Number && property.TryGetInt32(out var value) ? value : 0;
    }

    private static bool GetBoolean(JsonElement element, string propertyName)
    {
        var property = GetPropertyOrDefault(element, propertyName);
        return property.ValueKind is JsonValueKind.True;
    }

    private static long? GetInt64(JsonElement element, string propertyName)
    {
        var property = GetPropertyOrDefault(element, propertyName);
        return property.ValueKind is JsonValueKind.Number && property.TryGetInt64(out var value) ? value : null;
    }

    private static DateTimeOffset? GetDateTimeOffset(JsonElement element, string propertyName)
    {
        var property = GetPropertyOrDefault(element, propertyName);
        return property.ValueKind is JsonValueKind.String && property.TryGetDateTimeOffset(out var value) ? value : null;
    }

    private static string ToPlainText(JsonElement document)
    {
        if (document.ValueKind is JsonValueKind.String)
        {
            return document.GetString() ?? string.Empty;
        }

        if (document.ValueKind is not JsonValueKind.Object)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        AppendText(document, builder);
        return builder.ToString().Trim();
    }

    private static void AppendText(JsonElement node, StringBuilder builder)
    {
        var type = GetString(node, "type");

        if (type is "text")
        {
            builder.Append(GetString(node, "text"));
            return;
        }

        if (type is "hardBreak")
        {
            builder.AppendLine();
            return;
        }

        if (type is "mention" or "emoji")
        {
            builder.Append(GetString(GetPropertyOrDefault(node, "attrs"), "text"));
            return;
        }

        if (type is "inlineCard")
        {
            builder.Append(GetString(GetPropertyOrDefault(node, "attrs"), "url"));
            return;
        }

        var beforeLength = builder.Length;
        var content = GetPropertyOrDefault(node, "content");
        if (content.ValueKind is JsonValueKind.Array)
        {
            foreach (var child in content.EnumerateArray())
            {
                AppendText(child, builder);
            }
        }

        if (builder.Length > beforeLength && type is "paragraph" or "heading" or "blockquote" or "listItem" or "tableRow")
        {
            builder.AppendLine();
        }
    }

    private sealed record JiraHttpResponse(System.Net.HttpStatusCode StatusCode, string Content)
    {
        public bool IsSuccessStatusCode => (int)StatusCode is >= 200 and <= 299;
    }
}
