using System.Text.Json;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Amazon.SQS;
using Amazon.SQS.Model;
using InMemoryAws;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MongoDB.Driver;

namespace WasteRegulatorTestStub.Test.TestSupport;

/// <summary>
/// The stub running in-process against a real mongod and an in-memory AWS with the same topic, queue,
/// dead-letter queue and raw subscription that CDP and compose/floci create.
/// </summary>
public sealed class StubApplication : WebApplicationFactory<Program>
{
    private const string Region = "eu-west-2";
    private static readonly TimeSpan s_waitLimit = TimeSpan.FromSeconds(10);

    private readonly InMemoryAwsCloud _cloud = new();
    private readonly IAmazonSimpleNotificationService _sns;
    private readonly IAmazonSQS _sqs;
    private readonly Dictionary<string, string?> _settings;
    private string _topicArn = "";
    private string _queueUrl = "";
    private string _deadLetterQueueUrl = "";

    private StubApplication(MongoFixture mongo, IReadOnlyDictionary<string, string?> settings)
    {
        _sns = _cloud.CreateSnsClient(Region);
        _sqs = _cloud.CreateSqsClient(Region);
        DatabaseName = $"test_{Guid.NewGuid():N}";
        Database = new MongoClient(mongo.ConnectionString).GetDatabase(DatabaseName);
        _settings = new Dictionary<string, string?>
        {
            ["Mongo:DatabaseUri"] = mongo.ConnectionString,
            ["Mongo:DatabaseName"] = DatabaseName,
            ["CompletionEventConsumer:ProcessingEnabled"] = "true",
            ["CompletionEventConsumer:WaitTimeSeconds"] = "1",
        };
        foreach (var (key, value) in settings)
        {
            _settings[key] = value;
        }
    }

    public string DatabaseName { get; }

    public IMongoDatabase Database { get; }

    public static async Task<StubApplication> Start(
        MongoFixture mongo,
        IReadOnlyDictionary<string, string?>? settings = null
    )
    {
        var stub = new StubApplication(mongo, settings ?? new Dictionary<string, string?>());
        await stub.CreateTopicAndQueues();
        stub.StartServer();
        return stub;
    }

    public Task Publish(string message) =>
        _sns.PublishAsync(new PublishRequest { TopicArn = _topicArn, Message = message });

    public async Task<string> Get(string query)
    {
        using var client = CreateClient();
        var response = await client.GetAsync($"/completion-events{query}");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Polls GET until it returns <paramref name="count"/> events, as an integration test would.</summary>
    public async Task<string> WaitForEvents(string query, int count)
    {
        var events = await Get(query);
        for (var waited = TimeSpan.Zero; Count(events) != count && waited < s_waitLimit; waited += TimeSpan.FromMilliseconds(100))
        {
            await Task.Delay(100);
            events = await Get(query);
        }

        return events;
    }

    /// <summary>Waits until the stub has taken every message off its queue, stored or dead-lettered.</summary>
    public async Task WaitForQueueToEmpty()
    {
        for (var waited = TimeSpan.Zero; waited < s_waitLimit; waited += TimeSpan.FromMilliseconds(100))
        {
            var attributes = await _sqs.GetQueueAttributesAsync(_queueUrl, ["All"]);
            if (attributes.ApproximateNumberOfMessages + attributes.ApproximateNumberOfMessagesNotVisible == 0)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The stub didn't empty its queue.");
    }

    public async Task<List<string>> DeadLetters()
    {
        var response = await _sqs.ReceiveMessageAsync(
            new ReceiveMessageRequest { QueueUrl = _deadLetterQueueUrl, MaxNumberOfMessages = 10 }
        );
        return (response.Messages ?? []).Select(message => message.Body).ToList();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(_settings));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAmazonSQS>();
            services.AddSingleton<IAmazonSQS>(_cloud.CreateSqsClient(Region));
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _sns.Dispose();
        _sqs.Dispose();
    }

    private async Task CreateTopicAndQueues()
    {
        _topicArn = (await _sns.CreateTopicAsync("waste_regulator_case_management_completion_events")).TopicArn;

        _deadLetterQueueUrl = (
            await _sqs.CreateQueueAsync("waste_regulator_test_stub_completion_events_queue-deadletter")
        ).QueueUrl;
        var deadLetterQueueArn = (await _sqs.GetQueueAttributesAsync(_deadLetterQueueUrl, ["QueueArn"])).QueueARN;

        _queueUrl = (
            await _sqs.CreateQueueAsync(
                new CreateQueueRequest
                {
                    QueueName = "waste_regulator_test_stub_completion_events_queue",
                    Attributes = new Dictionary<string, string>
                    {
                        // Unreadable messages come straight back, so they reach the dead-letter queue quickly.
                        ["VisibilityTimeout"] = "0",
                        ["RedrivePolicy"] = JsonSerializer.Serialize(
                            new { deadLetterTargetArn = deadLetterQueueArn, maxReceiveCount = 3 }
                        ),
                    },
                }
            )
        ).QueueUrl;
        var queueArn = (await _sqs.GetQueueAttributesAsync(_queueUrl, ["QueueArn"])).QueueARN;

        await _sns.SubscribeAsync(
            new SubscribeRequest
            {
                TopicArn = _topicArn,
                Protocol = "sqs",
                Endpoint = queueArn,
                Attributes = new Dictionary<string, string> { ["RawMessageDelivery"] = "true" },
            }
        );

        _settings.TryAdd("CompletionEventConsumer:QueueUrl", _queueUrl);
    }

    private static int Count(string events) => JsonDocument.Parse(events).RootElement.GetArrayLength();
}
