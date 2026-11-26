using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.BuildingBlocks.Correlation;

/// <summary>
/// Copies the current correlation ID onto every outgoing HTTP call made through
/// <see cref="IHttpClientFactory"/> (research R5).
/// </summary>
public sealed class CorrelationHandler : DelegatingHandler
{
    internal static void Register(IServiceCollection services)
    {
        services.AddTransient<CorrelationHandler>();
        services.AddHttpClient();
        services.ConfigureHttpClientDefaults(builder => builder.AddHttpMessageHandler<CorrelationHandler>());
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = CorrelationId.Current;
        if (id is not null && !request.Headers.Contains(CorrelationId.HeaderName))
        {
            request.Headers.TryAddWithoutValidation(CorrelationId.HeaderName, id);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
