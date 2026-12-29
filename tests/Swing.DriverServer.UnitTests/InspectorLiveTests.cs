using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Extensions;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Models;
using Swing.DriverServer.UnitTests.Support;

using InspectorNative = Swing.DriverServer.Inspector.Native.NativeMethods;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("SwingLive")]
public class InspectorLiveTests
{
    // The server of the driver tests, on a free port.
    private static WebApplication _application;

    // The address of the server.
    private static string _url;

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [ClassInitialize]
    public static async Task Initialize(TestContext context)
    {
        // Listen on this machine only, so a firewall never asks during a test.
        string[] arguments = [$"--SwingAgent:AgentDirectory={JavaTestEnvironment.AgentDirectory}"];
        _application = SwingDriverHost.NewApplication(arguments, url: "http://127.0.0.1:0");
        await _application.StartAsync(context.CancellationToken);
        _url = $"{_application.Urls.Single()}/wd/hub";
    }

    [ClassCleanup]
    public static async Task Cleanup()
    {
        // Stop the server, which ends every session a failed test left open.
        await _application.DisposeAsync();
    }

    [TestMethod(DisplayName = "Verify that a local application is inspected without a server and keeps running afterwards.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("17-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task LocalApplicationTest(string version)
    {
        // Arrange: start the simulator, and find it in the list.
        using var process = StartSimulator(version, screen: "form");

        try
        {
            await using var applications = new LocalApplications(
                new SwingApplicationHost(JavaTestEnvironment.NewSettings())
            );
            var option = await WaitApplicationAsync(applications, process.Id);

            // Act: load the agent and inspect.
            await using (var source = new InspectorSource(await applications.ConnectAsync(option)))
            {
                await AssertInspectionAsync(source);
                Assert.IsFalse(source.Features.HasScreenCanvas);
            }

            // Assert: leaving did not end the application.
            Assert.IsFalse(process.HasExited);
        }
        finally
        {
            process.Kill();
        }
    }

    [TestMethod(DisplayName = "Verify that a driver session shows the same controls and a screenshot, and that only an own session is ended.")]
    public async Task DriverSessionTest()
    {
        // Arrange: create a session, and join it a second time.
        var owner = await NewSessionAsync(screen: "form");
        await using var source = new InspectorSource(owner);
        var guest = new SwingDriverClient(_url);
        await guest.ConnectSessionAsync(owner.SessionId);

        // Act: inspect through the owner, and leave as the guest.
        await AssertInspectionAsync(source);
        var capture = await source.GetScreenCaptureAsync();
        await guest.DisposeAsync();
        await using var status = new SwingDriverClient(_url);
        var afterGuest = await status.GetSessionsAsync();
        await source.DisposeAsync();
        var afterOwner = await status.GetSessionsAsync();

        // Assert: the picture belongs to the window, and the guest left the session alone.
        Assert.IsGreaterThan(1000, capture.Image.Length);
        Assert.IsGreaterThan(100, capture.WindowRectangle.Width);
        Assert.IsFalse(guest.IsOwner);
        Assert.Contains(owner.SessionId, afterGuest);
        Assert.DoesNotContain(owner.SessionId, afterOwner);
    }

    [TestMethod(DisplayName = "Verify that the cursor finds the control of the window in front and not the one behind it.")]
    public async Task DialogTest()
    {
        // Arrange: open a dialog over the window.
        await using var source = new InspectorSource(await NewSessionAsync(screen: "dialogs"));
        var opener = await FindAsync(source, "//JButton[@name='message']");
        await source.InvokeActionAsync(opener.Id, ActionCatalog.Click, text: null);
        var button = await FindAsync(source, "//JDialog//JButton");

        // Act: look at the middle of the button in the dialog.
        var hit = await source.GetElementAtAsync(NewPoint(source, button, isDialog: true));
        var windows = await source.GetChildrenAsync(InspectorSource.RootId);

        // Assert: the button of the dialog is found, and the tree has both windows.
        Assert.AreEqual(button.Id, hit?.Id);
        Assert.HasCount(2, windows);

        // Act: close the dialog, and look for the button again.
        await source.InvokeActionAsync(button.Id, ActionCatalog.Click, text: null);
        var gone = await source.GetSnapshotAsync(button.Id);

        // Assert: the button is gone, and an action on it says so.
        Assert.IsNull(gone);
        var error = await Assert.ThrowsExactlyAsync<SwingDriverException>(
            () => source.InvokeActionAsync(button.Id, ActionCatalog.Click, text: null)
        );
        Assert.AreEqual(WebDriverErrorCodes.StaleElementReference, error.Error);
    }

    [TestMethod(DisplayName = "Verify that a password is not shown, and that an application that ends is reported.")]
    public async Task PasswordTest()
    {
        // Arrange: open the logon screen.
        await using var source = new InspectorSource(await NewSessionAsync(screen: "logon"));
        var password = await FindAsync(source, "//JPasswordField");

        // Act: type a password and read everything about the field.
        await source.InvokeActionAsync(password.Id, ActionCatalog.SendText, "secret");
        var snapshot = await source.GetSnapshotAsync(password.Id);

        // Assert: the tree shows the label, and no property has the password.
        Assert.AreEqual("Password", snapshot.Summary.Text);
        Assert.DoesNotContain("secret", string.Join('|', snapshot.Properties.Select(i => i.Value)));

        // Act: end the application behind the back of the inspector.
        using var process = Process.GetProcessById(source.ProcessId);
        process.Kill();
        await process.WaitForExitAsync(TestContext.CancellationToken);

        // Assert: the failure names the reason, which the window uses to close the source.
        var error = await Assert.ThrowsExactlyAsync<SwingDriverException>(source.GetRootAsync);
        Assert.AreEqual(SwingErrorKinds.ApplicationClosed, error.ErrorKind);
    }

    [TestMethod(DisplayName = "Verify that keys, menus, entries and members work, and that the driver refuses other members.")]
    public async Task ActionsTest()
    {
        // Arrange: open the form.
        await using var source = new InspectorSource(await NewSessionAsync(screen: "form"));
        var slider = await FindAsync(source, "//JSlider");
        var combo = await FindAsync(source, "//JComboBox");
        var frame = await FindAsync(source, "//JFrame");

        // Act: write and read a property, choose an entry and a menu item, and send a key.
        await source.InvokeMemberAsync(
            slider.Id,
            NewInvocation(MemberInvocation.SetProperty, "value", 70)
        );
        var value = await source.InvokeMemberAsync(
            slider.Id,
            NewInvocation(MemberInvocation.GetProperty, "value")
        );
        await source.InvokeActionAsync(combo.Id, ActionCatalog.SelectItem, "Israel");
        await source.SendKeyAsync(slider.Id, ActionCatalog.Keys.Single(i => i.Name == "Right"));
        var moved = await source.InvokeMemberAsync(
            slider.Id,
            NewInvocation(MemberInvocation.GetProperty, "value")
        );
        string[] path =
        [
            "File",
            "Export",
            "PDF"
        ];
        await source.InvokeMenuAsync(frame.Id, path);
        var status = await FindAsync(source, "//JLabel[@name='status']");

        // Assert: the application saw all of it.
        Assert.AreEqual("70", value);
        Assert.AreEqual("71", moved);
        Assert.AreEqual("Israel", (await FindAsync(source, "//JComboBox")).Summary.Text);
        Assert.Contains("PDF", status.Summary.Text);

        // Assert: a member that is not allowed is refused, and a write without a value never reaches the driver.
        var refused = await Assert.ThrowsExactlyAsync<SwingDriverException>(
            () => source.InvokeMemberAsync(
                slider.Id,
                NewInvocation(MemberInvocation.Method, "removeAll")
            )
        );
        Assert.AreEqual(WebDriverErrorCodes.UnsupportedOperation, refused.Error);
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => source.InvokeMemberAsync(
                slider.Id,
                NewInvocation(MemberInvocation.SetProperty, "value")
            )
        );
    }

    // Checks what both kinds of sources have in common on the form of the simulator.
    private static async Task AssertInspectionAsync(InspectorSource source)
    {
        // Act: find a control by its place, and read its details.
        var field = await FindAsync(source, "//JTextField[@editable='true' and @enabled='true']");
        var hit = await source.GetElementAtAsync(NewPoint(source, field, isDialog: false));
        var snapshot = await source.GetSnapshotAsync(field.Id);
        var locators = await source.GetLocatorsAsync(field.Id);
        var labels = new LocatorModel
        {
            Using = "tag name",
            Value = "JLabel"
        };
        var (count, _) = await source.FindElementsAsync(labels);

        // Assert: the cursor finds the same control, and the last locator is its own path.
        Assert.AreEqual(field.Id, hit?.Id);
        Assert.AreEqual(InspectorSource.RootId, snapshot.AncestorIds[0]);
        Assert.AreEqual("/JFrame[0]", snapshot.WindowId);
        Assert.IsTrue(locators[^1].IsUnique);
        Assert.IsGreaterThan(1, count);

        // Act: type, and move through the tree.
        await source.InvokeActionAsync(field.Id, ActionCatalog.Clear, text: null);
        await source.InvokeActionAsync(field.Id, ActionCatalog.SendText, "Anna");
        var typed = await source.GetSnapshotAsync(field.Id);
        var parent = await source.GetRelativeIdAsync(field.Id, InspectorNavigation.Parent);

        // Assert: the application has the text.
        Assert.AreEqual("Anna", typed.Summary.Text);
        Assert.AreEqual(snapshot.AncestorIds[^1], parent);

        // Assert: a cursor over another program finds nothing.
        Assert.IsNull(await source.GetElementAtAsync(new InspectorPoint(1, 1, WindowHandle: 1)));
    }

    // Finds the first match of an expression.
    private static async Task<HitResult> FindAsync(InspectorSource source, string xpath)
    {
        var locator = new LocatorModel
        {
            Using = "xpath",
            Value = xpath
        };
        var (_, hits) = await source.FindElementsAsync(locator);

        return hits[0];
    }

    // Creates a call of a member.
    private static MemberInvocation NewInvocation(
        string kind,
        string name,
        params object[] arguments
    )
    {
        return new MemberInvocation
        {
            Arguments = arguments,
            Kind = kind,
            Name = name
        };
    }

    // Creates the cursor position over the middle of a control, without moving the real cursor.
    private static InspectorPoint NewPoint(InspectorSource source, HitResult control, bool isDialog)
    {
        var place = control.DesktopRectangle;
        var x = place.X + (place.Width / 2);
        var y = place.Y + (place.Height / 2);

        // The dialog is the smallest window that contains the place, and the main window is the largest.
        var windows = InspectorNative
            .GetProcessWindows(source.ProcessId)
            .Where(i => x >= i.Rectangle.X && x < i.Rectangle.X + i.Rectangle.Width)
            .Where(i => y >= i.Rectangle.Y && y < i.Rectangle.Y + i.Rectangle.Height)
            .OrderBy(i => i.Rectangle.Width * i.Rectangle.Height)
            .ToArray();
        var window = isDialog
            ? windows[0]
            : windows[^1];

        return new InspectorPoint(x, y, window.Handle);
    }

    // Creates a session with the simulator on the newest Java.
    private static async Task<SwingDriverClient> NewSessionAsync(string screen)
    {
        var options = new SwingOptionsModel
        {
            App = JavaTestEnvironment.SimulatorPath,
            Arguments = NewArguments(screen),
            JavaArguments = JavaTestEnvironment.MemoryArguments,
            JavaPath = JavaTestEnvironment.GetJavaPath("25-x64")
        };
        var capabilities = new JsonObject
        {
            [SwingOptionsModel.CapabilityName] = JsonSerializer.SerializeToNode(
                options,
                JsonSerializerOptions.Web
            )
        };
        var client = new SwingDriverClient(_url);
        await client.NewSessionAsync(capabilities);

        return client;
    }

    // Lets the simulator end by itself, so a test that is killed leaves nothing behind.
    private static string[] NewArguments(string screen)
    {
        return
        [
            "--screen",
            screen,
            "--offscreen",
            "--exit-after",
            "60"
        ];
    }

    // Starts the simulator the way a user does, without the driver.
    private static Process StartSimulator(string version, string screen)
    {
        var startInfo = new ProcessStartInfo(JavaTestEnvironment.GetJavaPath(version))
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };

        foreach (var argument in JavaTestEnvironment.MemoryArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(JavaTestEnvironment.SimulatorPath);

        foreach (var argument in NewArguments(screen))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return Process.Start(startInfo);
    }

    // Waits until the application has a window and is listed.
    private static async Task<ApplicationOption> WaitApplicationAsync(
        LocalApplications applications,
        int processId
    )
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var options = await applications.GetApplicationsAsync();

            if (options.FirstOrDefault(i => i.Application.ProcessId == processId) is { } option)
            {
                return option;
            }

            await Task.Delay(millisecondsDelay: 200);
        }

        throw new TimeoutException($"The process {processId} is not in the list.");
    }
}
