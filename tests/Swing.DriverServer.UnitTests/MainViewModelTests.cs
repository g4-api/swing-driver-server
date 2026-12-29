using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Inspector.ViewModels;
using Swing.DriverServer.Inspector.Views;
using Swing.DriverServer.UnitTests.Support;

using InspectorNative = Swing.DriverServer.Inspector.Native.NativeMethods;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("SwingLive")]
public class MainViewModelTests
{
    /// <summary>
    /// Gets or sets the context that names the folder of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod(DisplayName = "Verify the whole way: choose, inspect, hover, pause, act in a dialog, and lose the application.")]
    public async Task InspectTest()
    {
        await RunOnWindowThreadAsync(async () =>
        {
            // Arrange: start the simulator, and the window state without the window.
            using var process = StartSimulator();

            try
            {
                await using var model = NewModel();
                model.IsHighlighterEnabled = false;
                await WaitAsync(
                    () => model.Applications.Any(i => i.Application.ProcessId == process.Id),
                    () => RefreshApplicationsAsync(model)
                );

                // Assert: listing alone shows nothing and has loaded nothing.
                Assert.IsNull(model.SelectedSource);
                Assert.IsNotEmpty(model.TreeHint);

                // Act: inspect the application.
                model.SelectedApplication = model.Applications.Single(i => i.Application.ProcessId == process.Id);
                model.InspectApplicationCommand.Execute(parameter: null);
                await WaitAsync(() => model.RootNodes.Count == 1 && model.RootNodes[0].Children.Count == 1);

                // Act: hover over the first button.
                var opener = await FindAsync(model, "//JButton[@name='message']");
                await model.UpdateCursorAsync(NewPoint(process.Id, opener));
                await WaitAsync(() => model.SelectedId == opener.Id && FindSelected(model)?.Id == opener.Id);

                // Assert: hovering selects in the tree and suggests no locators yet.
                Assert.IsEmpty(model.Locators);

                // Act: pause, and hover over another button.
                model.IsPaused = true;
                await WaitAsync(() => model.Locators.Count > 0);
                var other = await FindAsync(model, "//JButton[@name='confirm']");
                await model.UpdateCursorAsync(NewPoint(process.Id, other));

                // Assert: the selection stays.
                Assert.AreEqual(opener.Id, model.SelectedId);

                // Act: open the dialog, select its button, and close it with that button.
                model.QuickActions.Single(i => i.Label == "Click").Command.Execute(parameter: null);
                await WaitAsync(() => model.RootNodes[0].Children.Count == 2);
                var dialog = model.RootNodes[0].Children.Single(i => i.Id != "/JFrame[0]");
                dialog.IsSelected = true;
                await WaitAsync(() => model.SelectedId == dialog.Id && model.Locators.Count > 0);
                var button = await FindAsync(model, "//JDialog//JButton");
                await model.SelectedSource.InvokeActionAsync(
                    button.Id,
                    ActionCatalog.Click,
                    text: null
                );
                model.RefreshCommand.Execute(parameter: null);
                await WaitAsync(() => model.RootNodes.Count == 1 && model.RootNodes[0].Children.Count == 1);

                // Act: end the application, and use the inspector.
                process.Kill();
                await process.WaitForExitAsync(TestContext.CancellationToken);
                model.RefreshCommand.Execute(parameter: null);
                await WaitAsync(() => model.Sources.Count == 0 && model.StatusText.EndsWith("has ended."));

                // Assert: the window is back at its start.
                Assert.IsNull(model.SelectedSource);
                Assert.IsEmpty(model.RootNodes);
                model.HideHighlights();
            }
            finally
            {
                process.Kill();
            }
        });
    }

    // Finds the first match of an expression in the source on the screen.
    private static async Task<HitResult> FindAsync(MainViewModel model, string xpath)
    {
        var locator = new Swing.DriverServer.Models.LocatorModel
        {
            Using = "xpath",
            Value = xpath
        };
        var (_, hits) = await model.SelectedSource.FindElementsAsync(locator);

        return hits[0];
    }

    // Finds the selected node, however deep it is.
    private static TreeNodeViewModel FindSelected(MainViewModel model)
    {
        var nodes = new Queue<TreeNodeViewModel>(model.RootNodes);

        while (nodes.TryDequeue(out var node))
        {
            if (node.IsSelected)
            {
                return node;
            }

            foreach (var child in node.Children)
            {
                nodes.Enqueue(child);
            }
        }

        return null;
    }

    // Creates the window state with a file of its own.
    private MainViewModel NewModel()
    {
        var path = System.IO.Path.Combine(TestContext.TestRunDirectory, $"{Guid.NewGuid():N}.json");

        return new MainViewModel(
            new LocalApplications(new SwingApplicationHost(JavaTestEnvironment.NewSettings())),
            new Highlighter(),
            new CapabilitySetStore(path)
        );
    }

    // Creates the cursor position over the middle of a control of the main window.
    private static InspectorPoint NewPoint(int processId, HitResult control)
    {
        var place = control.DesktopRectangle;
        var window = InspectorNative
            .GetProcessWindows(processId)
            .MaxBy(i => i.Rectangle.Width * i.Rectangle.Height);

        return new InspectorPoint(
            place.X + (place.Width / 2),
            place.Y + (place.Height / 2),
            window.Handle
        );
    }

    // Lists the applications again and gives the list some time.
    private Task RefreshApplicationsAsync(MainViewModel model)
    {
        model.RefreshApplicationsCommand.Execute(parameter: null);

        return Task.Delay(millisecondsDelay: 300, TestContext.CancellationToken);
    }

    // Runs a test on a thread like the one of a window, which the collections and the frames need.
    private static async Task RunOnWindowThreadAsync(Func<Task> test)
    {
        var completion = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await test();
                    completion.SetResult();
                }
                catch (Exception e)
                {
                    completion.SetException(e);
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task;
    }

    // Starts the simulator the way a user does. It ends by itself if the test is stopped.
    private static Process StartSimulator()
    {
        string[] arguments =
        [
            .. JavaTestEnvironment.MemoryArguments,
            "-jar",
            JavaTestEnvironment.SimulatorPath,
            "--screen",
            "dialogs",
            "--offscreen",
            "--exit-after",
            "60"
        ];

        return Process.Start(new ProcessStartInfo(
            JavaTestEnvironment.GetJavaPath("25-x64"),
            arguments
        )
        {
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }

    // Waits for a state without a repeated action.
    private static Task WaitAsync(Func<bool> condition)
    {
        return WaitAsync(condition, () => Task.Delay(millisecondsDelay: 50));
    }

    // Waits until a state is reached and repeats an action until then.
    private static async Task WaitAsync(Func<bool> condition, Func<Task> action)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(15))
            {
                throw new TimeoutException("The inspector did not reach the state.");
            }

            await action();
        }
    }
}
