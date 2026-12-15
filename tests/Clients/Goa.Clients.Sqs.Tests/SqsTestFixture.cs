using System.Collections.Concurrent;
using Amazon.SQS;
using Amazon.SQS.Model;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.Sqs.Tests;

/// <summary>
/// A real <see cref="ISqsClient"/> connected to the test backend <c>GOA_TEST_BACKEND</c> selects
/// (see <see cref="AwsTestBackend"/>).
/// </summary>
public class SqsTestFixture : IAsyncInitializer, IAsyncDisposable
{
    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;
    private AmazonSQSClient _sdkClient = null!;
    private readonly ConcurrentBag<string> _queueUrls = [];

    public ISqsClient SqsClient { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.Sqs);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSqs(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.Sqs);
            config.Region = _aws.Region;
        });
        _aws.ConnectGoaClient(services, nameof(SqsServiceClient), AwsService.Sqs);

        _serviceProvider = services.BuildServiceProvider();
        SqsClient = _serviceProvider.GetRequiredService<ISqsClient>();

        // The AWS SDK sets up the queues, so the tests check Goa against what the SDK creates.
        _sdkClient = new AmazonSQSClient(_aws.SdkCredentials, _aws.ConfigureSdk(new AmazonSQSConfig(), AwsService.Sqs));

        await CreateTestQueueAsync();
    }

    public async Task<string> CreateTestQueueAsync()
    {
        var response = await _sdkClient.CreateQueueAsync(new CreateQueueRequest
        {
            QueueName = $"sqs-test-queue-{Guid.NewGuid():N}"
        });

        _queueUrls.Add(response.QueueUrl);
        return response.QueueUrl;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var queueUrl in _queueUrls)
        {
            await AwsTestBackend.TryCleanUpAsync($"test queue {queueUrl}", () => _sdkClient.DeleteQueueAsync(queueUrl));
        }

        _sdkClient?.Dispose();
        _serviceProvider?.Dispose();
        if (_aws is not null)
            await _aws.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
