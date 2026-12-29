using System;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Holds the application of one session. Disposing it ends an application that the driver started, and only
/// disconnects from one that was already running.
/// </summary>
public interface ISwingApplication : IAsyncDisposable
{
    #region *** Properties   ***
    /// <summary>
    /// Gets the agent inside the application.
    /// </summary>
    ISwingAgent Agent { get; }

    /// <summary>
    /// Gets a value indicating whether the driver started the application and ends it.
    /// </summary>
    bool IsOwned { get; }
    #endregion
}
