using ErrorOr;
using Goa.Clients.Core;
using Goa.Clients.Core.Http;
using Goa.Clients.EventBridge.Operations.PutEvents;
using Goa.Clients.EventBridge.Serialization;
using Microsoft.Extensions.Logging;

namespace Goa.Clients.EventBridge;

internal sealed class EventBridgeServiceClient : JsonAwsServiceClient<EventBridgeServiceClientConfiguration>, IEventBridgeClient
{
    public EventBridgeServiceClient(
        IHttpClientFactory httpClientFactory,
        EventBridgeServiceClientConfiguration configuration,
        ILogger<EventBridgeServiceClient> logger)
        : base(httpClientFactory, logger, configuration)
    {
    }

    // EventBridge is an AWS JSON 1.1 service: it doesn't recognise AWSEvents.* operations sent as 1.0.
    protected override System.Net.Http.Headers.MediaTypeHeaderValue ContentType => Json11ContentType;

    protected override System.Text.Json.Serialization.Metadata.JsonTypeInfo<TValue> ResolveJsonTypeInfo<TValue>()
    {
        return EventBridgeJsonContext.Default.GetTypeInfo(typeof(TValue))
            as System.Text.Json.Serialization.Metadata.JsonTypeInfo<TValue>
            ?? throw new InvalidOperationException($"Cannot find type {typeof(TValue).Name} in serialization context");
    }

    public async Task<ErrorOr<PutEventsResponse>> PutEventsAsync(PutEventsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Entries.Count == 0)
            return Error.Validation("PutEventsRequest.Entries", "At least one event entry is required.");

        if (request.Entries.Count > 10)
            return Error.Validation("PutEventsRequest.Entries", "Maximum of 10 entries allowed per request.");

        try
        {
            var response = await SendAsync<PutEventsRequest, PutEventsResponse>(
                HttpMethod.Post,
            "/",
                request,
                "AWSEvents.PutEvents",
                cancellationToken);

            return ConvertApiResponse(response);
        }
        catch (Exception ex)
        {
            Logger.PutEventsFailed(ex);
            return Error.Failure("EventBridge.PutEvents.Failed", "Failed to put events to EventBridge");
        }
    }

    private static ErrorOr<T> ConvertApiResponse<T>(ApiResponse<T> response)
    {
        if (response.IsSuccess)
        {
            return response.Value!;
        }

        var error = response.Error!;
        var dynamoError = Error.Failure(
            code: $"Goa.EventBridge.{error.Type ?? error.Code ?? "Unknown"}",
            description: error.Message ?? "An error occurred while processing the request.");

        return dynamoError;
    }
}
