using System;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Carries one recorded step to the listeners of an agent.
/// </summary>
/// <param name="step">The step.</param>
public sealed class SwingStepEventArgs(SwingStepModel step) : EventArgs
{
    #region *** Properties   ***
    /// <summary>
    /// Gets the recorded step.
    /// </summary>
    public SwingStepModel Step { get; } = step;
    #endregion
}
