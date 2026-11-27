using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Users;

/// <summary>The validated filters of the administrator's user list. A null filter matches everything.</summary>
/// <param name="TeamId">Only members of this home team.</param>
/// <param name="Role">Only this role.</param>
/// <param name="Status">Only this status.</param>
public sealed record UserFilter(Guid? TeamId, UserRole? Role, AccountStatus? Status);
