using System.ComponentModel.DataAnnotations;

namespace WasteRegulatorTestStub.CompletionEvents;

public sealed record CompletionEventConsumerOptions
{
    public const string SectionName = "CompletionEventConsumer";

    /// <summary>Set by cdp-app-config in each environment that consumes events.</summary>
    public string? QueueUrl { get; init; }

    public bool ProcessingEnabled { get; init; }

    [Range(1, 10)]
    public int BatchSize { get; init; } = 10;

    [Range(0, 20)]
    public int WaitTimeSeconds { get; init; } = 20;
}