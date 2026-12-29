using System;
using System.Collections.Generic;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Carries a failure that a client can act on: the W3C error code and the cause of the Swing driver.
/// </summary>
public class SwingDriverException : Exception
{
    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance without a message. The error code is <c>unknown error</c>.
    /// </summary>
    public SwingDriverException()
    { }

    /// <summary>
    /// Initializes a new instance with a message. The error code is <c>unknown error</c>.
    /// </summary>
    /// <param name="message">The message for the client.</param>
    public SwingDriverException(string message)
        : base(message)
    { }

    /// <summary>
    /// Initializes a new instance with a message and its cause. The error code is <c>unknown error</c>.
    /// </summary>
    /// <param name="message">The message for the client.</param>
    /// <param name="innerException">The failure behind this one, for the log.</param>
    public SwingDriverException(string message, Exception innerException)
        : base(message, innerException)
    { }

    /// <summary>
    /// Initializes a new instance with the error code and the cause.
    /// </summary>
    /// <param name="error">One of <see cref="WebDriverErrorCodes"/>.</param>
    /// <param name="errorKind">One of <see cref="SwingErrorKinds"/>, or null when the code says it all.</param>
    /// <param name="message">The message for the client.</param>
    public SwingDriverException(string error, string errorKind, string message)
        : base(message)
    {
        // Keep the code and the cause apart: W3C clients know the first, our clients also read the second.
        Error = error;
        ErrorKind = errorKind;
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the W3C error code.
    /// </summary>
    public string Error { get; } = WebDriverErrorCodes.UnknownError;

    /// <summary>
    /// Gets or sets more details for the client, such as the applications that match. Never null.
    /// </summary>
    public IReadOnlyDictionary<string, object> ErrorData { get; init; } = new Dictionary<string, object>();

    /// <summary>
    /// Gets the cause, or null when the error code says it all.
    /// </summary>
    public string ErrorKind { get; }
    #endregion
}
