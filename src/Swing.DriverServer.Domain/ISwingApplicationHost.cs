using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Finds, starts and attaches to Swing applications on this machine.
/// </summary>
public interface ISwingApplicationHost
{
    #region *** Methods      ***
    /// <summary>
    /// Loads the agent into the one running application that matches the options.
    /// </summary>
    /// <param name="options">The selection.</param>
    /// <param name="timeout">The time the agent gets to connect.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The application, which keeps running after it is disposed.</returns>
    /// <exception cref="SwingDriverException">None or several match, or the JVM refuses the agent.</exception>
    Task<ISwingApplication> ConnectApplicationAsync(
        SwingAttachOptionsModel options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Lists the applications of the current desktop that show Swing or AWT windows.
    /// </summary>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The applications, ordered by process.</returns>
    Task<IReadOnlyList<SwingApplicationModel>> GetApplicationsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts an application with the agent.
    /// </summary>
    /// <param name="options">The application.</param>
    /// <param name="timeout">The time the application gets to start and connect.</param>
    /// <param name="cancellationToken">Stops the wait and ends the application.</param>
    /// <returns>The application, which ends when it is disposed.</returns>
    /// <exception cref="SwingDriverException">The application does not start or never loads the agent.</exception>
    Task<ISwingApplication> StartApplicationAsync(
        SwingLaunchOptionsModel options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    );
    #endregion
}
