using Microsoft.Extensions.Logging.Console;

namespace TeamPulse.BuildingBlocks.Logging;

/// <summary>The settings of <see cref="TeamPulseJsonFormatter"/>, beyond the standard console formatter ones.</summary>
public sealed class TeamPulseJsonFormatterOptions : ConsoleFormatterOptions
{
    #region Properties

    /// <summary>The service name written to every entry.</summary>
    public string Service { get; set; } = "unknown";

    #endregion
}
