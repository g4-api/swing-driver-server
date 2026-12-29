using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Xml.XPath;

using Microsoft.AspNetCore.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Extensions;
using Swing.DriverServer.Models;
using Swing.DriverServer.UnitTests.Support;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingLive")]
public class SwingSimulatorTests
{
    // The variable that allows a test to move the real mouse.
    private const string RealInputVariable = "SWING_DRIVER_REAL_INPUT";

    // The server of all tests, on a free port. Each test has its own session.
    private static WebApplication _application;

    // Calls the server.
    private static HttpClient _client;

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    // Presses the left button.
    private static object Press => new { type = "pointerDown" };

    // Releases the left button.
    private static object Release => new { type = "pointerUp" };

    // Lets a source do nothing for one tick.
    private static object Rest => new { type = "pause" };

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

    [TestMethod(DisplayName = "Verify that Enter in a field works without the focus, and that the navigation opens a screen.")]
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
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "logon"
        );

        // Act: log on with the Enter key.
        await session.SendRequestAsync(
            $"/element/{await session.FindAsync("//JTextField[@name='user']")}/value",
            new { text = "anna" }
        );

        // Act: type the password and press Enter.
        var password = await session.FindAsync("//JPasswordField");
        await session.SendRequestAsync($"/element/{password}/value", new { text = "secret\uE007" });

        // Assert: the application accepted the key.
        Assert.AreEqual("Welcome anna", await session.GetStatusAsync());

        // Act: open another screen through the tree.
        await session.InvokeClickAsync("//JTree[@name='navigation']//Node[@text='mouse']");

        // Assert: the screen is open.
        Assert.AreEqual("Opened mouse", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that cells are found, read, edited and clicked, also after sorting and outside the visible part.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task TableTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "tables"
        );

        // Arrange: find a cell that is scrolled away.
        var table = $"/swing/element/{await session.FindAsync("//JTable[@name='orders']")}";
        var cell = await session.GetElementAsync(
            $"{table}/cell",
            new
            {
                row = 55,
                column = "Quantity"
            }
        );

        // Act: replace its number.
        await session.SendRequestAsync($"/element/{cell}/click");
        Assert.AreEqual("Selected 1056, 1 rows", await session.GetStatusAsync());
        await session.SendRequestAsync($"/element/{cell}/clear");
        await session.SendRequestAsync($"/element/{cell}/value", new { text = "77" });

        // Assert: the table has the new number, and refuses a text and a read-only cell.
        Assert.AreEqual("77", await session.GetTextAsync(cell));
        var invalid = await session.GetErrorAsync($"/element/{cell}/value", new { text = "x" });
        Assert.AreEqual(WebDriverErrorCodes.ElementNotInteractable, invalid.Error);
        var locked = await session.GetElementAsync(
            $"{table}/cell",
            new
            {
                row = 0,
                column = 0
            }
        );
        var refused = await session.GetErrorAsync(
            $"/element/{locked}/value",
            new { text = "x" }
        );
        Assert.AreEqual(WebDriverErrorCodes.ElementNotInteractable, refused.Error);

        // Act: sort by a click on the header, so the row moves to the end.
        await session.InvokeClickAsync("//JTableHeader/Column[@text='Quantity']");

        // Assert: the reference still names the same record.
        Assert.AreEqual("77", await session.GetTextAsync(cell));
        Assert.EndsWith("/Row[59]/Cell[2]", await session.GetAttributeAsync(cell, "id"));

        // Act: click a check box that is found by the text of its row.
        var where = new Dictionary<string, string> { ["Order"] = "1003" };
        var paid = await session.GetElementAsync(
            $"{table}/cell",
            new
            {
                where,
                column = "Paid"
            }
        );
        await session.SendRequestAsync($"/element/{paid}/click");

        // Assert: the box changed.
        Assert.AreEqual("false", await session.GetTextAsync(paid));
    }

    [TestMethod(DisplayName = "Verify that a large table lists its visible rows only and still reaches every cell.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task TableLimitTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "tables"
        );

        // Act: read the rows of the large table, and one cell at its end.
        var large = await session.FindAsync("//JTable[@name='large']");
        var rows = await session.SendRequestAsync(
            $"/element/{large}/elements",
            new LocatorModel
            {
                Using = "tag name",
                Value = "Row"
            }
        );
        var last = await session.GetElementAsync(
            $"/swing/element/{large}/cell",
            new
            {
                row = 99999,
                column = 2
            }
        );

        // Assert: the list is short and says so, and the last cell is there.
        var rowCount = rows.GetArrayLength();
        Assert.IsInRange(1, 50, rowCount);
        Assert.AreEqual("true", await session.GetAttributeAsync(large, "partial"));
        Assert.AreEqual("100000", await session.GetAttributeAsync(large, "rowCount"));
        Assert.AreEqual("99999-2", await session.GetTextAsync(last));

        // Assert: a row behind the end is missing.
        var missing = await session.GetErrorAsync(
            $"/swing/element/{large}/cell",
            new { row = 100000 }
        );
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, missing.Error);
    }

    [TestMethod(DisplayName = "Verify that a node is found by its path, also when it loads late, and that a missing one is named.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task TreeTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "trees"
        );

        // Act: open a folder that loads its files after 600 ms, and click a file.
        var lazy = $"/swing/element/{await session.FindAsync("//JTree[@name='lazy']")}/node";
        string[] path =
        [
            "Folder 2",
            "File 3"
        ];

        // Act: open a folder that loads late, and click the file.
        var file = await session.GetElementAsync(lazy, new { path });
        await session.SendRequestAsync($"/element/{file}/click");

        // Assert: the right node is selected.
        Assert.AreEqual("Node File 3", await session.GetStatusAsync());

        // Act: ask for a file that does not exist.
        string[] wrongPath =
        [
            "Folder 2",
            "File 9"
        ];

        // Act: ask for a file that does not exist.
        var missing = await session.GetErrorAsync(
            lazy,
            new
            {
                path = wrongPath,
                timeout = 100
            }
        );

        // Assert: the message names the part that is missing.
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, missing.Error);
        Assert.Contains("'File 9' at position 2", missing.Message);

        // Act: open and close a folder.
        var sales = await session.FindAsync("//Node[@text='Sales']");
        await session.SendRequestAsync($"/swing/element/{sales}/expand");
        var isOpen = await session.GetAttributeAsync(sales, "expanded");
        await session.SendRequestAsync($"/swing/element/{sales}/collapse");

        // Assert: the tree followed.
        Assert.AreEqual("true", isOpen);
        Assert.AreEqual("false", await session.GetAttributeAsync(sales, "expanded"));
    }

    [TestMethod(DisplayName = "Verify that menu items are chosen by path and by element, and that a dialog does not block the request.")]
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
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "form"
        );

        // Act: choose a nested item, one that is added when its menu opens, and one as an element.
        string[] nested =
        [
            "File",
            "Export",
            "PDF"
        ];

        // Act: choose a nested item.
        await session.SendRequestAsync("/swing/menu", new { path = nested });
        Assert.AreEqual("Menu PDF", await session.GetStatusAsync());
        string[] late =
        [
            "Recent",
            "Order 1002"
        ];

        // Act: choose an item that exists only after its menu opened.
        await session.SendRequestAsync("/swing/menu", new { path = late });
        Assert.AreEqual("Menu Order 1002", await session.GetStatusAsync());

        // Act: click an item directly.
        await session.InvokeClickAsync("//JMenuItem[@text='CSV']");
        Assert.AreEqual("Menu CSV", await session.GetStatusAsync());

        // Assert: a disabled and a missing item name their reason.
        string[] disabled =
        [
            "File",
            "Locked"
        ];

        // Act: choose a disabled item.
        var refused = await session.GetErrorAsync("/swing/menu", new { path = disabled });
        Assert.AreEqual(WebDriverErrorCodes.ElementNotInteractable, refused.Error);
        string[] unknown =
        [
            "File",
            "Export",
            "XML"
        ];

        // Act: choose an item that does not exist.
        var missing = await session.GetErrorAsync(
            "/swing/menu",
            new
            {
                path = unknown,
                timeout = 100
            }
        );
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, missing.Error);

        // Act: open a modal dialog from the menu and close it.
        string[] about =
        [
            "Help",
            "About"
        ];

        // Act: open the dialog of the menu and close it.
        await session.SendRequestAsync("/swing/menu", new { path = about });
        await session.InvokeClickAsync("//JDialog//JButton[@text='OK']");

        // Assert: the application went on.
        Assert.AreEqual("About closed", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that one request opens a context menu and chooses a nested item.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ContextMenuTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "menus"
        );

        // Act: choose an item of the menu, and one of its submenu.
        var area = $"/swing/element/{await session.FindAsync("//JLabel[@name='contextArea']")}/contextmenu";
        string[] paste = ["Paste"];
        await session.SendRequestAsync(area, new { path = paste });
        var first = await session.GetStatusAsync();
        string[] rename =
        [
            "More",
            "Rename"
        ];
        await session.SendRequestAsync(area, new { path = rename });

        // Assert: both arrived.
        Assert.AreEqual("Context Paste", first);
        Assert.AreEqual("Context Rename", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify entries of a combo box, allowed members, a failing listener, a spinner and the element at a point.")]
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
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "form"
        );

        // Act: choose an entry of the closed combo box.
        await session.InvokeClickAsync("//JComboBox[@name='country']/Item[@text='Israel']");
        Assert.AreEqual("Country Israel", await session.GetStatusAsync());

        // Act: let the application fail in its own listener.
        await session.InvokeClickAsync("//JButton[@text='Fail']");
        Assert.AreEqual("Failed", await session.GetStatusAsync());

        // Act: write an allowed property, and try members that are not allowed.
        var slider = $"/swing/element/{await session.FindAsync("//JSlider")}";
        var change = new
        {
            name = "value",
            value = 70
        };

        // Act: write a property and read it back.
        await session.SendRequestAsync($"{slider}/property", change);
        Assert.AreEqual("Priority 70", await session.GetStatusAsync());
        var value = await session.SendRequestAsync($"{slider}/property", new { name = "value" });
        Assert.AreEqual(70, value.GetInt32());

        // Act: use a method and a property that are not allowed.
        var call = await session.GetErrorAsync($"{slider}/call", new { member = "updateUI" });
        Assert.AreEqual(WebDriverErrorCodes.UnsupportedOperation, call.Error);
        var property = await session.GetErrorAsync(
            $"{slider}/property",
            new { name = "parent" }
        );
        Assert.AreEqual(WebDriverErrorCodes.UnsupportedOperation, property.Error);

        // Act: type a number into the spinner.
        var spinner = await session.FindAsync("//JSpinner");
        await session.SendRequestAsync($"/element/{spinner}/clear");
        await session.SendRequestAsync($"/element/{spinner}/value", new { text = "12\uE007" });
        Assert.AreEqual("12", await session.GetAttributeAsync(spinner, "value"));

        // Assert: the main screen comes first and has a size.
        var screen = (await session.GetAsync("/swing/screens")).EnumerateArray().First();
        Assert.IsGreaterThan(0, screen.GetProperty("width").GetInt32());
        Assert.IsGreaterThan(0, screen.GetProperty("height").GetInt32());

        // Assert: a point inside a field finds the field, and one beside the window finds nothing.
        var order = await session.FindAsync("//JTextField[@name='order']");
        var rectangle = await session.GetAsync($"/element/{order}/rect");
        var point = new SwingPointModel
        {
            X = rectangle.GetProperty("x").GetInt32() + 5,
            Y = rectangle.GetProperty("y").GetInt32() + 5
        };
        Assert.AreEqual(order, await session.GetElementAsync("/swing/element/at", point));

        // Act: ask for a place outside the window.
        var nothing = await session.GetErrorAsync(
            "/swing/element/at",
            new
            {
                x = 9999,
                y = 9999
            }
        );
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, nothing.Error);
    }

    [TestMethod(DisplayName = "Verify that tabs open, that a disabled tab refuses, and that only the open page is found.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task TabTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "tabs"
        );

        // Act: open a tab, and one inside another.
        await session.InvokeClickAsync("//Tab[@text='History']");
        Assert.AreEqual("Tab History", await session.GetStatusAsync());
        Assert.AreEqual(
            "History note",
            await session.GetTextAsync(await session.FindAsync("//JTextField[@name='note']"))
        );
        var tabs = await session.FindAsync("//JTabbedPane[@name='mainTabs']");
        var address = await session.GetElementAsync(
            $"/swing/element/{tabs}/item",
            new { text = "Address" }
        );

        // Act: open the tab and the one inside it.
        await session.SendRequestAsync($"/element/{address}/click");
        await session.InvokeClickAsync("//Tab[@text='City']");

        // Assert: the inner page is open, and the disabled tab stays closed.
        Assert.AreEqual(
            "Berlin",
            await session.GetTextAsync(await session.FindAsync("//JTextField[@name='addressCity']"))
        );

        // Act: click the disabled tab.
        var locked = await session.FindAsync("//Tab[@text='Locked']");
        var refused = await session.GetErrorAsync($"/element/{locked}/click", new { });
        Assert.AreEqual(WebDriverErrorCodes.ElementNotInteractable, refused.Error);
    }

    [TestMethod(DisplayName = "Verify that entries are found by the text on the screen, also far down, and selected together.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ListTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "lists"
        );

        // Act: click an entry whose text comes from its renderer, and one that is not listed.
        await session.InvokeClickAsync("//Item[@text='Product 40']");
        Assert.AreEqual("Products [40]", await session.GetStatusAsync());
        var entries = await session.FindAsync("//JList[@name='entries']");
        var entry = await session.GetElementAsync(
            $"/swing/element/{entries}/item",
            new { text = "Entry 4321" }
        );

        // Act: click the entry.
        await session.SendRequestAsync($"/element/{entry}/click");
        Assert.AreEqual("Entries [Entry 4321]", await session.GetStatusAsync());

        // Act: click two entries while the key for a second selection is held. That is the command key on a Mac.
        var modifier = OperatingSystem.IsMacOS()
            ? "\uE03D"
            : "\uE009";
        var second = SimulatorSession.NewOrigin(await session.FindAsync("//Item[@text='Product 4']"));
        await session.InvokeClickAsync("//Item[@text='Product 2']");
        object[] keys =
        [
            new
            {
                type = "keyDown",
                value = modifier
            },
            Rest,
            Rest,
            Rest,
            new
            {
                type = "keyUp",
                value = modifier
            }
        ];
        object[] pointer =
        [
            Rest,
            new
            {
                type = "pointerMove",
                origin = second
            },
            Press,
            Release
        ];
        object[] actions =
        [
            new
            {
                type = "key",
                id = "keyboard",
                actions = keys
            },
            new
            {
                type = "pointer",
                id = "mouse",
                actions = pointer
            }
        ];

        // Act: play both sources together.
        await session.SendRequestAsync("/actions", new { actions });

        // Assert: both are selected.
        Assert.AreEqual("Products [2, 4]", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that an internal frame is maximized, restored, operated and closed.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task InternalFrameTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "frames"
        );

        // Act: work with the frame behind the other one.
        const string locator = "//JInternalFrame[@text='Document 1']";
        var frame = await session.FindAsync(locator);
        await session.SendRequestAsync($"/swing/element/{frame}/activate");
        await session.SendRequestAsync($"/swing/element/{frame}/maximize");
        var large = (await session.GetAsync($"/element/{frame}/rect")).GetProperty("width").GetInt32();
        await session.SendRequestAsync($"/swing/element/{frame}/restore");
        var normal = (await session.GetAsync($"/element/{frame}/rect")).GetProperty("width").GetInt32();

        // Act: press its button and close it.
        await session.InvokeClickAsync($"{locator}//JButton[@text='Print']");
        var printed = await session.GetStatusAsync();
        await session.SendRequestAsync($"/swing/element/{frame}/close");

        // Assert: every step had its effect.
        Assert.IsGreaterThan(normal, large);
        Assert.AreEqual("Printed Document 1", printed);
        Assert.AreEqual("Closed Document 1", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that files are chosen by path, one or several, and that a missing file is refused.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task FileChooserTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "dialogs"
        );

        // Arrange: use two files that exist on every machine that runs this test.
        var first = typeof(SwingSimulatorTests).Assembly.Location;
        var second = typeof(SwingOptionsModel).Assembly.Location;
        string[] one = [first];
        string[] two =
        [
            first,
            second
        ];
        string[] none = [first + ".missing"];

        // Act: choose one file, after one that does not exist.
        await session.InvokeClickAsync("//JButton[@text='Open file']");
        var chooser = $"/swing/element/{await session.FindAsync("//JFileChooser")}/files";
        var missing = await session.GetErrorAsync(chooser, new { paths = none });
        await session.SendRequestAsync(chooser, new { paths = one });
        var single = await session.GetStatusAsync();

        // Act: choose two files.
        await session.InvokeClickAsync("//JButton[@text='Open files']");
        chooser = $"/swing/element/{await session.FindAsync("//JFileChooser")}/files";
        await session.SendRequestAsync(chooser, new { paths = two });

        // Assert: the application got the files.
        Assert.AreEqual(WebDriverErrorCodes.InvalidArgument, missing.Error);
        Assert.AreEqual($"File {Path.GetFileName(first)}", single);
        Assert.AreEqual(
            $"Files [{Path.GetFileName(first)}, {Path.GetFileName(second)}]",
            await session.GetStatusAsync()
        );
    }

    // Runs alone: Java gives the focus back to the previous field when another application takes it during the test.
    [DoNotParallelize]
    [TestMethod(DisplayName = "Verify a double click, a right click, a drag, the wheel and keys, and that a wrong action sends nothing.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task PointerTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "mouse"
        );

        // Arrange: move to the pad before every action.
        var pad = SimulatorSession.NewOrigin(await session.FindAsync("//JLabel[@name='pad']"));
        var move = new
        {
            type = "pointerMove",
            origin = pad
        };

        // Act: use the buttons.
        await session.SendPointerAsync(move, Press, Release, Press, Release);
        Assert.AreEqual("Button 1 clicks 2", await session.GetStatusAsync());
        await session.SendPointerAsync(
            move,
            new
            {
                type = "pointerDown",
                button = 2
            },
            new
            {
                type = "pointerUp",
                button = 2
            }
        );
        Assert.AreEqual("Button 3 clicks 1", await session.GetStatusAsync());
        await session.SendPointerAsync(
            move,
            Press,
            new
            {
                type = "pointerMove",
                x = 40,
                y = 20,
                origin = "pointer"
            },
            Release
        );
        Assert.AreEqual("Dragged 40,20", await session.GetStatusAsync());

        // Act: turn the wheel by three notches.
        object[] scroll = [new
        {
            type = "scroll",
            deltaY = 300,
            origin = pad
        }];
        object[] wheel = [new
        {
            type = "wheel",
            id = "wheel",
            actions = scroll
        }];

        // Act: turn the wheel.
        await session.SendRequestAsync("/actions", new { actions = wheel });
        Assert.AreEqual("Wheel 3", await session.GetStatusAsync());

        // Act: end a valid request with a button that does not exist.
        object[] steps =
        [
            move,
            Press,
            Release,
            new
            {
                type = "pointerDown",
                button = 7
            }
        ];
        object[] wrong = [new
        {
            type = "pointer",
            id = "mouse",
            actions = steps
        }];
        var refused = await session.GetErrorAsync("/actions", new { actions = wrong });

        // Assert: nothing was sent.
        Assert.AreEqual(WebDriverErrorCodes.UnsupportedOperation, refused.Error);
        Assert.AreEqual("Wheel 3", await session.GetStatusAsync());

        // Act: select all in a field and type over it.
        var field = await session.FindAsync("//JTextField[@name='keys']");
        await session.SendPointerAsync(
            new
            {
                type = "pointerMove",
                origin = SimulatorSession.NewOrigin(field)
            },
            Press,
            Release
        );
        object[] chord =
        [
            new
            {
                type = "keyDown",
                value = "\uE009"
            },
            new
            {
                type = "keyDown",
                value = "a"
            },
            new
            {
                type = "keyUp",
                value = "a"
            },
            new
            {
                type = "keyUp",
                value = "\uE009"
            },
            new
            {
                type = "keyDown",
                value = "Z"
            },
            new
            {
                type = "keyUp",
                value = "Z"
            }
        ];
        object[] keyboard = [new
        {
            type = "key",
            id = "keyboard",
            actions = chord
        }];

        // Act: press the keys.
        await session.SendRequestAsync("/actions", new { actions = keyboard });

        // Assert: the new text replaced the old one.
        Assert.AreEqual("Z", await session.GetTextAsync(field));
    }

    [TestMethod(DisplayName = "Verify a busy application, an unexpected dialog, repeated texts and controls that are late or hidden.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task ChallengeTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "challenge"
        );

        // Assert: the late button is not there yet.
        var early = await session.GetErrorAsync(
            "/element",
            new LocatorModel
            {
                Using = "xpath",
                Value = "//JButton[@text='Delayed']"
            }
        );
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, early.Error);

        // Act: block the event thread. The driver waits for it.
        await session.InvokeClickAsync("//JButton[@text='Busy']");
        Assert.AreEqual("Work done", await session.GetStatusAsync());

        // Act: post twice, which opens a question the second time.
        await session.InvokeClickAsync("//JButton[@text='Post']");
        await session.InvokeClickAsync("//JButton[@text='Post']");
        var post = await session.FindAsync("//JButton[@text='Post']");
        var blocked = await session.GetErrorAsync($"/element/{post}/click", new { });
        await session.InvokeClickAsync("//JDialog//JButton[@text='Yes']");

        // Assert: the error named the dialog, and the answer arrived.
        Assert.Contains("'Unexpected'", blocked.Message);
        Assert.AreEqual("Posted 2", await session.GetStatusAsync());

        // Act: tell two equal buttons apart, reach one that is scrolled away, and read a field without a name.
        await session.InvokeClickAsync("(//JButton[@text='Select'])[2]");
        Assert.AreEqual("Second selected", await session.GetStatusAsync());
        await session.InvokeClickAsync("//JButton[@text='Bottom']");
        Assert.AreEqual("Bottom pressed", await session.GetStatusAsync());
        Assert.AreEqual(
            "two",
            await session.GetTextAsync(await session.FindAsync("//JTextField[@text='two']"))
        );

        // Act: wait for the late button.
        await Task.Delay(millisecondsDelay: 2000, TestContext.CancellationToken);
        await session.InvokeClickAsync("//JButton[@text='Delayed']");
        Assert.AreEqual("Delayed pressed", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that XPath 1.0 locators find on every screen what an XPath 1.0 engine finds.")]
    #region *** Data Set ***
    [DataRow("dialogs")]
    [DataRow("form")]
    [DataRow("frames")]
    [DataRow("lists")]
    [DataRow("menus")]
    [DataRow("tables")]
    [DataRow("tabs")]
    [DataRow("trees")]
    #endregion
    public async Task XpathCompatibilityTest(string screen)
    {
        // Arrange: open the screen and read its document.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version: "25-x64",
            screen
        );

        // Arrange: read the document that the old engine searches.
        var source = await session.GetAsync("/source");
        var document = XDocument.Parse(source.GetString());
        string[] expressions =
        [
            "//JButton",
            "//JButton[last()]",
            "(//JLabel)[3]",
            "//*[@name]",
            "//*[contains(@text,'a')]",
            "//*[@enabled='true'][2]",
            "//*[@width>200]",
            "//*[@index=1]",
            "//*[self::Cell or self::Node or self::Item or self::Tab]",
            "//Row[2]/Cell[position()<3]",
            "//Item/parent::*",
            "//JButton/ancestor::JPanel[1]",
            "//JLabel/following-sibling::*[1]"
        ];

        // Compare every locator on the same screen.
        foreach (var expression in expressions)
        {
            // Act: search with the driver.
            var elements = await session.SendRequestAsync(
                "/elements",
                new LocatorModel
                {
                    Using = "xpath",
                    Value = expression
                }
            );

            // Assert: the number of matches is equal, and so are the paths of the first and the last one.
            var expected = document
                .XPathSelectElements(expression)
                .Select(i => (string)i.Attribute("id"))
                .ToArray();
            Assert.AreEqual(
                expected.Length,
                elements.GetArrayLength(),
                expression
            );

            int[] indexes = expected.Length == 0
                ? []
                :
                [
                    0,
                    expected.Length - 1
                ];

            // Compare the first and the last match, because every other one lies between them.
            foreach (var index in indexes)
            {
                var reference = elements[index].EnumerateObject().Single().Value.GetString();
                var path = await session.GetAttributeAsync(reference, "id");
                Assert.AreEqual(
                    expected[index],
                    path,
                    expression
                );
            }
        }
    }

    [TestMethod(DisplayName = "Verify XPath 3.1 functions, steps out of an element and the reason of a wrong locator.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task XpathModernTest(string version)
    {
        // Arrange: open the screen.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version,
            screen: "tables"
        );

        // Act: find a cell with a pattern, and its row and neighbor from the cell.
        var cell = await session.FindAsync("(//Cell[matches(@text, '^\\d+$')])[1]");
        var row = await session.GetElementAsync($"/element/{cell}/element", NewXpath(".."));
        var neighbor = await session.GetElementAsync(
            $"/element/{cell}/element",
            NewXpath("following-sibling::Cell[1]")
        );

        // Assert: both are what the document shows.
        Assert.AreEqual("Row", await session.GetAttributeAsync(row, "type"));
        Assert.AreEqual("Cell", await session.GetAttributeAsync(neighbor, "type"));
        Assert.AreNotEqual(cell, neighbor);

        // Act: send a locator with a mistake.
        var error = await session.GetErrorAsync("/elements", NewXpath("//Cell["));

        // Assert: the person reads the cause.
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, error.Error);
        Assert.Contains("Reason: ", error.Message);

        // Creates the body of a request.
        static LocatorModel NewXpath(string expression)
        {
            return new LocatorModel
            {
                Using = "xpath",
                Value = expression
            };
        }
    }

    [TestMethod(DisplayName = "Verify that tables, menus and file choosers work with every look and feel.")]
    #region *** Data Set ***
    [DataRow("metal")]
    [DataRow("nimbus")]
    [DataRow("motif")]
    [DataRow("system")]
    #endregion
    public async Task LookTest(string look)
    {
        // Arrange: open the dialogs with another look.
        await using var session = await SimulatorSession.StartAsync(
            _client,
            version: "8-x64",
            screen: "dialogs",
            look,
            isRealInput: false
        );
        string[] paths = [typeof(SwingSimulatorTests).Assembly.Location];
        string[] menu =
        [
            "File",
            "Export",
            "PDF"
        ];

        // Act: choose a file, a menu item and a cell.
        await session.InvokeClickAsync("//JButton[@text='Open file']");
        var chooser = await session.FindAsync("//JFileChooser");
        await session.SendRequestAsync($"/swing/element/{chooser}/files", new { paths });
        var file = await session.GetStatusAsync();
        await session.SendRequestAsync("/swing/menu", new { path = menu });
        var item = await session.GetStatusAsync();
        await session.InvokeClickAsync("//JTree[@name='navigation']//Node[@text='tables']");
        await session.InvokeClickAsync("//JTable[@name='orders']/Row[2]/Cell[1]");

        // Assert: all of them arrived.
        Assert.AreEqual($"File {Path.GetFileName(paths[0])}", file);
        Assert.AreEqual("Menu PDF", item);
        Assert.AreEqual("Selected 1002, 1 rows", await session.GetStatusAsync());
    }

    [TestMethod(DisplayName = "Verify that a session that asks for it clicks with the real mouse.")]
    public async Task RealInputTest()
    {
        // Arrange: only run when the person at the computer allows it, because the pointer moves.
        if (Environment.GetEnvironmentVariable(RealInputVariable) != "true")
        {
            Assert.Inconclusive($"Set {RealInputVariable} to true to let this test move the mouse.");
        }

        await using var session = await SimulatorSession.StartAsync(
            _client,
            version: "25-x64",
            screen: "mouse",
            look: "g4",
            isRealInput: true
        );
        var pad = SimulatorSession.NewOrigin(await session.FindAsync("//JLabel[@name='pad']"));

        // Act: click once.
        var move = new
        {
            type = "pointerMove",
            origin = pad
        };
        await session.SendPointerAsync(move, Press, Release);

        // Assert: the click arrived.
        Assert.AreEqual("Button 1 clicks 1", await session.GetStatusAsync());

        // Assert: the application knows the control under the mouse, as the inspector asks for it.
        var pointed = await session.GetAsync("/swing/element/pointer");
        var actual = pointed.Deserialize<Dictionary<string, string>>();
        Assert.AreEqual(pad.Values.Single(), actual.Values.Single());
    }
}
