using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using Microsoft.Extensions.Options;

namespace WasteRegulatorTestStub.CompletionEvents;

/// <summary>
/// Stores each case completion event from the queue. A message that can't be read or stored is left on the
/// queue, so SQS retries it and eventually moves it to the dead-letter queue.
/// </summary>
public sealed class CompletionEventConsumer(
    IAmazonSQS sqsClient,
    ICompletionEventStore store,
    TimeProvider timeProvider,
    IOptions<CompletionEventConsumerOptions> options,
    ILogger<CompletionEventConsumer> logger
) : BackgroundService
{
    private static readonly TimeSpan s_receiveFailureDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ProcessingEnabled)
        {
            logger.LogWarning("Completion event consumption is off");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReceiveBatch(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Receiving completion events failed");
                await Task.Delay(s_receiveFailureDelay, stoppingToken);
            }
        }
    }

    public async Task ReceiveBatch(CancellationToken cancellationToken)
    {
        var response = await sqsClient.ReceiveMessageAsync(
            new ReceiveMessageRequest
            {
                QueueUrl = options.Value.QueueUrl,
                MaxNumberOfMessages = options.Value.BatchSize,
                WaitTimeSeconds = options.Value.WaitTimeSeconds,
            },
            cancellationToken
        );

        foreach (var message in response.Messages ?? [])
        {
            try
            {
                var completionEvent = Read(message);
                await store.Add(completionEvent, cancellationToken);
                await sqsClient.DeleteMessageAsync(options.Value.QueueUrl, message.ReceiptHandle, cancellationToken);
                logger.LogInformation(
                    "Stored completion event {EventId} for case {CaseId} and source system {SourceSystemId}",
                    completionEvent.EventId,
                    completionEvent.CaseId,
                    completionEvent.SourceSystemId
                );
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Storing completion event from SQS message {MessageId} failed", message.MessageId);
            }
        }
    }

    private CompletionEvent Read(Message message)
    {
        using var document = JsonDocument.Parse(message.Body);
        var root = document.RootElement;

        return new CompletionEvent
        {
            EventId = RequiredString(root, "eventId"),
            CaseId = RequiredString(root, "caseId"),
            SourceSystemId = RequiredString(root, "sourceSystemId"),
            ReceivedAt = timeProvider.GetUtcNow().UtcDateTime,
            Body = message.Body,
        };
    }

    private static string RequiredString(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var property)
        && property.ValueKind == JsonValueKind.String
        && property.GetString() is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Completion event has no {propertyName}.");
}