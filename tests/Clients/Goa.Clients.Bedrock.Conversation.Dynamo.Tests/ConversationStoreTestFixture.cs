using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Goa.Clients.Dynamo;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.Bedrock.Conversation.Dynamo.Tests;

/// <summary>
/// A real <see cref="IConversationStore"/> over a real <see cref="IDynamoClient"/>, connected to the test backend
/// <c>GOA_TEST_BACKEND</c> selects (see <see cref="AwsTestBackend"/>).
/// </summary>
public class ConversationStoreTestFixture : IAsyncInitializer, IAsyncDisposable
{
    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;

    public IConversationStore ConversationStore { get; private set; } = null!;
    public string TestTableName { get; } = $"conversations-{Guid.NewGuid():N}";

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
        services.AddBedrockDynamoConversationStore(config =>
        {
            config.TableName = TestTableName;
        });

        _serviceProvider = services.BuildServiceProvider();
        ConversationStore = _serviceProvider.GetRequiredService<IConversationStore>();

        // The AWS SDK sets up the table, so the tests check Goa against what the SDK creates.
        using var sdkClient = new AmazonDynamoDBClient(
            _aws.SdkCredentials, _aws.ConfigureSdk(new AmazonDynamoDBConfig(), AwsService.DynamoDb));
        await sdkClient.CreateTableAsync(new CreateTableRequest
        {
            TableName = TestTableName,
            KeySchema =
            [
                new KeySchemaElement("PK", KeyType.HASH),
                new KeySchemaElement("SK", KeyType.RANGE)
            ],
            AttributeDefinitions =
            [
                new AttributeDefinition("PK", ScalarAttributeType.S),
                new AttributeDefinition("SK", ScalarAttributeType.S)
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
