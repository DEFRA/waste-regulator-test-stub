using Amazon.SQS;

namespace WasteRegulatorTestStub.CompletionEvents;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCompletionEvents(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<CompletionEventConsumerOptions>()
            .Bind(configuration.GetSection(CompletionEventConsumerOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => !options.ProcessingEnabled || !string.IsNullOrEmpty(options.QueueUrl),
                $"{CompletionEventConsumerOptions.SectionName}:QueueUrl is required when processing is enabled"
            )
            .ValidateOnStart();

        services.AddDefaultAWSOptions(configuration.GetAWSOptions());
        services.AddAWSService<IAmazonSQS>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICompletionEventStore, CompletionEventStore>();
        services.AddHostedService<CompletionEventConsumer>();

        return services;
    }
}