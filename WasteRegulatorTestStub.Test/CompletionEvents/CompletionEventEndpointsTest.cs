using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.SQS;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using WasteRegulatorTestStub.CompletionEvents;

namespace WasteRegulatorTestStub.Test.CompletionEvents;

public class CompletionEventEndpointsTest
{
    [Fact]
    public async Task Get_by_case_id_returns_stored_message_bodies()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();
        factory.Store.Find(new CompletionEventQuery("case-1", null), Arg.Any<CancellationToken>())
            .Returns([
                StoredEvent("""{"eventId":"event-1","caseId":"case-1","payload":{"status":"Accepted"}}"""),
            ]);

        // Act
        var response = await client.GetAsync("/completion-events?caseId=case-1", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = await response.Content.ReadFromJsonAsync<JsonElement[]>(cancellationToken);
        var completionEvent = Assert.Single(events!);
        Assert.Equal("event-1", completionEvent.GetProperty("eventId").GetString());
        Assert.Equal("Accepted", completionEvent.GetProperty("payload").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Get_by_source_system_id_returns_empty_array_when_nothing_matches()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();
        factory.Store.Find(new CompletionEventQuery(null, "declaration-1"), Arg.Any<CancellationToken>())
            .Returns([]);

        // Act
        var response = await client.GetAsync("/completion-events?sourceSystemId=declaration-1", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    public async Task Get_without_case_id_or_source_system_id_returns_bad_request()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/completion-events", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_by_case_id_deletes_matching_events()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/completion-events?caseId=case-1", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await factory.Store.Received().Delete(new CompletionEventQuery("case-1", null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_without_case_id_or_source_system_id_returns_bad_request()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.DeleteAsync("/completion-events", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_available()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static CompletionEvent StoredEvent(string body) =>
        new()
        {
            EventId = "event-1",
            CaseId = "case-1",
            SourceSystemId = "declaration-1",
            ReceivedAt = DateTime.UtcNow,
            Body = body,
        };

    private sealed class TestApplicationFactory : WebApplicationFactory<Program>
    {
        public readonly ICompletionEventStore Store = Substitute.For<ICompletionEventStore>();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICompletionEventStore>();
                services.AddSingleton(Store);
                services.RemoveAll<IAmazonSQS>();
                services.AddSingleton(Substitute.For<IAmazonSQS>());
            });
        }
    }
}