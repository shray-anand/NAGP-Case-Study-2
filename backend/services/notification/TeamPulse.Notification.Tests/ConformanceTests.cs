using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Tests.Integration;

namespace TeamPulse.Notification.Tests;

/// <summary>
/// The shared platform behaviour and, for a public API, its contract (research R6), with the worker
/// hosted against its queues and store.
/// </summary>
public sealed class ConformanceTests(NotificationWorkerFactory factory)
    : WorkerConformanceTests<Program>(factory), IClassFixture<NotificationWorkerFactory>;
