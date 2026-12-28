namespace Swing.DriverServer.Domain;

/// <summary>
/// Holds the time limits of the driver.
/// </summary>
public class SwingDriverSettings
{
    #region *** Constants    ***
    /// <summary>
    /// The section of the configuration.
    /// </summary>
    public const string SectionName = "SwingDriver";
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the milliseconds an application gets for one request, such as a click with everything it causes.
    /// </summary>
    public int CommandTimeoutMilliseconds { get; set; } = 30000;

    /// <summary>
    /// Gets or sets the milliseconds an application gets to connect and to open its first window.
    /// </summary>
    public int StartTimeoutMilliseconds { get; set; } = 60000;
    #endregion
}
