namespace AtlasCli.Application.Jira;

public interface IJiraBoardGateway
{
    Task<IReadOnlyList<JiraBoardCard>> ListBoardCardsAsync(
        JiraBoardCardQuery query,
        CancellationToken cancellationToken = default);

    Task<JiraCreatedCard> CreateCardAsync(
        JiraCardCreation creation,
        CancellationToken cancellationToken = default);
}
