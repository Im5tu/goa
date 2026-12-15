using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.Dynamo.Tests;

/// <summary>
/// A real <see cref="IDynamoClient"/> connected to the test backend <c>GOA_TEST_BACKEND</c> selects
/// (see <see cref="AwsTestBackend"/>).
/// </summary>
public class DynamoTestFixture : IAsyncInitializer, IAsyncDisposable
{
    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;

    public IDynamoClient DynamoClient { get; private set; } = null!;
    public string TestTableName { get; } = $"test-table-{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.DynamoDb);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDynamoDB(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.DynamoDb);
            config.Region = _aws.Region;
        });
        _aws.ConnectGoaClient(services, nameof(DynamoServiceClient), AwsService.DynamoDb);

        _serviceProvider = services.BuildServiceProvider();
        DynamoClient = _serviceProvider.GetRequiredService<IDynamoClient>();

        // The AWS SDK sets up the table, so the tests check Goa against what the SDK creates.
        using var sdkClient = new AmazonDynamoDBClient(
            _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonDynamoDBConfig(), AwsService.DynamoDb));
        await sdkClient.CreateTableAsync(new CreateTableRequest
        {
            TableName = TestTableName,
            KeySchema =
            [
                new KeySchemaElement("pk", KeyType.HASH),
                new KeySchemaElement("sk", KeyType.RANGE)
            ],
            AttributeDefinitions =
            [
                new AttributeDefinition("pk", ScalarAttributeType.S),
                new AttributeDefinition("sk", ScalarAttributeType.S)
            ],
            BillingMode = BillingMode.PAY_PER_REQUEST
        });
    }

    public async ValueTask DisposeAsync()
    {
        _serviceProvider?.Dispose();
        if (_aws is not null)
        {
            await AwsTestBackend.TryCleanUpAsync($"test table {TestTableName}", async () =>
            {
                using var sdkClient = new AmazonDynamoDBClient(
                    _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonDynamoDBConfig(), AwsService.DynamoDb));
                await sdkClient.DeleteTableAsync(TestTableName);
            });
            await _aws.DisposeAsync();
        }
        GC.SuppressFinalize(this);
    }
}
