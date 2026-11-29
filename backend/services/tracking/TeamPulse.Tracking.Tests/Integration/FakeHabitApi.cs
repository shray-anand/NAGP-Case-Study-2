using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// The primary handler behind Tracking's <c>HabitClient</c> in tests (research R15): it answers each
/// habit ID with a scripted <c>Habit</c> body, a status code, a delay past the timeout or a refused
/// connection, and records every request's <c>Authorization</c> and <c>X-Correlation-ID</c> headers.
/// An unknown habit answers <c>404</c>, like Habit does.
/// </summary>
public sealed class FakeHabitApi : HttpMessageHandler
{
    #region Constants and fields

    /// <summary>The scripted answer per habit ID.</summary>
    private readonly ConcurrentDictionary<Guid, Func<CancellationToken, Task<HttpResponseMessage>>> _answers = new();

    /// <summary>Every request received, in order.</summary>
    private readonly ConcurrentQueue<FakeHabitRequest> _requests = new();

    #endregion

    #region Properties

    /// <summary>A snapshot of every request received.</summary>
    public IReadOnlyList<FakeHabitRequest> Requests => _requests.ToArray();

    #endregion

    #region Public methods

    /// <summary>Answers <paramref name="habitId"/> with a <c>200</c> <c>Habit</c> body.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="createdAt">When the habit was created.</param>
    /// <param name="ownedByCaller">Whether the caller owns it.</param>
    /// <param name="status">The habit's status.</param>
    /// <param name="activityType">The habit's activity type.</param>
    /// <param name="name">A name to include in the body, which Tracking must never store or log.</param>
    public void Habit(Guid habitId, DateTimeOffset createdAt, bool ownedByCaller = true, string status = "active", string activityType = "hydration", string name = "Drink water")
    {
        _answers[habitId] = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                id = habitId,
                name,
                description = (string?)null,
                activityType,
                visibility = ownedByCaller ? "private" : "team-shared",
                status,
                createdAt,
                completedOn = (string?)null,
                archivedAt = (string?)null,
                ownedByCaller,
            }),
        });
    }

    /// <summary>Answers <paramref name="habitId"/> with <paramref name="status"/> and a problem body.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="status">The status code.</param>
    public void Respond(Guid habitId, HttpStatusCode status) =>
        _answers[habitId] = _ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = JsonContent.Create(new { type = "about:blank", title = "Problem", status = (int)status }),
        });

    /// <summary>Waits <paramref name="delay"/> (or until cancelled) before answering, to exceed the timeout.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="delay">How long to wait.</param>
    public void Delay(Guid habitId, TimeSpan delay) =>
        _answers[habitId] = async cancellationToken =>
        {
            await Task.Delay(delay, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

    /// <summary>Refuses the connection for <paramref name="habitId"/>.</summary>
    /// <param name="habitId">The habit.</param>
    public void Refuse(Guid habitId) =>
        _answers[habitId] = _ => throw new HttpRequestException("Connection refused (fake).");

    #endregion

    #region Protected methods

    /// <summary>Records the request and plays the scripted answer for the habit in its path.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The scripted response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = request.RequestUri!.AbsolutePath;
        _requests.Enqueue(new FakeHabitRequest(
            path,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("X-Correlation-ID", out var ids) ? ids.Single() : null));

        var segment = path[(path.LastIndexOf('/') + 1)..];
        if (Guid.TryParse(segment, out var habitId) && _answers.TryGetValue(habitId, out var answer))
        {
            return await answer(cancellationToken);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    #endregion
}
