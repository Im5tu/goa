using Amazon.EventBridge;
using Amazon.Runtime;
using Goa.Clients.Core.Configuration;
using Goa.Clients.Testing;
using Goa.Clients.EventBridge;

namespace Goa.Clients.EventBridge.Benchmarks.Infrastructure;

/// <summary>
/// The Goa client and the AWS SDK client under benchmark, both talking to Floci over HTTP.
/// </summary>
public class FlociFixture : IAsyncDisposable
{
    private FlociBackend? _floci;
    private ServiceProvider? _serviceProvider;

    public IEventBridgeClient GoaClient { get; private set; } = null!;
    public AmazonEventBridgeClient AwsSdkClient { get; private set; } = null!;
    public string ServiceUrl { get; private set; } = string.Empty;

    public async Task StartAsync()
    {
        _floci = await FlociBackend.StartFlociContainerAsync(AwsService.EventBridge);
        ServiceUrl = _floci.GetServiceUrl(AwsService.EventBridge).TrimEnd('/');

        AwsSdkClient = new AmazonEventBridgeClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonEventBridgeConfig
            {
                ServiceURL = ServiceUrl,
                AuthenticationRegion = "us-east-1"
            });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddEventBridge(config =>
        {
            config.ServiceUrl = ServiceUrl;
            config.Region = "us-east-1";
        });
        // After the service: the credential chain tries the most recently registered provider first.
        services.AddStaticCredentials(AwsTestBackend.AccessKey, AwsTestBackend.SecretKey);

        _serviceProvider = services.BuildServiceProvider();
        GoaClient = _serviceProvider.GetRequiredService<IEventBridgeClient>();
    }

    public async ValueTask DisposeAsync()
    {
        AwsSdkClient?.Dispose();
        _serviceProvider?.Dispose();

        if (_floci != null)
            await _floci.DisposeAsync();
    }
}
