using System.Net;
using System.Text.Json;
using WasteRegulatorTestStub.Test.TestSupport;

namespace WasteRegulatorTestStub.Test.Health;

public class HealthTest(MongoFixture mongo)
{
    [Fact]
    public async Task Health_check_responds()
    {
        await using var stub = await StubApplication.Start(mongo);
        using var client = stub.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_when_mongo_and_the_queue_are_reachable()
    {
        await using var stub = await StubApplication.Start(mongo);
        using var client = stub.CreateClient();

        var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var checks = await Checks(response);
        checks.Should().Contain("mongodb", "Healthy").And.Contain("completion-events-queue", "Healthy");
    }

    [Fact]
    public async Task Not_ready_when_the_queue_is_missing_and_says_which_check_failed()
    {
        await using var stub = await StubApplication.Start(
            mongo,
            new Dictionary<string, string?>
            {
                ["CompletionEventConsumer:QueueUrl"] = "https://sqs.eu-west-2.amazonaws.com/000000000000/missing",
            }
        );
        using var client = stub.CreateClient();

        var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var live = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        ready.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var checks = await Checks(ready);
        checks.Should().Contain("mongodb", "Healthy").And.Contain("completion-events-queue", "Unhealthy");
        live.StatusCode.Should().Be(HttpStatusCode.OK, "a missing dependency shouldn't get the container replaced");
    }

    private static async Task<Dictionary<string, string>> Checks(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
        );
        return body
            .RootElement.GetProperty("checks")
            .EnumerateObject()
            .ToDictionary(check => check.Name, check => check.Value.GetProperty("status").GetString()!);
    }
}
