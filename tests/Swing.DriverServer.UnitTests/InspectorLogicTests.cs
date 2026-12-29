using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Xml.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Inspector.ViewModels;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class InspectorLogicTests
{
    /// <summary>
    /// Gets or sets the context that names the folder of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod]
    #region *** Data Set ***
    [DataRow(
        "JButton",
        false,
        false,
        "Click",
        DisplayName = "Verify that a button can be clicked."
    )]
    [DataRow(
        "JTextField",
        true,
        false,
        "Click,Type text,Clear",
        DisplayName = "Verify that a field takes text."
    )]
    [DataRow(
        "JTextField",
        false,
        false,
        "Click",
        DisplayName = "Verify that a read-only field takes no text."
    )]
    [DataRow(
        "JComboBox",
        false,
        false,
        "Click,Select entry",
        DisplayName = "Verify that a combo box has entries."
    )]
    [DataRow(
        "Node",
        false,
        false,
        "Click,Expand,Collapse",
        DisplayName = "Verify that a node opens and closes."
    )]
    [DataRow("JFrame", false, true, "", DisplayName = "Verify that a window cannot be clicked.")]
    #endregion
    public void GetActionsTest(string type, bool isEditable, bool isWindow, string expected)
    {
        // Act: list the actions.
        var actions = ActionCatalog.GetActions(type, isEditable, isWindow);

        // Assert: the buttons are the ones for this control.
        Assert.AreEqual(expected, string.Join(',', actions.Select(i => i.Label)));
    }

    [TestMethod]
    #region *** Data Set ***
    [DataRow("Save", "'Save'", DisplayName = "Verify that a plain text gets single quotes.")]
    [DataRow(
        "Don't",
        "\"Don't\"",
        DisplayName = "Verify that a text with a single quote gets double quotes."
    )]
    [DataRow(
        "a'b\"c",
        "concat('a', \"'\", 'b\"c')",
        DisplayName = "Verify that both quotes are joined."
    )]
    #endregion
    public void ConvertToXpathLiteralTest(string value, string expected)
    {
        // Act and assert: the literal has the form that XPath 1.0 accepts.
        Assert.AreEqual(expected, LocatorCandidates.ConvertToXpathLiteral(value));
    }

    [TestMethod(DisplayName = "Verify that the stable locators come first and the path comes last.")]
    public void NewCandidatesTest()
    {
        // Arrange: a named button, and a cell in a named table.
        const string source = """
            <Application>
                <JFrame id="/JFrame[0]" text="Orders">
                    <JButton id="/JFrame[0]/JButton[0]" name="save" text="Save" />
                    <JTable id="/JFrame[0]/JTable[0]" name="orders">
                        <Row id="/JFrame[0]/JTable[0]/Row[0]">
                            <Cell id="/JFrame[0]/JTable[0]/Row[0]/Cell[1]" column="Paid" text="yes" />
                        </Row>
                    </JTable>
                </JFrame>
            </Application>
            """;
        var root = XElement.Parse(source);

        // Act: suggest locators for both, and for the application.
        var button = GetValues(root.Descendants("JButton").Single());
        var cell = GetValues(root.Descendants("Cell").Single());
        var application = GetValues(root);

        // Assert: the name wins, a cell also names its column and its table.
        string[] expectedButton =
        [
            "id: save",
            "xpath: //JButton[@name='save']",
            "xpath: //JButton[@text='Save']",
            "id: /JFrame[0]/JButton[0]"
        ];
        string[] expectedCell =
        [
            "xpath: //Cell[@column='Paid' and @text='yes']",
            "xpath: //JTable[@name='orders']//Cell[@column='Paid' and @text='yes']",
            "id: /JFrame[0]/JTable[0]/Row[0]/Cell[1]"
        ];
        Assert.AreSequenceEqual(expectedButton, button);
        Assert.AreSequenceEqual(expectedCell, cell);
        Assert.IsEmpty(application);

        // Writes the suggestions as short texts.
        static string[] GetValues(XElement element)
        {
            return [.. LocatorCandidates.NewCandidates(element).Select(i => $"{i.Strategy}: {i.Value}")];
        }
    }

    [TestMethod(DisplayName = "Verify that names Java made up are not suggested, because they change between runs.")]
    public void GeneratedNameTest()
    {
        // Arrange: a window and its content pane with the names Java gives them.
        const string source = """
            <Application>
                <JFrame id="/JFrame[0]" name="frame0" text="Orders">
                    <JPanel id="/JFrame[0]/JPanel[0]" name="null.contentPane" />
                </JFrame>
            </Application>
            """;
        var root = XElement.Parse(source);

        // Act: suggest locators for both.
        var window = LocatorCandidates.NewCandidates(root.Element("JFrame")).Select(i => i.Value);
        var panel = LocatorCandidates.NewCandidates(root.Descendants("JPanel").Single()).Select(i => i.Value);

        // Assert: only the title and the paths are left.
        string[] expectedWindow =
        [
            "//JFrame[@text='Orders']",
            "/JFrame[0]"
        ];
        string[] expectedPanel =
        [
            "/JFrame[0]/JPanel[0]"
        ];
        Assert.AreSequenceEqual(expectedWindow, window);
        Assert.AreSequenceEqual(expectedPanel, panel);
    }

    [TestMethod]
    #region *** Data Set ***
    [DataRow(1.0, DisplayName = "Verify that nothing changes at 100% scaling.")]
    [DataRow(1.25, DisplayName = "Verify that places are converted at 125% scaling.")]
    [DataRow(2.0, DisplayName = "Verify that places are converted at 200% scaling.")]
    #endregion
    public void ConvertPlacesTest(double scale)
    {
        // Arrange: a window on a second monitor, which starts at 1920 in both worlds.
        var application = NewRectangle(1920, 40, 800, 600);
        var desktop = NewRectangle(1920, 40, (int)(800 * scale), (int)(600 * scale));
        var other = new DesktopMap.NativeWindow(
            1,
            "Orders",
            NewRectangle(0, 0, 300, 600)
        );
        var window = new DesktopMap.NativeWindow(2, "Orders", desktop);
        DesktopMap.NativeWindow[] windows =
        [
            other,
            window
        ];

        // Act: find the window and convert a control in both directions.
        var pair = DesktopMap.FindWindow(application, "Orders", windows);
        var control = DesktopMap.ConvertToDesktop(pair, NewRectangle(2020, 140, 80, 20));
        var (x, y) = DesktopMap.ConvertToApplicationPoint(
            pair,
            control.X + (control.Width / 2),
            control.Y + (control.Height / 2)
        );

        // Assert: the shape decides which window it is, and the center is where it was, except for rounding.
        Assert.AreEqual(2, pair.Handle);
        Assert.AreEqual(1920 + (int)(100 * scale), control.X);
        Assert.AreEqual((int)(80 * scale), control.Width);
        Assert.AreEqual(2060, x, delta: 1);
        Assert.AreEqual(150, y, delta: 1);
    }

    [TestMethod(DisplayName = "Verify that the title decides between windows of the same size, and that an unknown window has no pair.")]
    public void FindWindowTest()
    {
        // Arrange: two windows of the same size.
        var first = new DesktopMap.NativeWindow(
            1,
            "Orders",
            NewRectangle(10, 10, 400, 300)
        );
        var second = new DesktopMap.NativeWindow(
            2,
            "Tools",
            NewRectangle(500, 10, 400, 300)
        );
        DesktopMap.NativeWindow[] windows =
        [
            first,
            second
        ];

        // Act: look for each, and for one with another shape.
        var tools = DesktopMap.FindWindow(
            NewRectangle(10, 10, 400, 300),
            "Tools",
            windows
        );
        var untitled = DesktopMap.FindWindow(
            NewRectangle(500, 10, 400, 300),
            title: null,
            windows
        );
        var missing = DesktopMap.FindWindow(
            NewRectangle(10, 10, 100, 300),
            "Orders",
            windows
        );

        // Assert: the title comes first and the place second.
        Assert.AreEqual(2, tools.Handle);
        Assert.AreEqual(2, untitled.Handle);
        Assert.IsNull(missing);
    }

    [TestMethod(DisplayName = "Verify that the form and the JSON stay in sync and keep the options that have no field.")]
    public void SynchronizeTest()
    {
        // Arrange: JSON with an option and a capability that the form does not show.
        var model = NewModel();
        const string json = """
            {
                "custom": 1,
                "swing:options": {
                    "app": "C:\\a.jar",
                    "arguments": ["--name", "Anna Lee", "say \"hi\"", ""],
                    "startTimeout": 5000
                }
            }
            """;

        // Act: write the JSON, and then change one field.
        model.CapabilitiesJson = json;
        var line = model.Arguments;
        model.ApplicationPath = @"C:\b.jar";
        var root = JsonNode.Parse(model.CapabilitiesJson);

        // Assert: the form shows the options, and the arguments survive the way there and back.
        Assert.AreEqual("--name \"Anna Lee\" \"say \"\"hi\"\"\" \"\"", line);
        Assert.AreEqual(1, (int)root["custom"]);
        var options = root["swing:options"];
        Assert.AreEqual(@"C:\b.jar", (string)options["app"]);
        Assert.AreEqual(5000, (int)options["startTimeout"]);
        string[] expected =
        [
            "--name",
            "Anna Lee",
            "say \"hi\"",
            string.Empty
        ];
        Assert.AreSequenceEqual(expected, options["arguments"].AsArray().Select(i => (string)i));
    }

    [TestMethod(DisplayName = "Verify that choosing a running application attaches to it, and that an empty form leaves no options.")]
    public void SetApplicationTest()
    {
        // Arrange: a form that starts an application.
        var model = NewModel();
        model.ApplicationPath = "a.jar";
        var application = new SwingApplicationModel
        {
            ProcessId = 42
        };

        // Act: choose a running application, and then empty the form.
        model.SetApplication(new ApplicationOption(application));
        var options = JsonNode.Parse(model.CapabilitiesJson)["swing:options"].ToJsonString();
        model.ProcessId = string.Empty;

        // Assert: the session attaches and does not start anything.
        Assert.AreEqual("{\"attach\":{\"processId\":42}}", options);
        Assert.AreEqual("{}", model.CapabilitiesJson);
    }

    [TestMethod(DisplayName = "Verify that JSON with a mistake is reported, leaves the form alone and cannot be sent.")]
    public void InvalidJsonTest()
    {
        // Arrange: a filled form.
        var model = NewModel();
        model.ApplicationPath = "a.jar";

        // Act: break the JSON.
        model.CapabilitiesJson = "{ \"swing:options\": ";

        // Assert: the mistake is shown and Create is off.
        Assert.IsNotEmpty(model.JsonError);
        Assert.AreEqual("a.jar", model.ApplicationPath);
        Assert.IsFalse(model.CreateCommand.CanExecute(parameter: null));
    }

    [TestMethod(DisplayName = "Verify that saved sets are written, loaded and renamed.")]
    public void SavedSetsTest()
    {
        // Arrange: save a set.
        var path = Path.Combine(TestContext.TestRunDirectory, $"{Guid.NewGuid():N}.json");
        var model = NewModel(path);
        model.ApplicationPath = "a.jar";
        model.SetName = "Orders";
        model.SaveSetCommand.Execute(parameter: null);

        // Act: rename it, and read the file again.
        model.SetName = "Orders 2";
        model.RenameSetCommand.Execute(parameter: null);
        var copy = NewModel(path);
        copy.SelectedSet = copy.SavedSets.Single();

        // Assert: the set has its new name and fills the form.
        Assert.AreEqual("Orders 2", copy.SetName);
        Assert.AreEqual("a.jar", copy.ApplicationPath);
    }

    // Creates the dialog without applications and with a file of its own.
    private CreateSessionViewModel NewModel()
    {
        return NewModel(Path.Combine(TestContext.TestRunDirectory, $"{Guid.NewGuid():N}.json"));
    }

    // Creates the dialog without applications.
    private static CreateSessionViewModel NewModel(string path)
    {
        return new CreateSessionViewModel(
            new CapabilitySetStore(path),
            () => Task.FromResult<IReadOnlyList<ApplicationOption>>([])
        );
    }

    // Creates a rectangle from its place and its size.
    private static RectangleModel NewRectangle(int x, int y, int width, int height)
    {
        return new RectangleModel
        {
            Height = height,
            Width = width,
            X = x,
            Y = y
        };
    }
}
