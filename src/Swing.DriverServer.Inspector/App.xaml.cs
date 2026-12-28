using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Inspector.ViewModels;
using Swing.DriverServer.Inspector.Views;

namespace Swing.DriverServer.Inspector;

/// <summary>
/// Starts the inspector. It needs neither Java nor a driver server to open.
/// </summary>
public partial class App : Application
{
    #region *** Constants    ***
    // The time the sessions get to end, so closing the window never hangs on a driver that is gone.
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(3);
    #endregion

    #region *** Fields       ***
    // Holds the state of the window. Disposed when the inspector closes.
    private MainViewModel _viewModel;
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        // Leave the thread of the window, because the sessions end asynchronously and this method cannot wait there.
        if (_viewModel is not null)
        {
            _viewModel.HideHighlights();
            Task.Run(async () => await _viewModel.DisposeAsync().ConfigureAwait(false)).Wait(ExitTimeout);
        }

        base.OnExit(e);
    }

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var settings = LocalApplications.ReadSettings(Path.Combine(
            AppContext.BaseDirectory,
            "appsettings.json"
        ));
        _viewModel = new MainViewModel(
            new LocalApplications(new SwingApplicationHost(settings)),
            new Highlighter(),
            new CapabilitySetStore()
        );
        MainWindow = new MainWindow(_viewModel);
        MainWindow.Show();
    }
    #endregion
}
