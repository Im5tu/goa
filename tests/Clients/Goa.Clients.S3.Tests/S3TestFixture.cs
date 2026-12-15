using System.Collections.Concurrent;
using Amazon.S3;
using Amazon.S3.Model;
using Goa.Clients.Testing;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace Goa.Clients.S3.Tests;

/// <summary>
/// A real <see cref="IS3Client"/> connected to the test backend <c>GOA_TEST_BACKEND</c> selects
/// (see <see cref="AwsTestBackend"/>). Both backends verify the SigV4 signature of every S3 request.
/// </summary>
public class S3TestFixture : IAsyncInitializer, IAsyncDisposable
{
    private AwsTestBackend _aws = null!;
    private ServiceProvider _serviceProvider = null!;
    private ServiceProvider _pathStyleServiceProvider = null!;
    private IS3Client _pathStyleClient = null!;
    private readonly ConcurrentBag<string> _bucketNames = [];

    public IS3Client S3Client { get; private set; } = null!;

    public string BucketName { get; } = $"s3-test-bucket-{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        _aws = await AwsTestBackend.StartAsync(AwsService.S3);

        _serviceProvider = BuildServiceProvider(forcePathStyle: false);
        S3Client = _serviceProvider.GetRequiredService<IS3Client>();

        // Eagerly build the path-style client during single-threaded initialization so
        // CreatePathStyleClient is safe to call from tests running in parallel under TUnit.
        _pathStyleServiceProvider = BuildServiceProvider(forcePathStyle: true);
        _pathStyleClient = _pathStyleServiceProvider.GetRequiredService<IS3Client>();

        await CreateTestBucketAsync(BucketName);
    }

    public IS3Client CreatePathStyleClient() => _pathStyleClient;

    public async Task CreateTestBucketAsync(string bucketName)
    {
        // The AWS SDK sets up the bucket, so the tests check Goa against what the SDK creates. Path-style, as an
        // emulator's endpoint has no per-bucket host names.
        using var sdkClient = CreateSdkClient();
        await sdkClient.PutBucketAsync(new PutBucketRequest { BucketName = bucketName });
        _bucketNames.Add(bucketName);
    }

    private AmazonS3Client CreateSdkClient() =>
        new(_aws.SdkCredentials, _aws.ConfigureSdk(new AmazonS3Config { ForcePathStyle = true }, AwsService.S3));

    private async Task DeleteBucketAsync(string bucketName)
    {
        using var sdkClient = CreateSdkClient();
        string? continuationToken = null;
        do
        {
            var objects = await sdkClient.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = bucketName,
                ContinuationToken = continuationToken
            });

            foreach (var s3Object in objects.S3Objects ?? [])
            {
                await sdkClient.DeleteObjectAsync(bucketName, s3Object.Key);
            }

            continuationToken = objects.IsTruncated == true ? objects.NextContinuationToken : null;
        }
        while (continuationToken is not null);

        await sdkClient.DeleteBucketAsync(bucketName);
    }

    private ServiceProvider BuildServiceProvider(bool forcePathStyle)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddS3(config =>
        {
            config.ServiceUrl = _aws.GetServiceUrl(AwsService.S3);
            config.Region = _aws.Region;
            config.ForcePathStyle = forcePathStyle;
        });
        _aws.ConnectGoaClient(services, nameof(S3ServiceClient), AwsService.S3);

        return services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        _serviceProvider?.Dispose();
        _pathStyleServiceProvider?.Dispose();
        if (_aws is not null)
        {
            foreach (var bucketName in _bucketNames)
            {
                await AwsTestBackend.TryCleanUpAsync($"test bucket {bucketName}", () => DeleteBucketAsync(bucketName));
            }

            await _aws.DisposeAsync();
        }
        GC.SuppressFinalize(this);
    }
}
