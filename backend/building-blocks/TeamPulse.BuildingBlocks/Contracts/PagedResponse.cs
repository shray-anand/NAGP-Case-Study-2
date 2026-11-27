namespace TeamPulse.BuildingBlocks.Contracts;

/// <summary>
/// One page of a list (system design D17). Serialised as <c>items</c>, <c>page</c>,
/// <c>pageSize</c> and <c>total</c>. <paramref name="Page"/> starts at 1, and
/// <paramref name="Total"/> counts every matching item, not only this page's.
/// </summary>
/// <typeparam name="T">The type of the listed items.</typeparam>
/// <param name="Items">The items on this page.</param>
/// <param name="Page">The page number, starting at 1.</param>
/// <param name="PageSize">The largest number of items a page holds.</param>
/// <param name="Total">The number of matching items across all pages.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
