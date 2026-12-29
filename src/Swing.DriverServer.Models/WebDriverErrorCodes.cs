/*
 * RESOURCES
 * https://www.w3.org/TR/webdriver/#errors
 */
namespace Swing.DriverServer.Models;

/// <summary>
/// Provides the W3C WebDriver error codes the driver uses.
/// </summary>
public static class WebDriverErrorCodes
{
    #region *** Constants    ***
    /// <summary>
    /// The control exists but does not accept the action, for example because it is disabled.
    /// </summary>
    public const string ElementNotInteractable = "element not interactable";

    /// <summary>
    /// A value of the request is missing or malformed.
    /// </summary>
    public const string InvalidArgument = "invalid argument";

    /// <summary>
    /// The locator is not valid.
    /// </summary>
    public const string InvalidSelector = "invalid selector";

    /// <summary>
    /// The session does not exist or has ended.
    /// </summary>
    public const string InvalidSessionId = "invalid session id";

    /// <summary>
    /// No control matches the locator.
    /// </summary>
    public const string NoSuchElement = "no such element";

    /// <summary>
    /// The window, or the application behind it, is gone.
    /// </summary>
    public const string NoSuchWindow = "no such window";

    /// <summary>
    /// No session was created, because the application was not found, started or connected.
    /// </summary>
    public const string SessionNotCreated = "session not created";

    /// <summary>
    /// The control behind a reference is no longer on the screen.
    /// </summary>
    public const string StaleElementReference = "stale element reference";

    /// <summary>
    /// The application did not finish the work in time.
    /// </summary>
    public const string Timeout = "timeout";

    /// <summary>
    /// The failure has no code of its own.
    /// </summary>
    public const string UnknownError = "unknown error";

    /// <summary>
    /// The driver does not support the action for this control.
    /// </summary>
    public const string UnsupportedOperation = "unsupported operation";
    #endregion
}
