namespace AtlasCli.Application.Jira;

public sealed class JiraBoardApplicationService
{
    private readonly IJiraBoardGateway _gateway;

    public JiraBoardApplicationService(IJiraBoardGateway gateway)
    {
        _gateway = gateway;
    }

    public Task<IReadOnlyList<JiraBoardCard>> ListCardsAsync(
        JiraBoardCardQuery query,
        CancellationToken cancellationToken = default)
    {
        return _gateway.ListBoardCardsAsync(query, cancellationToken);
    }

    public Task<JiraCreatedCard> CreateCardAsync(
        JiraCardCreation creation,
        CancellationToken cancellationToken = default)
    {
        return _gateway.CreateCardAsync(creation, cancellationToken);
    }
}
