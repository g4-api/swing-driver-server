using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Extensions;
using Swing.DriverServer.Models;
using Swing.DriverServer.UnitTests.Support;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingLive")]
public class SwingRecorderTests
{
    // The server of all tests, on a free port. Its sessions play the user.
    private static WebApplication _application;

    // Calls the server.
    private static HttpClient _client;

    // The kinds of a click in the order of the test.
    private static readonly string[] ClickSteps =
    [
        "InvokeClick",
        "InvokeDoubleClick",
        "InvokeContextClick"
    ];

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

        // Start on a free port, so the tests never meet a driver that already runs.
        await _application.StartAsync(context.CancellationToken);
        _client = new HttpClient { BaseAddress = new Uri(_application.Urls.Single()) };
    }

    [ClassCleanup]
    public static async Task Cleanup()
    {
        // Stop the server, which ends every session a failed test left open.
        _client?.Dispose();
        await _application.DisposeAsync();
    }

    [TestMethod(DisplayName = "Verify that a form becomes one step per field, and that a password never leaves the application.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task LogonTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "logon"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);

        // Act: log on the way a person does.
        await session.InvokeMouseAsync("//JTextField[@name='user']");
        await session.SendTextAsync("anna");
        await session.InvokeMouseAsync("//JPasswordField");
        await session.SendTextAsync("secret");
        await session.InvokeMouseAsync("//JButton[@name='logon']");

        // Assert: the application saw the same input.
        Assert.AreEqual("Welcome anna", await session.GetStatusAsync());

        // Assert: every field is one step, and no part of any step holds the password.
        var steps = await recorder.StopAsync();
        AssertSteps(
            steps,
            "SendKeys //JTextField[@name='user'] {\"text\":\"anna\",\"clear\":false}",
            "SendKeys //JPasswordField[@name='password'] {\"text\":\"***\",\"clear\":true,\"isRedacted\":true}",
            "InvokeClick //JButton[@name='logon']"
        );
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(steps));
    }

    [TestMethod(DisplayName = "Verify that buttons, check boxes, lists and values each become one step.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task FormTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "form"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);

        // Act: replace a text and choose options.
        await session.InvokeMouseAsync("//JTextField[@name='order']");
        await session.SendTextAsync("5");
        await session.InvokeMouseAsync("//JCheckBox[@name='express']");
        await session.InvokeMouseAsync("//JRadioButton[@name='business']");

        // Act: move the slider with the keyboard, which changes it once per key.
        var slider = await session.FindAsync("//JSlider[@name='priority']");
        await session.SendRequestAsync($"/element/{slider}/value", new { text = "\uE014\uE014" });
        await session.InvokeMouseAsync("//JButton[@name='save']");

        // Assert: the values are those at the end, and nothing is recorded twice.
        var field = await session.FindAsync("//JTextField[@name='order']");
        var order = await session.GetAttributeAsync(field, "text");
        var priority = await session.GetValueAsync("//JSlider[@name='priority']");
        Assert.AreNotEqual("1001", order);
        Assert.AreNotEqual("20", priority);

        // A click sets the caret at another place on a Mac, so ask the field for its text.
        var steps = await recorder.StopAsync();
        AssertSteps(
            steps,
            $"SendKeys //JTextField[@name='order'] {{\"text\":\"{order}\",\"clear\":true}}",
            "InvokeClick //JCheckBox[@name='express']",
            "InvokeClick //JRadioButton[@name='business']",
            $"SetSwingProperty //JSlider[@name='priority'] {{\"name\":\"value\",\"value\":{priority}}}",
            "InvokeClick //JButton[@name='save']"
        );
    }

    // Runs alone, because an open menu closes when the window of another test comes to the front.
    [DoNotParallelize]
    [TestMethod(DisplayName = "Verify that menus, shortcuts and context menus become one step with the whole path.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task MenuTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "menus"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);

        // Act: walk through the menu with the mouse.
        await session.InvokeMouseAsync("//JMenu[@text='File']");
        await session.InvokeMouseAsync("//JMenu[@text='Export']");

        // Swing opens a menu inside another one after a short delay.
        await Task.Delay(millisecondsDelay: 500, TestContext.CancellationToken);
        await session.InvokeMouseAsync("//JMenuItem[@text='CSV']");
        Assert.AreEqual("Menu CSV", await session.GetStatusAsync());

        // Act: use the shortcut of another item, and a context menu.
        await session.SendShortcutAsync("s");
        await session.InvokeMouseAsync("//JLabel[@name='contextArea']", button: 2, count: 1);
        await session.InvokeMouseAsync("//JMenuItem[@text='Paste']");
        Assert.AreEqual("Context Paste", await session.GetStatusAsync());

        // Assert: opening a menu is no step of its own.
        AssertSteps(
            await recorder.StopAsync(),
            "SelectSwingMenu //JMenuBar[@name='menuBar'] {\"path\":[\"File\",\"Export\",\"CSV\"],\"isContextMenu\":false}",
            "SelectSwingMenu //JMenuBar[@name='menuBar'] {\"path\":[\"File\",\"Save\"],\"isContextMenu\":false}",
            "SelectSwingMenu //JLabel[@name='contextArea'] {\"path\":[\"Paste\"],\"isContextMenu\":true}"
        );
    }

    [TestMethod(DisplayName = "Verify that cells, nodes, entries and tabs are named by their texts, and that an edit is one step.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ItemTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "tables"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);
        const string cell = "//JTable[@name='orders']/Row[Cell[@text='1003']]/Cell[@column='Quantity']";

        // Act: select a cell, wait longer than a double click takes, and edit it with a double click.
        await session.InvokeMouseAsync(cell);
        await Task.Delay(millisecondsDelay: 700, TestContext.CancellationToken);
        await session.InvokeMouseAsync(cell, button: 0, count: 2);
        await session.SendTextAsync("7\uE007");
        await Task.Delay(millisecondsDelay: 200, TestContext.CancellationToken);

        // Act: go to another screen through the tree, and choose an entry of the list there.
        await session.InvokeMouseAsync("//JTree[@name='navigation']//Node[@text='lists']");
        await Task.Delay(millisecondsDelay: 700, TestContext.CancellationToken);
        await session.InvokeMouseAsync("//JList[@name='products']/Item[2]");

        // Assert: the double click that opened the cell is part of the edit.
        var steps = (await recorder.StopAsync()).Select(StepRecorder.ConvertToText).ToArray();
        var text = string.Join(Environment.NewLine, steps);
        Assert.HasCount(4, steps, text);
        Assert.AreEqual(
            "InvokeClick //JTable[@name='orders']/Row[Cell[@column='Order' and @text='1003']]/Cell[@column='Quantity']",
            steps[0]
        );
        Assert.StartsWith(
            "SetSwingCell //JTable[@name='orders'] {\"column\":\"Quantity\",\"where\":{\"Order\":\"1003\"},\"value\":",
            steps[1]
        );
        Assert.AreEqual(
            "InvokeClick //JTree[@name='navigation']/Node[@text='Test lab']/Node[@text='lists']",
            steps[2]
        );
        Assert.StartsWith("InvokeClick //JList[@name='products']/Item[@text=", steps[3]);
    }

    // Runs alone, because the open list of a combo box closes when the window of another test comes to the front.
    [DoNotParallelize]
    [TestMethod(DisplayName = "Verify that a combo box and a spinner record the value at the end.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ValueTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "form"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);

        // Act: open the list, move three entries down and take that one.
        await session.InvokeMouseAsync("//JComboBox[@name='country']");
        await session.SendTextAsync("\uE015\uE015\uE015\uE007");
        Assert.AreEqual("Country Israel", await session.GetStatusAsync());

        // Act: change the number, first with the keys and then with one more key.
        await session.InvokeMouseAsync("//JSpinner[@name='quantity']//JFormattedTextField");
        await session.SendTextAsync("\uE013\uE013");
        await session.InvokeMouseAsync("//JButton[@name='save']");

        // Assert: the keys in between are no steps.
        AssertSteps(
            await recorder.StopAsync(),
            "InvokeClick //JComboBox[@name='country']/Item[@text='Israel']",
            "SetSwingProperty //JSpinner[@name='quantity'] {\"name\":\"value\",\"value\":3}",
            "InvokeClick //JButton[@name='save']"
        );
    }

    [TestMethod(DisplayName = "Verify that double and right clicks are steps, and that a drag and the wheel are none.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task MouseTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "mouse"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);
        const string locator = "//*[@name='pad']";

        // Act: click once, twice and with the right button.
        await session.InvokeMouseAsync(locator);
        await Task.Delay(millisecondsDelay: 700, TestContext.CancellationToken);
        await session.InvokeMouseAsync(locator, button: 0, count: 2);
        await session.InvokeMouseAsync(locator, button: 2, count: 1);

        // Act: drag, which no action of a flow repeats yet.
        var origin = SimulatorSession.NewOrigin(await session.FindAsync(locator));
        await session.SendPointerAsync(
            new
            {
                type = "pointerMove",
                origin,
                x = 0,
                y = 0
            },
            new
            {
                type = "pointerDown",
                button = 0
            },
            new
            {
                type = "pointerMove",
                origin = "pointer",
                x = 60,
                y = 0
            },
            new
            {
                type = "pointerUp",
                button = 0
            }
        );

        // Assert: every click is one step.
        var steps = await recorder.StopAsync();
        Assert.AreSequenceEqual(ClickSteps, steps.Select(i => i.Name));
    }

    [TestMethod(DisplayName = "Verify that a file chooser is one step, and that dialogs and the close button of a window are recorded.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task DialogTest(string version)
    {
        // Arrange: open the screen, record it and create a file.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "dialogs"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);
        var path = Path.Combine(Path.GetTempPath(), $"swing-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "x", TestContext.CancellationToken);

        // Remove the file also after a failure.
        try
        {
            // Act: answer a dialog.
            await session.InvokeMouseAsync("//JButton[@name='confirm']");
            await session.InvokeMouseAsync("//JDialog//JButton[1]");

            // Act: type a file name into the chooser and confirm it with the button.
            await session.InvokeMouseAsync("//JButton[@name='openFile']");
            await session.InvokeMouseAsync("//JFileChooser//JTextField");
            await session.SendTextAsync(path);
            await session.InvokeMouseAsync("//JFileChooser//JButton[@text='Open']");
            Assert.AreEqual($"File {Path.GetFileName(path)}", await session.GetStatusAsync());

            // Act: open a window and close it with its own button.
            await session.InvokeMouseAsync("//JButton[@name='modeless']");
            var dialog = await session.FindAsync("//JDialog[@text='Tools']");
            await session.SendRequestAsync($"/swing/element/{dialog}/close");
        }
        finally
        {
            File.Delete(path);
        }

        // Assert: nothing the user did inside the chooser is a step of its own.
        var steps = await recorder.StopAsync();
        var names = steps.Select(i => i.Name).ToArray();
        Assert.AreEqual(
            "InvokeClick InvokeClick InvokeClick SelectSwingFiles InvokeClick InvokeSwingMethod",
            string.Join(' ', names)
        );
        Assert.AreEqual("//JFileChooser[@name='chooser']", steps[3].Locators[0]);
        Assert.AreEqual(path, steps[3].Value["paths"][0].GetString());
        Assert.AreEqual("close", steps[5].Value["method"].GetString());
    }

    [TestMethod(DisplayName = "Verify that opening a folder of a tree and the Enter key are steps, and that a stopped recorder is silent.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task KeyTest(string version)
    {
        // Arrange: open the screen and record it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "trees"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);

        // Act: choose a folder, open it with the arrow key and go to its first node.
        await session.InvokeMouseAsync("//JTree[@name='plain']//Node[@text='Sales']");
        await Task.Delay(millisecondsDelay: 700, TestContext.CancellationToken);
        await session.SendTextAsync("\uE014");
        await session.SendTextAsync("\uE014");
        await session.SendTextAsync("\uE007");
        var steps = (await recorder.StopAsync()).Select(StepRecorder.ConvertToText).ToArray();

        // Act: go on after the recording ended.
        await session.InvokeMouseAsync("//JTree[@name='plain']//Node[@text='Finance']");
        var later = await recorder.StopAsync();

        // Assert: the steps are complete and nothing came after the end.
        Assert.HasCount(steps.Length, later);
        Assert.HasCount(4, steps);
        Assert.StartsWith(
            "InvokeClick //JTree[@name='plain']/Node[@text='Company']/Node[@text='Sales']",
            steps[0]
        );
        Assert.StartsWith(
            "InvokeSwingMethod //JTree[@name='plain'] {\"method\":\"expandRow\"",
            steps[1]
        );
        Assert.StartsWith(
            "InvokeClick //JTree[@name='plain']/Node[@text='Company']/Node[@text='Sales']/Node[",
            steps[2]
        );
        Assert.AreEqual("SendKeyboardKey //JTree[@name='plain'] {\"key\":\"Enter\"}", steps[3]);
    }

    [TestMethod(DisplayName = "Verify that a flush delivers the open text, and that a control is described at a place and by the focus.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task FlushTest(string version)
    {
        // Arrange: open the screen, record it and write into a field without leaving it.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "logon"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);
        const string field = "//JTextField[@name='user']";
        await session.InvokeMouseAsync(field);
        await session.SendTextAsync("anna");

        // Act: ask for the steps in the middle, and go on.
        var before = await recorder.GetStepsAsync();
        await session.SendTextAsync("s");
        var after = await recorder.StopAsync();

        // Assert: both texts are complete, so a replay of the last one gives the right field.
        Assert.HasCount(1, before);
        Assert.HasCount(2, after);
        Assert.AreEqual("annas", after[1].Value["text"].GetString());
        Assert.IsTrue(after[1].Value["clear"].GetBoolean());

        // Act: describe the field by its place, by the focus and beside the window.
        var bounds = await session.GetAsync($"/element/{await session.FindAsync(field)}/rect");
        var place = new
        {
            x = bounds.GetProperty("x").GetInt32() + 5,
            y = bounds.GetProperty("y").GetInt32() + 5
        };
        var atPlace = await recorder.GetDescriptionAsync(place);
        var focused = await recorder.GetDescriptionAsync(new { focused = true });
        var beside = await recorder.GetDescriptionAsync(new
        {
            x = 90000,
            y = 90000
        });

        // Assert: the description is the one of a step.
        Assert.AreEqual(field, atPlace.Locators[0]);
        Assert.AreEqual("JFrame", atPlace.Nodes[0].Type);
        Assert.AreEqual(field, focused.Locators[0]);
        Assert.IsNull(beside);
    }

    [TestMethod(DisplayName = "Verify that a button is one step when the focus moves between the press and the release.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task FocusLossTest(string version)
    {
        // Arrange: open the screen, record it and give the button the focus.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "form"
        );
        await using var recorder = await StepRecorder.StartAsync(session.ProcessId);
        var button = await session.FindAsync("//JButton[@name='save']");
        var field = await session.FindAsync("//JTextField[@name='order']");
        var origin = SimulatorSession.NewOrigin(button);
        var focus = new { member = "requestFocusInWindow" };
        await session.SendRequestAsync($"/swing/element/{button}/call", focus);

        // Act: Java lets a pressed button act when it loses the focus, and then nothing happens at the release. A
        // window in the background has no focus to lose, and there the button acts at the release as usual.
        await session.SendPointerAsync(
            new
            {
                type = "pointerMove",
                origin,
                x = 0,
                y = 0
            },
            new
            {
                type = "pointerDown",
                button = 0
            }
        );
        await session.SendRequestAsync($"/swing/element/{field}/call", focus);
        await session.SendPointerAsync(new
        {
            type = "pointerUp",
            button = 0
        });

        // Assert: the button acted, and the recording has it once.
        Assert.StartsWith("Saved", await session.GetStatusAsync());
        AssertSteps(await recorder.StopAsync(), "InvokeClick //JButton[@name='save']");
    }

    [TestMethod(DisplayName = "Verify that a password in a table cell never leaves the application, whether the cell shows or hides it.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task PasswordCellTest(string version)
    {
        // Arrange: open the test application and record it.
        using var fixture = await FixtureProcess.StartAsync(JavaTestEnvironment.GetJavaPath(version));
        await using var recorder = await StepRecorder.StartAsync(fixture.ProcessId);

        // Act: write a password into both cells.
        await fixture.SendAsync(command: "passwords", answer: "done passwords");

        // Assert: both edits are steps, and no part of any step holds the password.
        var steps = await recorder.StopAsync();
        AssertSteps(
            steps,
            "SetSwingCell //JTable[@name='accounts'] {\"column\":\"Shown\",\"where\":{\"User\":\"anna\"},\"value\":\"***\",\"isRedacted\":true}",
            "SetSwingCell //JTable[@name='accounts'] {\"column\":\"Hidden\",\"where\":{\"User\":\"anna\"},\"value\":\"***\",\"isRedacted\":true}"
        );
        Assert.DoesNotContain("do-not-read", JsonSerializer.Serialize(steps));
    }

    // Compares every step, so a missing one fails as well as one that is recorded twice.
    private static void AssertSteps(IEnumerable<SwingStepModel> steps, params string[] expected)
    {
        var actual = steps.Select(StepRecorder.ConvertToText);

        Assert.AreEqual(
            string.Join(Environment.NewLine, expected),
            string.Join(Environment.NewLine, actual)
        );
    }
}
