using Amazon.Runtime;
using Floci.Testcontainers.Aws;
using Microsoft.Extensions.DependencyInjection;

namespace Goa.Clients.Testing;

/// <summary>
/// <see href="https://github.com/floci-io/floci">Floci</see>, reached over HTTP. By default each test assembly
/// starts its own container (it boots in well under a second); set <c>GOA_TEST_FLOCI_ENDPOINT</c> to use one
/// that is already running instead, such as one from <c>docker run -p 4566:4566 floci/floci</c>.
/// </summary>
public sealed class FlociBackend : AwsTestBackend
{
    /// <summary>The image started when <see cref="EndpointVariable"/> isn't set.</summary>
    public const string DefaultImage = "floci/floci:2.7.0";

    /// <summary>Overrides <see cref="DefaultImage"/>, e.g. <c>floci/floci:nightly</c>.</summary>
    public const string ImageVariable = "GOA_TEST_FLOCI_IMAGE";

    /// <summary>The URL of a Floci that is already running, to use instead of starting a container.</summary>
    public const string EndpointVariable = "GOA_TEST_FLOCI_ENDPOINT";

    private readonly FlociContainer? _container;
    private readonly string _endpoint;

    private FlociBackend(FlociContainer? container, string endpoint)
    {
        _container = container;
        _endpoint = endpoint;
    }

    public override AwsTestBackendKind Kind => AwsTestBackendKind.Floci;

    /// <summary>
    /// Connects to the Floci <see cref="EndpointVariable"/> names, or starts one as
    /// <see cref="StartFlociContainerAsync"/> does. A Floci that is already running is shared: a fixture deletes what
    /// it creates there (see <see cref="AwsTestBackend.TryCleanUpAsync"/>).
    /// </summary>
    public static Task<FlociBackend> StartFlociAsync(params AwsService[] services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var endpoint = Environment.GetEnvironmentVariable(EndpointVariable);
        return string.IsNullOrWhiteSpace(endpoint)
            ? StartFlociContainerAsync(services)
            : Task.FromResult(new FlociBackend(null, endpoint.TrimEnd('/') + "/"));
    }

    /// <summary>
    /// Starts a Floci of its own, whatever <see cref="EndpointVariable"/> says: for the benchmarks, which need a clean
    /// Floci with nothing else running against it. A Lambda function runs in a container of its own, so asking for
    /// <see cref="AwsService.Lambda"/> gives Floci the Docker socket.
    /// </summary>
    /// <remarks>
    /// The module gives each container a resource namespace of its own (without one, Floci would remove other Floci
    /// instances' Lambda containers on startup), and removes the containers it started when disposed.
    /// </remarks>
    public static async Task<FlociBackend> StartFlociContainerAsync(params AwsService[] services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = new FlociBuilder(Environment.GetEnvironmentVariable(ImageVariable) is { Length: > 0 } image ? image : DefaultImage)
            // Verify the SigV4 signature of every request, for every service, as AWS does: the tests then prove
            // Goa's signing, not only its serialization. test/test is a key pair Floci knows.
            .WithEnvironment("FLOCI_AUTH_VALIDATE_SIGNATURES", "true")
            // The web console starts a sidecar container on first use; the tests never need it.
            .WithEnvironment("FLOCI_SERVICES_UI_ENABLED", "false");

        // Floci enables every service, so the module would otherwise always mount the socket.
        builder = services.Contains(AwsService.Lambda) ? builder.WithDockerSocket() : builder.WithoutDockerSocket();

        var container = builder.Build();
        await container.StartAsync();

        return new FlociBackend(container, container.GetEndpoint());
    }

    public override string GetServiceUrl(AwsService service) => _endpoint;

    // Over the network: the clients' own transports are what's under test.
    protected override void ConnectHttpClient(IServiceCollection services, string httpClientName, AwsService service)
    {
    }

    protected override void ConfigureSdkTransport(ClientConfig config)
    {
    }

    public override async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
