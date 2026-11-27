using Microsoft.Extensions.Options;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Startup;

/// <summary>
/// The initial administrator (data-model.md section 7 <c>InitialAdmin__*</c>, FR-028). The password
/// is generated per environment: by secrets-init locally, by Secrets Manager in AWS.
/// </summary>
public sealed class InitialAdminOptions
{
    public const string SectionName = "InitialAdmin";

    /// <summary>Not a setting: the initial administrator's display name is this constant.</summary>
    public const string DisplayName = "Administrator";

    public string Email { get; set; } = "admin@teampulse.local";

    public string TeamName { get; set; } = "Administration";

    public string Password { get; set; } = string.Empty;

    public static void Register(IServiceCollection services)
    {
        services.AddOptions<InitialAdminOptions>().BindConfiguration(SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<InitialAdminOptions>, InitialAdminOptionsValidator>();
    }
}

/// <summary>Applies the field rules of data-model.md section 5, naming the setting and never its value.</summary>
public sealed class InitialAdminOptionsValidator : IValidateOptions<InitialAdminOptions>
{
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
            failures.Add($"InitialAdmin__TeamName must be 1 to {FieldRules.TeamNameMaxLength} characters.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
