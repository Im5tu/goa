namespace Goa.Clients.Testing;

/// <summary>The AWS services the Goa client tests talk to.</summary>
public enum AwsService
{
    Sqs,
    Sns,
    EventBridge,
    S3,
    DynamoDb,
    Lambda,
}

/// <summary>Where the integration tests send their AWS requests.</summary>
public enum AwsTestBackendKind
{
    /// <summary>
    /// <see href="https://github.com/justeattakeaway/InMemoryAws">InMemoryAws</see>, in process: no Docker and no
    /// network, so the default for running the tests locally.
    /// </summary>
    InMemoryAws,

    /// <summary>
    /// <see href="https://github.com/floci-io/floci">Floci</see>, an AWS emulator in a container, reached over HTTP
    /// like the real thing. Needs Docker.
    /// </summary>
    Floci,
}
