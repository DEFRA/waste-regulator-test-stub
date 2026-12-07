using Amazon.SQS;
using Amazon.SQS.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using WasteRegulatorTestStub.CompletionEvents;

namespace WasteRegulatorTestStub.Test.CompletionEvents;

public class CompletionEventConsumerTest
{
    private const string QueueUrl = "http://localhost:4566/000000000000/completion_events_queue";

    private readonly IAmazonSQS _sqsClient = Substitute.For<IAmazonSQS>();
    private readonly ICompletionEventStore _store = Substitute.For<ICompletionEventStore>();

    [Fact]
    public async Task ReceiveBatch_stores_message_body_as_received_and_deletes_message()
    {
        // Arrange
        var receivedAt = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        const string body = """
            {"eventId":"event-1","caseId":"case-1","sourceSystemId":"declaration-1","payload":{"status":"Accepted"}}
            """;
        QueueReturns(new Message { MessageId = "message-1", ReceiptHandle = "receipt-1", Body = body });
        var consumer = CreateConsumer(receivedAt);

        // Act
        await consumer.ReceiveBatch(TestContext.Current.CancellationToken);

        // Assert
        await _store.Received().Add(
            new CompletionEvent
            {
                EventId = "event-1",
                CaseId = "case-1",
                SourceSystemId = "declaration-1",
                ReceivedAt = receivedAt.UtcDateTime,
                Body = body,
            },
            Arg.Any<CancellationToken>()
        );
        await _sqsClient.Received().DeleteMessageAsync(QueueUrl, "receipt-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReceiveBatch_leaves_message_without_event_id_on_queue()
    {
        // Arrange
        QueueReturns(
            new Message
            {
                MessageId = "message-1",
                ReceiptHandle = "receipt-1",
                Body = """{"caseId":"case-1","sourceSystemId":"declaration-1"}""",
            }
        );
        var consumer = CreateConsumer(DateTimeOffset.UtcNow);

        // Act
        await consumer.ReceiveBatch(TestContext.Current.CancellationToken);

        // Assert
        await _sqsClient.DidNotReceive()
            .DeleteMessageAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReceiveBatch_stores_later_messages_after_an_unreadable_one()
    {
        // Arrange
        QueueReturns(
            new Message { MessageId = "message-1", ReceiptHandle = "receipt-1", Body = "not json" },
            new Message
            {
                MessageId = "message-2",
                ReceiptHandle = "receipt-2",
                Body = """{"eventId":"event-2","caseId":"case-2","sourceSystemId":"declaration-2"}""",
            }
        );
        var consumer = CreateConsumer(DateTimeOffset.UtcNow);

        // Act
        await consumer.ReceiveBatch(TestContext.Current.CancellationToken);

        // Assert
        await _sqsClient.Received().DeleteMessageAsync(QueueUrl, "receipt-2", Arg.Any<CancellationToken>());
    }

    private void QueueReturns(params Message[] messages) =>
        _sqsClient
            .ReceiveMessageAsync(Arg.Is<ReceiveMessageRequest>(request => request.QueueUrl == QueueUrl), Arg.Any<CancellationToken>())
            .Returns(new ReceiveMessageResponse { Messages = [.. messages] });

    private CompletionEventConsumer CreateConsumer(DateTimeOffset now) =>
        new(
            _sqsClient,
            _store,
            new FixedTimeProvider(now),
            Options.Create(new CompletionEventConsumerOptions { QueueUrl = QueueUrl, ProcessingEnabled = true }),
            NullLogger<CompletionEventConsumer>.Instance
        );

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}