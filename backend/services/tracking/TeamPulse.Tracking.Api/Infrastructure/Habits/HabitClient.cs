using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Infrastructure.Habits;

/// <summary>
/// The <see cref="IHabitLookup"/> over the Habit API (research R10): <c>GET /api/habits/{id}</c> with
/// the caller's own <c>Authorization</c> header, so Habit decides who may see the habit (FR-035). It
/// reads only <c>ownedByCaller</c>, <c>status</c>, <c>activityType</c> and <c>createdAt</c>, applies
/// <c>HabitApi__TimeoutMs</c> and never retries: the member's own retry is the retry. The platform's
/// handler adds the request's <c>X-Correlation-ID</c>.
/// </summary>
public sealed class HabitClient : IHabitLookup
{
    #region Constants and fields

    /// <summary>Habit's status of a habit that accepts entries (contracts/openapi/habit.yaml <c>HabitStatus</c>).</summary>
    private const string ActiveStatus = "active";

    /// <summary>The web defaults, for reading Habit's answer.</summary>
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The typed client, with its base address set to <c>HabitApi__BaseUrl</c>.</summary>
    private readonly HttpClient _client;

    /// <summary>The current request, whose <c>Authorization</c> header is forwarded.</summary>
    private readonly IHttpContextAccessor _context;

    /// <summary>The timeout.</summary>
    private readonly IOptions<HabitApiOptions> _options;

    #endregion

    #region Constructors

    /// <summary>Creates the client.</summary>
    /// <param name="client">The typed client, with its base address set to <c>HabitApi__BaseUrl</c>.</param>
    /// <param name="context">The current request, whose <c>Authorization</c> header is forwarded.</param>
    /// <param name="options">The timeout.</param>
    public HabitClient(HttpClient client, IHttpContextAccessor context, IOptions<HabitApiOptions> options)
    {
        _client = client;
        _context = context;
        _options = options;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<HabitLookupResult> FindAsync(Guid habitId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"api/habits/{habitId:D}", UriKind.Relative));
        var authorization = _context.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(authorization))
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Value.Timeout);
        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => await ReadAsync(habitId, response, timeout.Token),
                HttpStatusCode.NotFound => HabitLookupResult.NotFound,
                HttpStatusCode.Unauthorized => HabitLookupResult.Unauthorized,
                _ => HabitLookupResult.Unavailable(HabitLookupResult.ServerError),
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HabitLookupResult.Unavailable(HabitLookupResult.Timeout);
        }
        catch (HttpRequestException)
        {
            return HabitLookupResult.Unavailable(HabitLookupResult.Unreachable);
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Reads the four fields Tracking needs into the domain's <see cref="TrackedHabit"/>. An unusable
    /// body, or an activity type this service doesn't know, counts as a server error.
    /// </summary>
    private static async Task<HabitLookupResult> ReadAsync(Guid habitId, HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var habit = await response.Content.ReadFromJsonAsync<HabitAnswer>(Web, cancellationToken);
            return habit is { Status: { } status, CreatedAt: { } createdAt, OwnedByCaller: { } owned }
                && ActivityType.TryParse(habit.ActivityType, out var type)
                ? HabitLookupResult.Found(new TrackedHabit(habitId, type, status == ActiveStatus, owned, createdAt))
                : HabitLookupResult.Unavailable(HabitLookupResult.ServerError);
        }
        catch (JsonException)
        {
            return HabitLookupResult.Unavailable(HabitLookupResult.ServerError);
        }
    }

    #endregion

    #region Nested types

    /// <summary>The part of Habit's <c>Habit</c> response Tracking declares (D17); everything else is ignored.</summary>
    /// <param name="OwnedByCaller">Whether the caller owns the habit.</param>
    /// <param name="Status">The habit's status.</param>
    /// <param name="ActivityType">The habit's activity type.</param>
    /// <param name="CreatedAt">When the habit was created.</param>
    private sealed record HabitAnswer(bool? OwnedByCaller, string? Status, string? ActivityType, DateTimeOffset? CreatedAt);

    #endregion
}
