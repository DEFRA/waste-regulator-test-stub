using System.Diagnostics.CodeAnalysis;
using MongoDB.Driver;
using WasteRegulatorTestStub.Utils.Mongo;

namespace WasteRegulatorTestStub.CompletionEvents;

public interface ICompletionEventStore
{
    Task Add(CompletionEvent completionEvent, CancellationToken cancellationToken);

    Task<IReadOnlyList<CompletionEvent>> Find(CompletionEventQuery query, CancellationToken cancellationToken);

    Task Delete(CompletionEventQuery query, CancellationToken cancellationToken);
}

[ExcludeFromCodeCoverage]
public sealed class CompletionEventStore(IMongoDbClientFactory connectionFactory, ILoggerFactory loggerFactory)
    : MongoService<CompletionEvent>(connectionFactory, "completionEvents", loggerFactory), ICompletionEventStore
{
    public async Task Add(CompletionEvent completionEvent, CancellationToken cancellationToken)
    {
        try
        {
            await Collection.InsertOneAsync(completionEvent, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            Logger.LogInformation("Completion event {EventId} is already stored", completionEvent.EventId);
        }
    }

    public async Task<IReadOnlyList<CompletionEvent>> Find(
        CompletionEventQuery query,
        CancellationToken cancellationToken
    ) =>
        await Collection
            .Find(Filter(query))
            .SortBy(completionEvent => completionEvent.ReceivedAt)
            .ToListAsync(cancellationToken);

    public async Task Delete(CompletionEventQuery query, CancellationToken cancellationToken) =>
        await Collection.DeleteManyAsync(Filter(query), cancellationToken);

    protected override List<CreateIndexModel<CompletionEvent>> DefineIndexes(
        IndexKeysDefinitionBuilder<CompletionEvent> builder
    ) =>
        [
            new(builder.Ascending(completionEvent => completionEvent.CaseId)),
            new(builder.Ascending(completionEvent => completionEvent.SourceSystemId)),
            new(
                builder.Ascending(completionEvent => completionEvent.ReceivedAt),
                new CreateIndexOptions { ExpireAfter = TimeSpan.FromDays(1) }
            ),
        ];

    private static FilterDefinition<CompletionEvent> Filter(CompletionEventQuery query)
    {
        var filter = Builders<CompletionEvent>.Filter;
        var conditions = new List<FilterDefinition<CompletionEvent>>();

        if (query.CaseId is not null)
        {
            conditions.Add(filter.Eq(completionEvent => completionEvent.CaseId, query.CaseId));
        }

        if (query.SourceSystemId is not null)
        {
            conditions.Add(filter.Eq(completionEvent => completionEvent.SourceSystemId, query.SourceSystemId));
        }

        return filter.And(conditions);
    }
}