using System;
using System.IO;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingApplicationHost")]
[TestCategory("UnitTest")]
public class SwingApplicationHostTests
{
    // Stands for the jar of the agent; the command is only built, never run.
    private const string AgentPath = @"C:\driver files\agent\swing-agent.jar";

    // Stands for the connection file.
    private const string ConnectionFile = @"C:\temp\connection.properties";

    // The option that both paths give.
    private const string AgentOption = $"-javaagent:{AgentPath}={ConnectionFile}";

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod(DisplayName = "Verify that attaching by title is refused where the system tells no titles.")]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task ConnectApplicationTitleTest()
    {
        // Arrange: name only a title; the folder of the agent is never read.
        var host = new SwingApplicationHost(new SwingAgentSettings());
        var options = new SwingAttachOptionsModel { WindowTitle = "Orders" };

        // Act: attach.
        var exception = await Assert.ThrowsExactlyAsync<SwingDriverException>(
            () => host.ConnectApplicationAsync(
                options,
                TimeSpan.FromSeconds(5),
                TestContext.CancellationToken
            )
        );

        // Assert: the failure names what works instead.
        Assert.AreEqual(WebDriverErrorCodes.InvalidArgument, exception.Error);
        Assert.Contains("processId", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that a main class runs with the agent before the arguments of the JVM.")]
    public void NewStartInfoMainClassTest()
    {
        // Arrange: name a class path and a main class instead of an application.
        var options = new SwingLaunchOptionsModel
        {
            Arguments = ["first"],
            JavaArguments =
            [
                "-cp",
                "app.jar",
                "com.example.Main"
            ],
            JavaPath = @"C:\jdk\bin\java.exe"
        };

        // Act: build the command.
        var startInfo = SwingApplicationHost.NewStartInfo(options, AgentPath, ConnectionFile);

        // Assert: everything after the main class belongs to the application, so the agent comes first.
        string[] expected =
        [
            AgentOption,
            "-cp",
            "app.jar",
            "com.example.Main",
            "first"
        ];
        Assert.AreEqual(@"C:\jdk\bin\java.exe", startInfo.FileName);
        Assert.AreSequenceEqual(expected, startInfo.ArgumentList);
    }

    [TestMethod(DisplayName = "Verify that a jar runs with Java from the search path in its own folder.")]
    public void NewStartInfoJarTest()
    {
        // Arrange: leave out everything that has a fallback, with an explicit null as JSON can carry it.
        var folderPath = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);
        var applicationPath = Path.Combine(folderPath, "Orders.jar");
        var options = new SwingLaunchOptionsModel
        {
            App = applicationPath,
            Arguments = null,
            JavaArguments = ["-Xmx1g"]
        };

        // Act: build the command.
        var startInfo = SwingApplicationHost.NewStartInfo(options, AgentPath, ConnectionFile);

        // Assert: the options of the JVM stand before the jar.
        string[] expected =
        [
            AgentOption,
            "-Xmx1g",
            "-jar",
            applicationPath
        ];
        Assert.AreEqual("java", startInfo.FileName);
        Assert.AreEqual(folderPath, startInfo.WorkingDirectory);
        Assert.AreSequenceEqual(expected, startInfo.ArgumentList);
    }

    [TestMethod(DisplayName = "Verify that options without an application are refused.")]
    public void NewStartInfoNoApplicationTest()
    {
        // Act: build the command of empty options.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => SwingApplicationHost.NewStartInfo(
                new SwingLaunchOptionsModel(),
                AgentPath,
                ConnectionFile
            )
        );

        // Assert: the client learns that its request is incomplete.
        Assert.AreEqual(WebDriverErrorCodes.InvalidArgument, exception.Error);
    }

    [TestMethod(DisplayName = "Verify that a program receives the agent through the environment, quoted for spaces.")]
    public void NewStartInfoProgramTest()
    {
        // Arrange: name a program that starts its own JVM.
        var options = new SwingLaunchOptionsModel
        {
            App = @"C:\apps\Orders.exe",
            Arguments = ["first"]
        };

        // Act: build the command.
        var startInfo = SwingApplicationHost.NewStartInfo(options, AgentPath, ConnectionFile);

        // Assert: the program gets only its own arguments, and the JVM gets the agent next to other options.
        string[] expected = ["first"];
        Assert.AreEqual(@"C:\apps\Orders.exe", startInfo.FileName);
        Assert.AreSequenceEqual(expected, startInfo.ArgumentList);
        Assert.EndsWith($"\"{AgentOption}\"", startInfo.Environment["JAVA_TOOL_OPTIONS"]);
    }

    [TestMethod(DisplayName = "Verify that a program that does not exist is named in the failure.")]
    public async Task StartApplicationMissingProgramTest()
    {
        // Arrange: point to a jar of the agent that exists, so only the program is missing.
        var directory = Directory.CreateTempSubdirectory("g4-swing-test-");

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory.FullName, "swing-agent.jar"),
                contents: string.Empty,
                TestContext.CancellationToken
            );
            var host = new SwingApplicationHost(new SwingAgentSettings { AgentDirectory = directory.FullName });
            var programPath = Path.Combine(directory.FullName, "none.exe");
            var options = new SwingLaunchOptionsModel { App = programPath };

            // Act: start it.
            var exception = await Assert.ThrowsExactlyAsync<SwingDriverException>(
                () => host.StartApplicationAsync(
                    options,
                    TimeSpan.FromSeconds(5),
                    TestContext.CancellationToken
                )
            );

            // Assert: the kind separates this from an application that starts without the agent.
            Assert.AreEqual(SwingErrorKinds.ApplicationNotStarted, exception.ErrorKind);
            Assert.Contains("none.exe", exception.Message);
        }
        finally
        {
            // Remove the folder of this test.
            directory.Delete(recursive: true);
        }
    }
}
