using Amazon.Runtime;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Goa.Clients.Core.Configuration;
using Goa.Clients.Testing;
using Goa.Clients.Sns;

namespace Goa.Clients.Sns.Benchmarks.Infrastructure;

/// <summary>
/// The Goa client and the AWS SDK client under benchmark, both talking to Floci over HTTP.
/// </summary>
public class FlociFixture : IAsyncDisposable
{
    private FlociBackend? _floci;
    private ServiceProvider? _serviceProvider;

    public ISnsClient GoaClient { get; private set; } = null!;
    public AmazonSimpleNotificationServiceClient AwsSdkClient { get; private set; } = null!;
    public string TopicArn { get; private set; } = string.Empty;
    public string ServiceUrl { get; private set; } = string.Empty;

    public async Task StartAsync()
    {
        _floci = await FlociBackend.StartFlociContainerAsync(AwsService.Sns);
        ServiceUrl = _floci.GetServiceUrl(AwsService.Sns).TrimEnd('/');

        AwsSdkClient = new AmazonSimpleNotificationServiceClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonSimpleNotificationServiceConfig
            {
                ServiceURL = ServiceUrl,
                AuthenticationRegion = "us-east-1"
            });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddSns(config =>
        {
            config.ServiceUrl = ServiceUrl;
            config.Region = "us-east-1";
        });
        // After the service: the credential chain tries the most recently registered provider first.
        services.AddStaticCredentials(AwsTestBackend.AccessKey, AwsTestBackend.SecretKey);

        _serviceProvider = services.BuildServiceProvider();
        GoaClient = _serviceProvider.GetRequiredService<ISnsClient>();

        var createResult = await AwsSdkClient.CreateTopicAsync(new CreateTopicRequest { Name = "benchmark-topic" });
        TopicArn = createResult.TopicArn;
    }

    public async ValueTask DisposeAsync()
    {
        AwsSdkClient?.Dispose();
        _serviceProvider?.Dispose();

        if (_floci != null)
            await _floci.DisposeAsync();
    }
}
