using Amazon.Runtime;
using InMemoryAws;
using InMemoryAws.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Goa.Clients.Testing;

/// <summary>
/// An in-process <see cref="InMemoryAwsCloud"/>. Requests are still built, signed and sent through each client's
/// HttpClient pipeline; only the handler at the bottom is InMemoryAws's, so nothing goes over the network.
/// </summary>
internal sealed class InMemoryAwsBackend : AwsTestBackend
{
    // With the secret for the access key the clients sign with, InMemoryAws checks the SigV4 signature of every
    // S3 request (the only service it authenticates), so the S3 tests prove Goa's signing as well.
    private readonly InMemoryAwsCloud _cloud = new()
    {
        CurrentRegion = DefaultRegion,
        SecretAccessKeys = new Dictionary<string, string> { [AccessKey] = SecretKey },
    };

    private readonly HttpClientFactory _sdkHttpClientFactory;

    public InMemoryAwsBackend()
    {
        _sdkHttpClientFactory = _cloud.CreateAwsSdkHttpClientFactory();
    }

    public override AwsTestBackendKind Kind => AwsTestBackendKind.InMemoryAws;

    public override string GetServiceUrl(AwsService service) =>
        AwsServiceEndpoints.GetServiceUrl(_cloud, ToServiceType(service)).AbsoluteUri;

    protected override void ConnectHttpClient(IServiceCollection services, string httpClientName, AwsService service)
    {
        var serviceType = ToServiceType(service);
        services.AddHttpClient(httpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new InMemoryAwsHttpMessageHandler(_cloud, serviceType));
    }

    protected override void ConfigureSdkTransport(ClientConfig config)
    {
        config.HttpClientFactory = _sdkHttpClientFactory;
        // A failure is the answer under test, not something to retry.
        config.MaxErrorRetry = 0;
    }

    public override ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static AwsServiceType ToServiceType(AwsService service) => service switch
    {
        AwsService.Sqs => AwsServiceType.Sqs,
        AwsService.Sns => AwsServiceType.Sns,
        AwsService.EventBridge => AwsServiceType.EventBridge,
        AwsService.S3 => AwsServiceType.S3,
        AwsService.DynamoDb => AwsServiceType.DynamoDb,
        _ => throw new NotSupportedException($"InMemoryAws doesn't emulate {service}."),
    };
}
