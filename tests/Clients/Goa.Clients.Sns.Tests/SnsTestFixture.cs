using Amazon.SimpleNotificationService;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.Sns.Tests;

/// <summary>
/// A real <see cref="ISnsClient"/> connected to the test backend <c>GOA_TEST_BACKEND</c> selects
/// (see <see cref="AwsTestBackend"/>).
/// </summary>
public class SnsTestFixture : IAsyncInitializer, IAsyncDisposable
{
    // The name AddSns registers the client's HttpClient under (SnsServiceClient is internal).
    private const string HttpClientName = "SnsServiceClient";

    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;

    public ISnsClient SnsClient { get; private set; } = null!;
    public string TestTopicArn { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.Sns);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSns(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.Sns);
            config.Region = _aws.Region;
        });
        _aws.ConnectGoaClient(services, HttpClientName, AwsService.Sns);

        _serviceProvider = services.BuildServiceProvider();
        SnsClient = _serviceProvider.GetRequiredService<ISnsClient>();

        // The AWS SDK sets up the topic, so the tests check Goa against what the SDK creates.
        using var sdkClient = new AmazonSimpleNotificationServiceClient(
            _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonSimpleNotificationServiceConfig(), AwsService.Sns));
        TestTopicArn = (await sdkClient.CreateTopicAsync($"test-topic-{Guid.NewGuid():N}")).TopicArn;
    }

    public async ValueTask DisposeAsync()
    {
        _serviceProvider?.Dispose();
        if (_aws is not null)
        {
            if (TestTopicArn.Length > 0)
            {
                await AwsTestBackend.TryCleanUpAsync($"test topic {TestTopicArn}", async () =>
                {
                    using var sdkClient = new AmazonSimpleNotificationServiceClient(
                        _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonSimpleNotificationServiceConfig(), AwsService.Sns));
                    await sdkClient.DeleteTopicAsync(TestTopicArn);
                });
            }

            await _aws.DisposeAsync();
        }
        GC.SuppressFinalize(this);
    }
}
