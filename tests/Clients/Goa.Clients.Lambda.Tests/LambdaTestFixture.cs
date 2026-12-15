using System.IO.Compression;
using System.Text;
using Amazon.Lambda;
using Amazon.Lambda.Model;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TUnit.Core.Interfaces;

namespace Goa.Clients.Lambda.Tests;

/// <summary>
/// A real <see cref="ILambdaClient"/> and a deployed test function, on the test backend <c>GOA_TEST_BACKEND</c>
/// selects (see <see cref="AwsTestBackend"/>). InMemoryAws doesn't emulate Lambda, so the tests that use this
/// are marked <see cref="RequiresLambdaAttribute"/> and skipped there.
/// </summary>
public class LambdaTestFixture : IAsyncInitializer, IAsyncDisposable
{
    // The name AddLambda registers the client's HttpClient under (LambdaServiceClient is internal).
    private const string HttpClientName = "LambdaServiceClient";

    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;

    public ILambdaClient LambdaClient { get; private set; } = null!;
    public string TestFunctionName { get; } = $"test-function-{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.Lambda);

        var services = new ServiceCollection();

        services.AddLogging(b => b.AddConsole());
        services.AddLambda(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.Lambda);
            config.Region = _aws.Region;
        });
        _aws.ConnectGoaClient(services, HttpClientName, AwsService.Lambda);

        _serviceProvider = services.BuildServiceProvider();
        LambdaClient = _serviceProvider.GetRequiredService<ILambdaClient>();

        await CreateTestFunctionAsync();
    }

    private async Task CreateTestFunctionAsync()
    {
        // Floci starts a function's container on its first invocation, pulling the runtime image first if it isn't
        // there yet: longer than the Goa client's 10 second timeout allows. The warm-up below makes that invocation,
        // so this client waits as long as Floci may take to pull (5 minutes).
        var tempClient = new AmazonLambdaClient(
            _aws.SdkCredentials,
            _aws.ConfigureSdk(new AmazonLambdaConfig { Timeout = TimeSpan.FromMinutes(6) }, AwsService.Lambda));

        // Create a simple Python function that echoes the input
        var functionCode = @"
def lambda_handler(event, context):
    return {
        'statusCode': 200,
        'body': event
    }
";

        var zipBytes = CreateZipFromString("lambda_function.py", functionCode);

        var createFunctionRequest = new CreateFunctionRequest
        {
            FunctionName = TestFunctionName,
            Runtime = Runtime.Python312,
            Role = "arn:aws:iam::123456789012:role/lambda-role",
            Handler = "lambda_function.lambda_handler",
            Code = new FunctionCode
            {
                ZipFile = new MemoryStream(zipBytes)
            },
            Description = "Test function for Goa Lambda client",
            Timeout = 30,
            Publish = true
        };

        try
        {
            await tempClient.CreateFunctionAsync(createFunctionRequest);
            var status = State.Pending;
            var counter = 10;
            do
            {
                status = (await tempClient.GetFunctionConfigurationAsync(new GetFunctionConfigurationRequest
                {
                    FunctionName = TestFunctionName,
                })).State;
                await Task.Delay(TimeSpan.FromSeconds(2));
            } while (status != State.Active && counter-- > 0);

            await tempClient.InvokeAsync(new InvokeRequest { FunctionName = TestFunctionName, Payload = "{}" });
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to create test Lambda function: {ex.Message}", ex);
        }
        finally
        {
            tempClient.Dispose();
        }
    }

    private static byte[] CreateZipFromString(string fileName, string content)
    {
        using var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            var entry = archive.CreateEntry(fileName);
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream, Encoding.UTF8);
            writer.Write(content);
        }
        return memoryStream.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            var tempClient = new AmazonLambdaClient(_aws.SdkCredentials, _aws.ConfigureSdk(new AmazonLambdaConfig(), AwsService.Lambda));

            try
            {
                await tempClient.DeleteFunctionAsync(new DeleteFunctionRequest { FunctionName = TestFunctionName });
            }
            finally
            {
                tempClient.Dispose();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: Failed to delete test Lambda function: {ex.Message}");
        }

        _serviceProvider?.Dispose();
        if (_aws is not null)
            await _aws.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
