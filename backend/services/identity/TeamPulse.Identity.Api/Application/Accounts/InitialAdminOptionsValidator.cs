using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Identity.Application.Validation;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>Applies the field rules of data-model.md section 5, naming the setting and never its value.</summary>
public sealed class InitialAdminOptionsValidator : IValidateOptions<InitialAdminOptions>
{
    #region Public methods

    /// <summary>Validates the password, email address and team name.</summary>
    /// <param name="name">The options name, unused.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, InitialAdminOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (FieldRules.RegistrationPassword(options.Password, new FieldErrors()) is null)
        {
            failures.Add(string.IsNullOrEmpty(options.Password)
                ? "InitialAdmin__Password is required."
                : $"InitialAdmin__Password must be {FieldRules.PasswordMinLength} to {FieldRules.PasswordMaxLength} characters.");
        }

        if (FieldRules.Email(options.Email, new FieldErrors()) is null)
        {
            failures.Add("InitialAdmin__Email is not a valid email address.");
        }

        if (FieldRules.TeamName(options.TeamName, new FieldErrors()) is null)
        {
            failures.Add($"InitialAdmin__TeamName must be 1 to {Domain.Teams.Team.NameMaxLength} characters.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
