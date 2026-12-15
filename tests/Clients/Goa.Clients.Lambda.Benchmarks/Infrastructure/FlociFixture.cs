using Amazon.Lambda;
using Amazon.Lambda.Model;
using Amazon.Runtime;
using Goa.Clients.Core.Configuration;
using Goa.Clients.Testing;
using Goa.Clients.Lambda;
using System.IO.Compression;

namespace Goa.Clients.Lambda.Benchmarks.Infrastructure;

/// <summary>
/// The Goa client and the AWS SDK client under benchmark, both talking to Floci over HTTP.
/// </summary>
public class FlociFixture : IAsyncDisposable
{
    private FlociBackend? _floci;
    private ServiceProvider? _serviceProvider;

    public ILambdaClient GoaClient { get; private set; } = null!;
    public AmazonLambdaClient AwsSdkClient { get; private set; } = null!;
    public string FunctionName { get; } = "benchmark-echo";
    public string ServiceUrl { get; private set; } = string.Empty;

    public async Task StartAsync()
    {
        _floci = await FlociBackend.StartFlociContainerAsync(AwsService.Lambda);
        ServiceUrl = _floci.GetServiceUrl(AwsService.Lambda).TrimEnd('/');

        AwsSdkClient = new AmazonLambdaClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonLambdaConfig
            {
                ServiceURL = ServiceUrl,
                AuthenticationRegion = "us-east-1"
            });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpClient();
        services.AddLambda(config =>
        {
            config.ServiceUrl = ServiceUrl;
            config.Region = "us-east-1";
        });
        // After the service: the credential chain tries the most recently registered provider first.
        services.AddStaticCredentials(AwsTestBackend.AccessKey, AwsTestBackend.SecretKey);

        _serviceProvider = services.BuildServiceProvider();
        GoaClient = _serviceProvider.GetRequiredService<ILambdaClient>();

        await DeployEchoFunctionAsync();
    }

    private async Task DeployEchoFunctionAsync()
    {
        var pythonCode = "def handler(event, context):\n    return event";

        using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("lambda_function.py");
            using var entryStream = entry.Open();
            using var writer = new StreamWriter(entryStream);
            await writer.WriteAsync(pythonCode);
        }

        zipStream.Position = 0;

        await AwsSdkClient.CreateFunctionAsync(new CreateFunctionRequest
        {
            FunctionName = FunctionName,
            Runtime = Runtime.Python312,
            Role = "arn:aws:iam::000000000000:role/lambda-role",
            Handler = "lambda_function.handler",
            Code = new FunctionCode { ZipFile = zipStream }
        });

        // Wait for function to be active
        for (var i = 0; i < 10; i++)
        {
            var config = await AwsSdkClient.GetFunctionConfigurationAsync(new GetFunctionConfigurationRequest
            {
                FunctionName = FunctionName
            });

            if (config.State == State.Active)
            {
                await WarmUpAsync();
                return;
            }

            await Task.Delay(2000);
        }

        throw new TimeoutException($"Lambda function '{FunctionName}' did not reach Active state within 20 seconds.");
    }

    /// <summary>
    /// Invokes the function once. Floci starts a function's container on its first invocation, pulling the runtime
    /// image first if it isn't there yet, which takes longer than the Goa client's 10 second timeout allows. This
    /// client waits as long as Floci may take to pull (5 minutes), and no measured call pays for the cold start.
    /// </summary>
    private async Task WarmUpAsync()
    {
        using var client = new AmazonLambdaClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonLambdaConfig
            {
                ServiceURL = ServiceUrl,
                AuthenticationRegion = "us-east-1",
                Timeout = TimeSpan.FromMinutes(6)
            });
        await client.InvokeAsync(new InvokeRequest { FunctionName = FunctionName, Payload = "{}" });
    }

    public async ValueTask DisposeAsync()
    {
        AwsSdkClient?.Dispose();
        _serviceProvider?.Dispose();

        if (_floci != null)
            await _floci.DisposeAsync();
    }
}
