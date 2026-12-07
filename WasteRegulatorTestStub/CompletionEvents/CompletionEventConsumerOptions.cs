using System.ComponentModel.DataAnnotations;

namespace WasteRegulatorTestStub.CompletionEvents;

public sealed record CompletionEventConsumerOptions
{
    public const string SectionName = "CompletionEventConsumer";

    [Required]
    public required string QueueUrl { get; init; }

    public bool ProcessingEnabled { get; init; }

    [Range(1, 10)]
    public int BatchSize { get; init; } = 10;

    [Range(0, 20)]
    public int WaitTimeSeconds { get; init; } = 20;
}