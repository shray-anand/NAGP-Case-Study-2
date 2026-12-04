namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>What <see cref="IChallengeRepository.DeleteAsync"/> found (research R2).</summary>
public enum ChallengeDeletion
{
    /// <summary>The challenge was deleted.</summary>
    Deleted,

    /// <summary>No challenge has that ID, or it was deleted meanwhile.</summary>
    NotFound,

    /// <summary>The enrollments' foreign key refused it: somebody joined meanwhile.</summary>
    HasParticipants,
}
