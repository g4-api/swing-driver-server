using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;
using Swing.DriverServer.UnitTests.Support;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingLive")]
public class SwingLiveTests
{
    // The time an application gets to start and connect on a machine that runs six JVMs at once.
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(25);

    // The time a single request gets.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod(DisplayName = "Verify that the agent attaches to a running application, survives a busy event " +
        "thread, reports a removed control as stale, does not keep it alive, and leaves the application running.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ConnectApplicationTest(string version)
    {
        // Arrange: open the application as a user does, without the agent.
        using var fixture = await FixtureProcess.StartAsync(JavaTestEnvironment.GetJavaPath(version));
        var host = new SwingApplicationHost(JavaTestEnvironment.NewSettings());
        var options = fixture.NewAttachOptions();

        // Act: attach to it.
        await using (var application = await ConnectAsync(host, options))
        {
            var agent = application.Agent;

            // Assert: the agent runs in the right process, and Jemmy loads there.
            Assert.IsFalse(application.IsOwned);
            Assert.AreEqual(fixture.ProcessId, agent.ProcessId);
            var jemmyVersion = await InvokeAsync<string>(
                agent,
                SwingAgentMethods.GetJemmyVersion,
                null,
                Timeout
            );
            Assert.AreEqual("3.0.13.0", jemmyVersion);

            // Act: block the event thread until the test releases it.
            await fixture.SendAsync("busy", answer: "done busy");
            var busy = await Assert.ThrowsExactlyAsync<SwingDriverException>(
                () => InvokeAsync<SwingNodeModel[]>(
                    agent,
                    SwingAgentMethods.GetTree,
                    null,
                    TimeSpan.FromSeconds(1)
                )
            );

            // Assert: the request reports the busy application, and the connection still works, now and afterwards.
            Assert.AreEqual(SwingErrorKinds.ApplicationBusy, busy.ErrorKind);
            var answer = await InvokeAsync<string>(agent, SwingAgentMethods.Ping, null, Timeout);
            Assert.AreEqual("pong", answer);
            await fixture.SendAsync("free", answer: "done free");
            var tree = await InvokeAsync<SwingNodeModel[]>(
                agent,
                SwingAgentMethods.GetTree,
                null,
                Timeout
            );

            // Act: take a control off the screen after its reference was handed out.
            var parameters = new { @ref = Find(tree, "temporary").Reference };
            var node = await InvokeAsync<SwingNodeModel>(
                agent,
                SwingAgentMethods.GetElement,
                parameters,
                Timeout
            );

            // Act: remove the control and use its old reference.
            await fixture.SendAsync("remove", answer: "done remove");
            var stale = await Assert.ThrowsExactlyAsync<SwingDriverException>(
                () => InvokeAsync<SwingNodeModel>(
                    agent,
                    SwingAgentMethods.GetElement,
                    parameters,
                    Timeout
                )
            );

            // Assert: the reference worked before, is stale now, and does not hold the control in memory.
            Assert.AreEqual("Temporary", node.Text);
            Assert.AreEqual(WebDriverErrorCodes.StaleElementReference, stale.Error);
            await fixture.SendAsync("collect", answer: "done collected");
        }

        // Act: attach a second time, as the next session does.
        await using (var application = await ConnectAsync(host, options))
        {
            // Act: read the windows.
            var windows = await InvokeAsync<SwingNodeModel[]>(
                application.Agent,
                SwingAgentMethods.GetWindows,
                parameters: null,
                Timeout
            );
            Assert.AreEqual(fixture.Title, windows.Single().Text);
        }

        // Assert: the application still runs, and nothing but the notes of the JVM about agents joined its output.
        Assert.IsFalse(fixture.HasExited);
        string[] expected =
        [
            "fixture started",
            "done busy",
            "done free",
            "done remove",
            "done collected"
        ];

        // Leave out what Java 8 prints on a Mac about fonts. It comes before the application says that it started.
        string[] actual =
        [
            .. fixture
                .Lines
                .SkipWhile(i => i != "fixture started")
                .Where(i => !i.StartsWith("WARNING:"))
        ];
        Assert.AreSequenceEqual(expected, actual);
    }

    [TestMethod(DisplayName = "Verify that a missing 32-bit runtime is named before the application is touched.")]
    public async Task ConnectApplicationMissingRuntimeTest()
    {
        // Arrange: open a 32-bit application and name a runtime folder that does not exist.
        using var fixture = await FixtureProcess.StartAsync(JavaTestEnvironment.GetJavaPath("8-x86"));
        var settings = JavaTestEnvironment.NewSettings();
        settings.AttachRuntimeX86 = Path.Combine(JavaTestEnvironment.AgentDirectory, "missing");
        var host = new SwingApplicationHost(settings);

        // Act: attach to it.
        var exception = await Assert.ThrowsExactlyAsync<SwingDriverException>(
            () => ConnectAsync(host, new SwingAttachOptionsModel { ProcessId = fixture.ProcessId })
        );

        // Assert: the failure says what to install.
        Assert.AreEqual(SwingErrorKinds.AttachRuntimeMissing, exception.ErrorKind);
        Assert.Contains("32-bit", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that the list names the process, title, main class and bitness.")]
    #region *** Data Set ***
    [DataRow("8-x86", true)]
    [DataRow("25-x64", false)]
    #endregion
    public async Task GetApplicationsTest(string version, bool is32Bit)
    {
        // Arrange: open one application that the list has to contain.
        using var fixture = await FixtureProcess.StartAsync(JavaTestEnvironment.GetJavaPath(version));
        var host = new SwingApplicationHost(JavaTestEnvironment.NewSettings());

        // Act: list what is open; other applications of the user can be in the list too.
        var applications = await host.GetApplicationsAsync(TestContext.CancellationToken);

        // Assert: every member of the entry is right.
        var application = applications.Single(i => i.ProcessId == fixture.ProcessId);
        Assert.AreEqual(is32Bit, application.Is32Bit);
        Assert.AreEqual(JavaTestEnvironment.FixturePath, application.MainClass);
        string[] expected = OperatingSystem.IsWindows()
            ? [fixture.Title]
            : [];
        Assert.AreSequenceEqual(expected, application.WindowTitles);
    }

    [TestMethod(DisplayName = "Verify that a launched jar connects, shows its controls, " +
        "and ends with the session.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task StartApplicationJarTest(string version)
    {
        // Arrange: describe the application with a unique title.
        var title = FixtureProcess.NewTitle();
        var host = new SwingApplicationHost(JavaTestEnvironment.NewSettings());
        var options = new SwingLaunchOptionsModel
        {
            App = JavaTestEnvironment.FixturePath,
            Arguments = [title],
            JavaArguments = JavaTestEnvironment.MemoryArguments,
            JavaPath = JavaTestEnvironment.GetJavaPath(version)
        };

        // Act: start it and read its controls once the window is open.
        int processId;
        await using (var application = await StartAsync(host, options))
        {
            processId = application.Agent.ProcessId;

            // Act: wait for the window and read the tree.
            await WaitForWindowAsync(application.Agent, title);
            var tree = await InvokeAsync<SwingNodeModel[]>(
                application.Agent,
                SwingAgentMethods.GetTree,
                parameters: null,
                Timeout
            );

            // Assert: text of any alphabet, the label, the tooltip and the type of a derived class arrive intact.
            var order = Find(tree, "order");
            Assert.IsTrue(application.IsOwned);
            Assert.AreEqual("42 \u05D0 \"quoted\" \U0001F600", order.Text);
            Assert.AreEqual("Order", order.Label);
            Assert.IsTrue(order.Editable);
            Assert.AreEqual("JButton", Find(tree, "temporary").Type);
            Assert.StartsWith("/JFrame[0]/JRootPane[0]/", order.Id);
            Assert.AreEqual("Saves the order", Expand(tree).Single(i => i.Text == "Save").Tooltip);

            // Assert: a password is never read, and a hidden control is not listed.
            Assert.IsNull(Find(tree, "password").Text);
            Assert.DoesNotContain(i => i.Text == "Hidden", Expand(tree));
        }

        // Assert: the end of the session ended the process.
        Assert.ThrowsExactly<ArgumentException>(() => Process.GetProcessById(processId));
    }

    [TestMethod(DisplayName = "Verify that an application that ends early fails fast instead of at the timeout.")]
    public async Task StartApplicationEndsEarlyTest()
    {
        // Arrange: start a JVM that refuses its command line before it loads the agent.
        var host = new SwingApplicationHost(JavaTestEnvironment.NewSettings());
        var options = new SwingLaunchOptionsModel
        {
            JavaArguments = ["-XX:NoSuchOption"],
            JavaPath = JavaTestEnvironment.GetJavaPath("25-x64")
        };
        var watch = Stopwatch.StartNew();

        // Act: start it.
        var exception = await Assert.ThrowsExactlyAsync<SwingDriverException>(() => StartAsync(
            host,
            options
        ));

        // Assert: only the grace period passed.
        Assert.AreEqual(SwingErrorKinds.AgentNotConnected, exception.ErrorKind);
        Assert.IsLessThan(StartTimeout, watch.Elapsed);
    }

    [TestMethod(DisplayName = "Verify that a program that starts its own JVM loads the agent from a folder with spaces.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task StartApplicationProgramTest(string version)
    {
        // Arrange: copy the agent to a folder with a space and write a launcher, as installed applications have one.
        var javaPath = JavaTestEnvironment.GetJavaPath(version);
        var directory = Directory.CreateTempSubdirectory("g4 swing test ");

        try
        {
            foreach (var file in new DirectoryInfo(JavaTestEnvironment.AgentDirectory).EnumerateFiles("*.jar"))
            {
                file.CopyTo(Path.Combine(directory.FullName, file.Name));
            }

            var title = FixtureProcess.NewTitle();
            var memory = string.Join(' ', JavaTestEnvironment.MemoryArguments);
            var command = $"\"{javaPath}\" {memory} -jar \"{JavaTestEnvironment.FixturePath}\" \"{title}\"";
            var launcherPath = Path.Combine(directory.FullName, "launcher.cmd");

            // Arrange: write a starter for the current system.
            await File.WriteAllTextAsync(
                launcherPath,
                contents: OperatingSystem.IsWindows()
                    ? $"@{command}\r\n"
                    : $"#!/bin/sh\n{command}\n",
                TestContext.CancellationToken
            );

            // Linux and Mac start a script only when it is marked as a program.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    launcherPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }

            var host = new SwingApplicationHost(new SwingAgentSettings { AgentDirectory = directory.FullName });
            int processId;

            // Act: start the launcher, which starts the JVM.
            var options = new SwingLaunchOptionsModel { App = launcherPath };
            await using (var application = await StartAsync(host, options))
            {
                processId = application.Agent.ProcessId;

                // Act: wait for the window, which proves that the inner JVM loaded the agent.
                await WaitForWindowAsync(application.Agent, title);
            }

            // Assert: the JVM ended too, although the driver only started the launcher.
            Assert.ThrowsExactly<ArgumentException>(() => Process.GetProcessById(processId));
        }
        finally
        {
            // Remove the copy of the agent; the application that used it is gone.
            await RemoveDirectoryAsync(directory);
        }
    }

    [TestMethod(DisplayName = "Verify that new Java versions print no warning when the agent is part of the launch.")]
    #region *** Data Set ***
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task StartApplicationWarningTest(string version)
    {
        // Arrange: build the command of the driver, but run it with its output redirected.
        using var listener = new SwingAgentListener();
        var title = FixtureProcess.NewTitle();
        var options = new SwingLaunchOptionsModel
        {
            App = JavaTestEnvironment.FixturePath,
            Arguments = [title],
            JavaArguments = JavaTestEnvironment.MemoryArguments,
            JavaPath = JavaTestEnvironment.GetJavaPath(version)
        };
        var agentPath = JavaTestEnvironment.NewSettings().GetAgentPath();
        var startInfo = SwingApplicationHost.NewStartInfo(
            options,
            agentPath,
            listener.ConnectionFile
        );

        // Act: start the application and use the agent, including Jemmy.
        var connection = listener.ConnectAgentAsync(TestContext.CancellationToken);
        using var fixture = await FixtureProcess.StartAsync(startInfo, title);
        using var agent = await connection.WaitAsync(StartTimeout, TestContext.CancellationToken);
        await InvokeAsync<string>(agent, SwingAgentMethods.GetJemmyVersion, null, Timeout);

        // Assert: the output holds nothing but the line of the application itself.
        Assert.AreSequenceEqual(["fixture started"], fixture.Lines);
    }

    // Finds a control by its name in a tree; a missing or doubled one fails the test.
    private static SwingNodeModel Find(IEnumerable<SwingNodeModel> nodes, string name)
    {
        return Expand(nodes).Single(i => i.Name == name);
    }

    // Lists a tree in document order.
    private static IEnumerable<SwingNodeModel> Expand(IEnumerable<SwingNodeModel> nodes)
    {
        return nodes.SelectMany(i => Expand(i.Children ?? []).Prepend(i));
    }

    // Attaches with the timeout of the live tests.
    private async Task<ISwingApplication> ConnectAsync(
        SwingApplicationHost host,
        SwingAttachOptionsModel options
    )
    {
        return await host.ConnectApplicationAsync(
            options,
            StartTimeout,
            TestContext.CancellationToken
        );
    }

    // Calls the agent with the cancellation of the run.
    private async Task<T> InvokeAsync<T>(
        ISwingAgent agent,
        string method,
        object parameters,
        TimeSpan timeout
    )
    {
        return await agent.InvokeAsync<T>(
            method,
            parameters,
            timeout,
            TestContext.CancellationToken
        );
    }

    // Removes a folder. Another program, such as a virus scanner, can hold a new file for a moment, so try again.
    private static async Task RemoveDirectoryAsync(DirectoryInfo directory)
    {
        var watch = Stopwatch.StartNew();

        while (true)
        {
            // The application can hold the folder for a moment after its end, so try again until the limit.
            try
            {
                directory.Delete(recursive: true);

                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && watch.Elapsed < Timeout)
            {
                await Task.Delay(millisecondsDelay: 100);
            }
        }
    }

    // Starts an application with the timeout of the live tests.
    private async Task<ISwingApplication> StartAsync(
        SwingApplicationHost host,
        SwingLaunchOptionsModel options
    )
    {
        return await host.StartApplicationAsync(
            options,
            StartTimeout,
            TestContext.CancellationToken
        );
    }

    // Waits for the window, because the agent connects before the application creates it.
    private async Task WaitForWindowAsync(ISwingAgent agent, string title)
    {
        var watch = Stopwatch.StartNew();

        // Look again until the window is open, because Java does not tell when.
        while (true)
        {
            var windows = await InvokeAsync<SwingNodeModel[]>(
                agent,
                SwingAgentMethods.GetWindows,
                null,
                Timeout
            );

            // The title is unique, so no other window can match.
            if (windows.Any(i => i.Text == title))
            {
                return;
            }

            Assert.IsLessThan(StartTimeout, watch.Elapsed);
            await Task.Delay(millisecondsDelay: 50, TestContext.CancellationToken);
        }
    }
}
