namespace TeamPulse.Tracking.Application.Entries.Models;

/// <summary>The outcome of a log request: the stored entry and whether this request created it (<c>201</c>).</summary>
/// <param name="Entry">The entry as stored.</param>
/// <param name="Created">True when this request created the entry; false for a change or a no-op (<c>200</c>).</param>
public sealed record LoggedEntry(ActivityEntryModel Entry, bool Created);
