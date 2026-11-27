using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>Every field rule in data-model.md section 5, with its message.</summary>
public sealed class FieldValidationTests
{
    [Theory]
    [InlineData("ana@corp.com", "ana@corp.com")]
    [InlineData("  Ana@Corp.COM ", "ana@corp.com")]
    [InlineData("a@b.c", "a@b.c")]
    public void A_valid_email_is_trimmed_and_lower_cased(string input, string expected)
    {
        var errors = new FieldErrors();

        Assert.Equal(expected, FieldRules.Email(input, errors));
        Assert.False(errors.HasErrors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ana")]
    [InlineData("ana@corp")]
    [InlineData("ana@@corp.com")]
    [InlineData("ana smith@corp.com")]
    [InlineData("@corp.com")]
    public void An_invalid_email_fails_with_the_email_message(string? input)
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.Email(input, errors));
        AssertSingleError(errors, "email", FieldRules.EmailMessage);
    }

    [Fact]
    public void An_email_of_254_characters_passes_and_255_fails()
    {
        var at254 = new string('a', 254 - "@corp.com".Length) + "@corp.com";
        var at255 = "a" + at254;

        Assert.NotNull(FieldRules.Email(at254, new FieldErrors()));
        var errors = new FieldErrors();
        Assert.Null(FieldRules.Email(at255, errors));
        AssertSingleError(errors, "email", FieldRules.EmailMessage);
    }

    [Fact]
    public void Surrounding_spaces_do_not_count_towards_the_email_length()
    {
        var at254 = new string('a', 254 - "@corp.com".Length) + "@corp.com";

        Assert.Equal(at254, FieldRules.Email($"  {at254}  ", new FieldErrors()));
    }

    [Theory]
    [InlineData(12)]
    [InlineData(128)]
    public void A_registration_password_of_12_to_128_characters_passes(int length)
    {
        var errors = new FieldErrors();
        var password = new string('p', length);

        Assert.Equal(password, FieldRules.RegistrationPassword(password, errors));
        Assert.False(errors.HasErrors);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(129)]
    [InlineData(0)]
    public void A_registration_password_outside_12_to_128_characters_fails(int length)
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.RegistrationPassword(new string('p', length), errors));
        AssertSingleError(errors, "password", FieldRules.RegistrationPasswordMessage);
    }

    [Fact]
    public void Password_length_counts_unicode_scalar_values_not_utf16_units()
    {
        // 12 emoji are 24 UTF-16 units but 12 scalar values: valid.
        var twelveEmoji = string.Concat(Enumerable.Repeat("\U0001F600", 12));
        Assert.NotNull(FieldRules.RegistrationPassword(twelveEmoji, new FieldErrors()));

        // 65 emoji are 130 UTF-16 units but 65 scalar values: also valid.
        var sixtyFiveEmoji = string.Concat(Enumerable.Repeat("\U0001F600", 65));
        Assert.NotNull(FieldRules.RegistrationPassword(sixtyFiveEmoji, new FieldErrors()));

        // 11 emoji are 22 UTF-16 units: still too short.
        var errors = new FieldErrors();
        Assert.Null(FieldRules.RegistrationPassword(string.Concat(Enumerable.Repeat("\U0001F600", 11)), errors));
        AssertSingleError(errors, "password", FieldRules.RegistrationPasswordMessage);
    }

    [Fact]
    public void A_password_is_not_trimmed()
    {
        // 10 characters plus two spaces: 12 characters, valid, and kept as entered.
        const string Password = " abcdefghij ";

        Assert.Equal(Password, FieldRules.RegistrationPassword(Password, new FieldErrors()));
        Assert.Equal(Password, FieldRules.SignInPassword(Password, new FieldErrors()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_empty_sign_in_password_fails(string? password)
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.SignInPassword(password, errors));
        AssertSingleError(errors, "password", FieldRules.SignInPasswordMessage);
    }

    [Fact]
    public void A_sign_in_password_has_no_minimum_and_a_1024_maximum()
    {
        Assert.Equal("x", FieldRules.SignInPassword("x", new FieldErrors()));
        Assert.NotNull(FieldRules.SignInPassword(new string('p', 1024), new FieldErrors()));
        Assert.NotNull(FieldRules.SignInPassword(string.Concat(Enumerable.Repeat("\U0001F600", 1024)), new FieldErrors()));

        var errors = new FieldErrors();
        Assert.Null(FieldRules.SignInPassword(new string('p', 1025), errors));
        AssertSingleError(errors, "password", FieldRules.SignInPasswordMessage);
    }

    [Theory]
    [InlineData("Ana", "Ana")]
    [InlineData("  Ana Smith ", "Ana Smith")]
    public void A_display_name_is_trimmed(string input, string expected)
    {
        Assert.Equal(expected, FieldRules.DisplayName(input, new FieldErrors()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void A_blank_display_name_fails(string? input)
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.DisplayName(input, errors));
        AssertSingleError(errors, "displayName", FieldRules.DisplayNameMessage);
    }

    [Fact]
    public void A_display_name_of_100_characters_passes_and_101_fails()
    {
        Assert.NotNull(FieldRules.DisplayName(new string('d', 100), new FieldErrors()));

        var errors = new FieldErrors();
        Assert.Null(FieldRules.DisplayName(new string('d', 101), errors));
        AssertSingleError(errors, "displayName", FieldRules.DisplayNameMessage);
    }

    [Fact]
    public void A_team_name_is_trimmed_and_1_to_60_characters()
    {
        Assert.Equal("Platform Engineering", FieldRules.TeamName("  Platform Engineering ", new FieldErrors()));
        Assert.NotNull(FieldRules.TeamName(new string('t', 60), new FieldErrors()));

        foreach (var bad in new[] { null, "", "   ", new string('t', 61) })
        {
            var errors = new FieldErrors();
            Assert.Null(FieldRules.TeamName(bad, errors));
            AssertSingleError(errors, "name", FieldRules.TeamNameMessage);
        }
    }

    [Fact]
    public void A_registration_team_id_must_be_a_uuid()
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(id, FieldRules.TeamId(id.ToString(), new FieldErrors()));

        foreach (var bad in new[] { null, "", "x", "123", id.ToString("N") + "z" })
        {
            var errors = new FieldErrors();
            Assert.Null(FieldRules.TeamId(bad, errors));
            AssertSingleError(errors, "teamId", FieldRules.TeamIdMessage);
        }
    }

    [Fact]
    public void A_user_list_team_filter_is_optional_but_must_be_a_uuid_when_given()
    {
        var errors = new FieldErrors();
        Assert.Null(FieldRules.TeamIdFilter(null, errors));
        Assert.Null(FieldRules.TeamIdFilter("", errors));
        Assert.False(errors.HasErrors);

        var id = Guid.CreateVersion7();
        Assert.Equal(id, FieldRules.TeamIdFilter(id.ToString(), errors));

        Assert.Null(FieldRules.TeamIdFilter("x", errors));
        AssertSingleError(errors, "teamId", FieldRules.TeamIdMessage);
    }

    [Theory]
    [InlineData("employee")]
    [InlineData("manager")]
    [InlineData("admin")]
    public void A_known_role_passes(string role)
    {
        Assert.Equal(role, FieldRules.Role(role, new FieldErrors()));
        Assert.Equal(role, FieldRules.RoleFilter(role, new FieldErrors()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("boss")]
    [InlineData("Admin")]
    public void An_unknown_role_fails(string? role)
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.Role(role, errors));
        AssertSingleError(errors, "role", FieldRules.RoleMessage);
    }

    [Fact]
    public void The_role_filter_is_optional()
    {
        var errors = new FieldErrors();

        Assert.Null(FieldRules.RoleFilter(null, errors));
        Assert.False(errors.HasErrors);
        Assert.Null(FieldRules.RoleFilter("boss", errors));
        AssertSingleError(errors, "role", FieldRules.RoleMessage);
    }

    [Fact]
    public void A_managed_team_is_required_for_a_manager_and_ignored_otherwise()
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(id, FieldRules.ManagedTeamId("manager", id.ToString(), new FieldErrors()));

        foreach (var bad in new[] { null, "", "x" })
        {
            var errors = new FieldErrors();
            Assert.Null(FieldRules.ManagedTeamId("manager", bad, errors));
            AssertSingleError(errors, "managedTeamId", FieldRules.ManagedTeamIdMessage);
        }

        var ignored = new FieldErrors();
        Assert.Null(FieldRules.ManagedTeamId("employee", "x", ignored));
        Assert.Null(FieldRules.ManagedTeamId("admin", id.ToString(), ignored));
        Assert.False(ignored.HasErrors);
    }

    [Fact]
    public void A_status_must_be_active_or_deactivated()
    {
        Assert.Equal("active", FieldRules.Status("active", new FieldErrors()));
        Assert.Equal("deactivated", FieldRules.Status("deactivated", new FieldErrors()));

        foreach (var bad in new[] { null, "", "disabled" })
        {
            var errors = new FieldErrors();
            Assert.Null(FieldRules.Status(bad, errors));
            AssertSingleError(errors, "status", FieldRules.StatusMessage);
        }

        var filter = new FieldErrors();
        Assert.Null(FieldRules.StatusFilter(null, filter));
        Assert.False(filter.HasErrors);
        Assert.Null(FieldRules.StatusFilter("disabled", filter));
        AssertSingleError(filter, "status", FieldRules.StatusMessage);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("1", 1)]
    [InlineData("7", 7)]
    public void Page_defaults_to_1_and_accepts_positive_integers(string? input, int expected)
    {
        var errors = new FieldErrors();

        Assert.Equal(expected, FieldRules.Page(input, errors));
        Assert.False(errors.HasErrors);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData(" 2")]
    [InlineData("99999999999")]
    public void An_invalid_page_is_a_field_error_not_an_exception(string input)
    {
        var errors = new FieldErrors();

        FieldRules.Page(input, errors);

        AssertSingleError(errors, "page", FieldRules.OutOfRangeMessage);
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData("1", 1)]
    [InlineData("100", 100)]
    public void Page_size_defaults_to_20_and_accepts_1_to_100(string? input, int expected)
    {
        var errors = new FieldErrors();

        Assert.Equal(expected, FieldRules.PageSize(input, errors));
        Assert.False(errors.HasErrors);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("ten")]
    public void An_invalid_page_size_is_a_field_error(string input)
    {
        var errors = new FieldErrors();

        FieldRules.PageSize(input, errors);

        AssertSingleError(errors, "pageSize", FieldRules.OutOfRangeMessage);
    }

    [Fact]
    public void Errors_are_keyed_by_the_camel_case_request_field_names()
    {
        var errors = new FieldErrors();
        FieldRules.Email("x", errors);
        FieldRules.DisplayName("", errors);
        FieldRules.RegistrationPassword("short", errors);
        FieldRules.TeamId("x", errors);
        FieldRules.TeamName("", errors);
        FieldRules.Role("x", errors);
        FieldRules.ManagedTeamId("manager", null, errors);
        FieldRules.Status("x", errors);
        FieldRules.Page("x", errors);
        FieldRules.PageSize("x", errors);

        Assert.Equal(
            ["displayName", "email", "managedTeamId", "name", "page", "pageSize", "password", "role", "status", "teamId"],
            errors.Errors.Keys.Order(StringComparer.Ordinal));
    }

    private static void AssertSingleError(FieldErrors errors, string field, string message)
    {
        var (key, messages) = Assert.Single(errors.Errors);
        Assert.Equal(field, key);
        Assert.Equal([message], messages);
    }
}
