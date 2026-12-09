using Amazon.SQS;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using WasteRegulatorTestStub.CompletionEvents;

namespace WasteRegulatorTestStub.Health;

/// <summary>
/// Checks the stub can reach its completion events queue, the usual reason events don't turn up.
/// </summary>
public sealed class QueueHealthCheck(IAmazonSQS sqs, IOptions<CompletionEventConsumerOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        if (!options.Value.ProcessingEnabled)
        {
            return HealthCheckResult.Healthy("Processing is disabled, so the queue isn't read.");
        }

        try
        {
            await sqs.GetQueueAttributesAsync(options.Value.QueueUrl, ["QueueArn"], cancellationToken);
            return HealthCheckResult.Healthy($"Queue {options.Value.QueueUrl} is reachable.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy($"Queue {options.Value.QueueUrl} isn't reachable.", exception);
        }
    }
}
