using Goa.Clients.Testing;

namespace Goa.Clients.Lambda.Tests;

/// <summary>
/// Skips the tests when the selected test backend can't run Lambda functions (InMemoryAws doesn't emulate Lambda),
/// rather than failing them. Run them with <c>GOA_TEST_BACKEND=floci</c>, as CI does.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequiresLambdaAttribute()
    : SkipAttribute($"{AwsTestBackend.Selected} doesn't emulate Lambda; set {AwsTestBackend.BackendVariable}=floci to run these tests.")
{
    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
        Task.FromResult(!AwsTestBackend.Supports(AwsTestBackend.Selected, AwsService.Lambda));
}
