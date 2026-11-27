using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.BuildingBlocks.Correlation;

/// <summary>
/// Copies the current correlation ID onto every outgoing HTTP call made through
/// <see cref="IHttpClientFactory"/> (research R5).
/// </summary>
public sealed class CorrelationHandler : DelegatingHandler
{
    #region Public methods

    /// <summary>Registers the handler on every client the factory creates.</summary>
    /// <param name="services">The service collection.</param>
    internal static void Register(IServiceCollection services)
    {
        services.AddTransient<CorrelationHandler>();
        services.AddHttpClient();
        services.ConfigureHttpClientDefaults(builder => builder.AddHttpMessageHandler<CorrelationHandler>());
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Adds the <c>X-Correlation-ID</c> header when a request is in progress and the caller hasn't
    /// set the header already, then sends the request.
    /// </summary>
    /// <param name="request">The outgoing request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The response of the inner handler.</returns>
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

    #endregion
}
