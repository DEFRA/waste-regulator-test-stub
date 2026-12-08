using System.Net;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using WasteRegulatorTestStub.Test.TestSupport;

namespace WasteRegulatorTestStub.Test.CompletionEvents;

/// <summary>
/// Publishes events to the Case Management completion topic and reads them back from the stub's HTTP
/// API, the way the integration tests that use the stub will.
/// </summary>
public class CompletionEventStubTest(MongoFixture mongo)
{
    [Fact]
    public async Task Published_event_can_be_read_back_by_case_id_exactly_as_published()
    {
        await using var stub = await StubApplication.Start(mongo);
        var completionEvent = Event("event-1", "case-1", "declaration-1");

        await stub.Publish(completionEvent);

        (await stub.WaitForEvents("?caseId=case-1", 1)).Should().Be($"[{completionEvent}]");
    }

    [Fact]
    public async Task Published_event_can_be_read_back_by_source_system_id()
    {
        await using var stub = await StubApplication.Start(mongo);
        var completionEvent = Event("event-1", "case-1", "declaration-1");

        await stub.Publish(completionEvent);

        (await stub.WaitForEvents("?sourceSystemId=declaration-1", 1)).Should().Be($"[{completionEvent}]");
    }

    [Fact]
    public async Task Events_for_a_case_come_back_oldest_first()
    {
        await using var stub = await StubApplication.Start(mongo);
        var first = Event("event-1", "case-1", "declaration-1");
        var second = Event("event-2", "case-1", "declaration-1");

        await stub.Publish(first);
        await stub.WaitForEvents("?caseId=case-1", 1);
        await stub.Publish(second);

        (await stub.WaitForEvents("?caseId=case-1", 2)).Should().Be($"[{first},{second}]");
    }

    [Fact]
    public async Task Case_id_and_source_system_id_together_match_both()
    {
        await using var stub = await StubApplication.Start(mongo);
        var match = Event("event-2", "case-1", "declaration-2");

        await stub.Publish(Event("event-1", "case-1", "declaration-1"));
        await stub.Publish(match);
        await stub.Publish(Event("event-3", "case-2", "declaration-2"));
        await stub.WaitForQueueToEmpty();

        (await stub.Get("?caseId=case-1&sourceSystemId=declaration-2")).Should().Be($"[{match}]");
    }

    [Fact]
    public async Task Nothing_published_for_a_case_returns_an_empty_list()
    {
        await using var stub = await StubApplication.Start(mongo);

        (await stub.Get("?caseId=case-1")).Should().Be("[]");
    }

    [Fact]
    public async Task Redelivered_event_is_stored_once_and_not_dead_lettered()
    {
        await using var stub = await StubApplication.Start(mongo);
        var completionEvent = Event("event-1", "case-1", "declaration-1");

        await stub.Publish(completionEvent);
        await stub.Publish(completionEvent);
        await stub.WaitForQueueToEmpty();

        (await stub.Get("?caseId=case-1")).Should().Be($"[{completionEvent}]");
        (await stub.DeadLetters()).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_removes_only_the_matching_events()
    {
        await using var stub = await StubApplication.Start(mongo);
        using var client = stub.CreateClient();
        var otherCase = Event("event-2", "case-2", "declaration-2");
        await stub.Publish(Event("event-1", "case-1", "declaration-1"));
        await stub.Publish(otherCase);
        await stub.WaitForQueueToEmpty();

        var response = await client.DeleteAsync("/completion-events?caseId=case-1", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await stub.Get("?caseId=case-1")).Should().Be("[]");
        (await stub.Get("?caseId=case-2")).Should().Be($"[{otherCase}]");
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("DELETE")]
    public async Task Request_without_case_id_or_source_system_id_is_rejected(string method)
    {
        await using var stub = await StubApplication.Start(mongo);
        using var client = stub.CreateClient();

        var response = await client.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), "/completion-events"),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"caseId":"case-1","sourceSystemId":"declaration-1"}""")]
    [InlineData("""{"eventId":"event-1","caseId":"","sourceSystemId":"declaration-1"}""")]
    [InlineData("""{"eventId":"event-1","caseId":"case-1","sourceSystemId":42}""")]
    public async Task Unreadable_message_goes_to_the_dead_letter_queue_without_blocking_later_events(
        string unreadable
    )
    {
        await using var stub = await StubApplication.Start(mongo);
        var later = Event("event-2", "case-2", "declaration-2");

        await stub.Publish(unreadable);
        await stub.Publish(later);

        (await stub.WaitForEvents("?caseId=case-2", 1)).Should().Be($"[{later}]");
        await stub.WaitForQueueToEmpty();
        (await stub.DeadLetters()).Should().Equal(unreadable);
    }

    [Fact]
    public async Task Mongo_deletes_events_a_day_after_they_arrive()
    {
        await using var stub = await StubApplication.Start(mongo);

        var indexes = await (
            await stub.Database.GetCollection<BsonDocument>("completionEvents").Indexes.ListAsync(
                TestContext.Current.CancellationToken
            )
        ).ToListAsync(TestContext.Current.CancellationToken);

        var receivedAtIndex = indexes.Single(index => index["name"] == "receivedAt_1");
        receivedAtIndex["expireAfterSeconds"].ToInt64().Should().Be((long)TimeSpan.FromDays(1).TotalSeconds);
    }

    [Fact]
    public async Task Consuming_without_a_queue_url_stops_the_stub_starting()
    {
        var start = () =>
            StubApplication.Start(
                mongo,
                new Dictionary<string, string?> { ["CompletionEventConsumer:QueueUrl"] = "" }
            );

        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    [Fact]
    public async Task Health_check_responds()
    {
        await using var stub = await StubApplication.Start(mongo);
        using var client = stub.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static string Event(string eventId, string caseId, string sourceSystemId) =>
        $$$"""{"eventId":"{{{eventId}}}","caseId":"{{{caseId}}}","sourceSystemId":"{{{sourceSystemId}}}","payload":{"status":"Accepted"}}""";
}
