namespace TeamPulse.BuildingBlocks.Contracts;

/// <summary>
/// One page of a list (system design D17). Serialised as <c>items</c>, <c>page</c>,
/// <c>pageSize</c> and <c>total</c>. <paramref name="Page"/> starts at 1, and
/// <paramref name="Total"/> counts every matching item, not only this page's.
/// </summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
