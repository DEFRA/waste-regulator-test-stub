using MongoDB.Bson.Serialization.Attributes;

namespace WasteRegulatorTestStub.CompletionEvents;

public sealed record CompletionEvent
{
    [BsonId]
    public required string EventId { get; init; }

    public required string CaseId { get; init; }

    public required string SourceSystemId { get; init; }

    public required DateTime ReceivedAt { get; init; }

    /// <summary>The SQS message body exactly as it was received.</summary>
    public required string Body { get; init; }
}