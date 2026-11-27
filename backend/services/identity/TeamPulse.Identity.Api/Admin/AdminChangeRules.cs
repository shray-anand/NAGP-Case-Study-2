using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Admin;

/// <summary>The parts of an account that role and status changes look at.</summary>
public readonly record struct AccountState(string Role, Guid? ManagedTeamId, string Status);

public enum ChangeOutcome
{
    Changed,

    /// <summary>The account already has this role, managed team or status: nothing to write.</summary>
    NoChange,

    /// <summary><c>manager</c> without a managed team (400, field <c>managedTeamId</c>).</summary>
    ManagedTeamRequired,

    /// <summary>The change would leave no active administrator (409, FR-023).</summary>
    LastAdministrator,
}

/// <summary>The decision and, when something changes, the account's state afterwards.</summary>
public readonly record struct ChangeDecision(ChangeOutcome Outcome, AccountState After);

/// <summary>
/// The rules for role and status changes (research R8, data-model.md section 2 state transitions).
/// Pure functions: the endpoint runs them inside a transaction that holds an advisory lock, so two
/// concurrent changes can't both see "another administrator remains".
/// </summary>
public static class AdminChangeRules
{
    public const string LastAdministratorDetail = "The platform must keep at least one active administrator.";

    public static bool IsActiveAdministrator(AccountState account) =>
        account.Role == Roles.Admin && account.Status == FieldRules.Active;

    /// <summary>
    /// A role change. <c>manager</c> needs a managed team (FR-020); any other role clears it.
    /// Manager to manager with another team changes only the team (FR-021).
    /// </summary>
    /// <param name="otherActiveAdmins">Active administrators other than the target.</param>
    public static ChangeDecision DecideRole(AccountState target, string role, Guid? managedTeamId, int otherActiveAdmins)
    {
        if (role == Roles.Manager && managedTeamId is null)
        {
            return new(ChangeOutcome.ManagedTeamRequired, target);
        }

        var after = target with { Role = role, ManagedTeamId = role == Roles.Manager ? managedTeamId : null };
        return Decide(target, after, otherActiveAdmins);
    }

    /// <summary>Deactivation or reactivation (FR-022).</summary>
    /// <param name="otherActiveAdmins">Active administrators other than the target.</param>
    public static ChangeDecision DecideStatus(AccountState target, string status, int otherActiveAdmins) =>
        Decide(target, target with { Status = status }, otherActiveAdmins);

    private static ChangeDecision Decide(AccountState before, AccountState after, int otherActiveAdmins)
    {
        if (before == after)
        {
            return new(ChangeOutcome.NoChange, before);
        }

        // Removing an active administrator, by demotion or deactivation, needs another one to remain.
        if (IsActiveAdministrator(before) && !IsActiveAdministrator(after) && otherActiveAdmins < 1)
        {
            return new(ChangeOutcome.LastAdministrator, before);
        }

        return new(ChangeOutcome.Changed, after);
    }
}
