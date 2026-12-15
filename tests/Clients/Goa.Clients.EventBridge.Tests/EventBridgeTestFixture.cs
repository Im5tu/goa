using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.EventBridge.Tests;

/// <summary>
/// A real <see cref="IEventBridgeClient"/> connected to the test backend <c>GOA_TEST_BACKEND</c> selects
/// (see <see cref="AwsTestBackend"/>).
/// </summary>
public class EventBridgeTestFixture : IAsyncInitializer, IAsyncDisposable
{
    // The name AddEventBridge registers the client's HttpClient under (EventBridgeServiceClient is internal).
    private const string HttpClientName = "EventBridgeServiceClient";

    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;

    public IEventBridgeClient EventBridgeClient { get; private set; } = null!;
    public string TestEventBusName { get; } = $"test-event-bus-{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.EventBridge);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddEventBridge(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.EventBridge);
            config.Region = _aws.Region;
        });
        _aws.ConnectGoaClient(services, HttpClientName, AwsService.EventBridge);

        _serviceProvider = services.BuildServiceProvider();
        EventBridgeClient = _serviceProvider.GetRequiredService<IEventBridgeClient>();

        // The AWS SDK sets up the event bus, so the tests check Goa against what the SDK creates.
        using var sdkClient = new AmazonEventBridgeClient(
            _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonEventBridgeConfig(), AwsService.EventBridge));
        await sdkClient.CreateEventBusAsync(new CreateEventBusRequest { Name = TestEventBusName });
    }

    public async ValueTask DisposeAsync()
    {
        _serviceProvider?.Dispose();
        if (_aws is not null)
        {
            await AwsTestBackend.TryCleanUpAsync($"test event bus {TestEventBusName}", async () =>
            {
                using var sdkClient = new AmazonEventBridgeClient(
                    _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonEventBridgeConfig(), AwsService.EventBridge));
                await sdkClient.DeleteEventBusAsync(new DeleteEventBusRequest { Name = TestEventBusName });
            });
            await _aws.DisposeAsync();
        }
        GC.SuppressFinalize(this);
    }
}
