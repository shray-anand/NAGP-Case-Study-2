using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Domain.Common;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Unit.Domain;

/// <summary>The value objects and the <see cref="Team"/> aggregate (data-model.md sections 1, 2 and 5).</summary>
public sealed class ValueObjectTests
{
    #region Tests

    /// <summary>The domain's roles are exactly the token's role claim values.</summary>
    [Fact]
    public void The_roles_match_the_token_role_values()
    {
        Assert.Equal(Roles.All.Order(StringComparer.Ordinal), UserRole.All.Select(r => r.Value).Order(StringComparer.Ordinal));
    }

    /// <summary>Parsing returns the shared instance, so equality and identity agree.</summary>
    [Fact]
    public void Parsed_roles_and_statuses_are_the_shared_instances()
    {
        Assert.Same(UserRole.Manager, UserRole.Parse("manager"));
        Assert.Same(AccountStatus.Deactivated, AccountStatus.Parse("deactivated"));
    }

    /// <summary>Unknown values are refused, compared case-sensitively.</summary>
    [Theory]
    [InlineData("Admin")]
    [InlineData("boss")]
    public void An_unknown_role_is_refused(string value)
    {
        Assert.False(UserRole.TryParse(value, out _));
        Assert.Equal(DomainRule.InvalidValue, Assert.Throws<DomainException>(() => UserRole.Parse(value)).Rule);
    }

    /// <summary>Unknown statuses are refused.</summary>
    [Fact]
    public void An_unknown_status_is_refused()
    {
        Assert.False(AccountStatus.TryParse("disabled", out _));
        Assert.Throws<DomainException>(() => AccountStatus.Parse("disabled"));
    }

    /// <summary>Two spellings of one address are the same value.</summary>
    [Fact]
    public void An_email_address_is_normalised_and_compared_by_value()
    {
        var a = EmailAddress.Create("  Ana@Corp.COM ");
        var b = EmailAddress.Create("ana@corp.com");

        Assert.Equal("ana@corp.com", a.Value);
        Assert.Equal(a, b);
        Assert.Equal("ana@corp.com", a.ToString());
    }

    /// <summary>An invalid address can't be created.</summary>
    [Fact]
    public void An_invalid_email_address_is_refused()
    {
        Assert.False(EmailAddress.TryCreate("ana@corp", out _));
        Assert.Throws<DomainException>(() => EmailAddress.Create("ana@corp"));
    }

    /// <summary>FR-016: a team name is trimmed, and its normalised form ignores case.</summary>
    [Fact]
    public void A_team_name_is_trimmed_and_normalised()
    {
        var team = Team.Create("  Platform Engineering ", DateTimeOffset.UnixEpoch);

        Assert.Equal("Platform Engineering", team.Name);
        Assert.Equal("platform engineering", team.NormalizedName);
        Assert.Equal(7, team.Id.Version);
    }

    /// <summary>FR-016: an empty or over-long team name is refused.</summary>
    [Theory]
    [InlineData("   ")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890")]
    public void An_invalid_team_name_is_refused(string name)
    {
        Assert.Throws<DomainException>(() => Team.Create(name, DateTimeOffset.UnixEpoch));
    }

    #endregion
}
