namespace TeamPulse.Challenges.Domain.Common;

/// <summary>
/// Something that happened to an aggregate. The unit of work drains these before saving and maps each
/// one to an integration event in the outbox (research R3). Only joining raises one (FR-006).
/// </summary>
public interface IDomainEvent;
