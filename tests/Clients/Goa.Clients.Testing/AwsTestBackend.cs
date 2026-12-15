using Amazon.Runtime;
using Goa.Clients.Core.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Goa.Clients.Testing;

/// <summary>
/// The AWS the integration tests run against. <see cref="StartAsync"/> starts the one the
/// <c>GOA_TEST_BACKEND</c> environment variable names (<c>inmemoryaws</c>, the default, or <c>floci</c>), so the
/// same tests run against either without changing a line.
/// </summary>
/// <remarks>
/// A fixture builds the real Goa client, points it here with <see cref="GetServiceUrl"/> and
/// <see cref="ConnectGoaClient"/>, and sets up its resources with an AWS SDK client configured by
/// <see cref="ConfigureSdk{TConfig}"/>, so the tests check Goa against what the AWS SDK does.
/// </remarks>
public abstract class AwsTestBackend : IAsyncDisposable
{
    /// <summary>The environment variable that picks the backend: <c>inmemoryaws</c> (default) or <c>floci</c>.</summary>
    public const string BackendVariable = "GOA_TEST_BACKEND";

    /// <summary>The access key every client signs with; both backends verify signatures made with it.</summary>
    public const string AccessKey = "test";

    /// <summary>The secret for <see cref="AccessKey"/>.</summary>
    public const string SecretKey = "test";

    /// <summary>The backend <see cref="BackendVariable"/> selects.</summary>
    public static AwsTestBackendKind Selected { get; } = Parse(Environment.GetEnvironmentVariable(BackendVariable));

    /// <summary>The region every client is configured for.</summary>
    public string Region => DefaultRegion;

    internal const string DefaultRegion = "us-east-1";

    /// <summary>Which backend this is.</summary>
    public abstract AwsTestBackendKind Kind { get; }

    /// <summary>Credentials for AWS SDK clients.</summary>
    public AWSCredentials SdkCredentials { get; } = new BasicAWSCredentials(AccessKey, SecretKey);

    /// <summary>
    /// Starts the selected backend. The services are those the caller will use; asking for one the selected
    /// backend can't serve (Lambda on InMemoryAws) throws, so a test that needs it should be skipped first with
    /// <see cref="Supports(AwsTestBackendKind, AwsService)"/>.
    /// </summary>
    public static Task<AwsTestBackend> StartAsync(params AwsService[] services) => StartAsync(Selected, services);

    /// <summary>Starts the given backend, whatever <see cref="BackendVariable"/> says.</summary>
    public static async Task<AwsTestBackend> StartAsync(AwsTestBackendKind kind, params AwsService[] services)
    {
        foreach (var service in services)
        {
            if (!Supports(kind, service))
            {
                throw new NotSupportedException(
                    $"{kind} doesn't emulate {service}; run these tests with {BackendVariable}=floci.");
            }
        }

        return kind switch
        {
            AwsTestBackendKind.InMemoryAws => new InMemoryAwsBackend(),
            AwsTestBackendKind.Floci => await FlociBackend.StartFlociAsync(services),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    /// <summary>Whether the backend can serve the service.</summary>
    public static bool Supports(AwsTestBackendKind kind, AwsService service) =>
        kind != AwsTestBackendKind.InMemoryAws || service != AwsService.Lambda;

    /// <summary>The service URL to give a Goa client's configuration.</summary>
    public abstract string GetServiceUrl(AwsService service);

    /// <summary>
    /// Connects the Goa client registered under <paramref name="httpClientName"/> (its service client's type name,
    /// such as <c>SqsServiceClient</c>) to this backend, and gives it the test credentials. Call it after the
    /// client's <c>Add...()</c>: the credential chain tries the most recently registered provider first, so the
    /// test credentials then win over the environment, config files and instance metadata (which would wait on
    /// IMDS).
    /// </summary>
    public void ConnectGoaClient(IServiceCollection services, string httpClientName, AwsService service)
    {
        ArgumentNullException.ThrowIfNull(services);
        ConnectHttpClient(services, httpClientName, service);
        services.AddStaticCredentials(AccessKey, SecretKey);
    }

    /// <summary>Points an AWS SDK client's configuration at this backend.</summary>
    public TConfig ConfigureSdk<TConfig>(TConfig config, AwsService service)
        where TConfig : ClientConfig
    {
        ArgumentNullException.ThrowIfNull(config);
        config.ServiceURL = GetServiceUrl(service);
        config.AuthenticationRegion = Region;
        // Neither AWS_ENDPOINT_URL nor a profile's endpoint_url may send a test's requests somewhere else.
        config.IgnoreConfiguredEndpointUrls = true;
        ConfigureSdkTransport(config);
        return config;
    }

    /// <summary>
    /// Deletes something a fixture created. A Floci that <c>GOA_TEST_FLOCI_ENDPOINT</c> names outlives the test run,
    /// so whatever a run leaves there piles up. A failure is written out rather than thrown, so it can't hide how the
    /// tests went.
    /// </summary>
    public static async Task TryCleanUpAsync(string description, Func<Task> cleanup)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        try
        {
            await cleanup();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: couldn't delete {description}: {ex.Message}");
        }
    }

    /// <summary>Routes the Goa client's named HttpClient to this backend, when it isn't reached over the network.</summary>
    protected abstract void ConnectHttpClient(IServiceCollection services, string httpClientName, AwsService service);

    /// <summary>Routes an AWS SDK client to this backend, when it isn't reached over the network.</summary>
    protected abstract void ConfigureSdkTransport(ClientConfig config);

    /// <inheritdoc />
    public abstract ValueTask DisposeAsync();

    private static AwsTestBackendKind Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "inmemoryaws" or "inmemory" => AwsTestBackendKind.InMemoryAws,
        "floci" => AwsTestBackendKind.Floci,
        _ => throw new InvalidOperationException(
            $"{BackendVariable}='{value}' isn't a test backend: use 'inmemoryaws' (the default) or 'floci'."),
    };
}
