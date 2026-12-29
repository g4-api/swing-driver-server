using System.Linq;
using System.Xml.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("ElementLocator")]
[TestCategory("UnitTest")]
public class ElementLocatorTests
{
    // One window with a panel inside a panel and a button on each level.
    private static readonly SwingNodeModel Window = NewWindow();

    [TestMethod(DisplayName = "Verify that every strategy finds its controls in document order.")]
    #region *** Data Set ***
    [DataRow("xpath", "//JButton[@text='Save']", "b1 b3")]
    [DataRow("xpath", "/Application/JFrame/JPanel", "p1")]
    [DataRow("xpath", "/Application", "")]
    [DataRow("tag name", "JPanel", "p1 p2")]
    [DataRow("id", "/b2", "b2")]
    [DataRow("id", "name-b3", "b3")]
    [DataRow("css selector", "#name-b3", "b3")]
    [DataRow("css selector", "JButton", "b1 b2 b3")]
    [DataRow("css selector", "[text=\"Orders\"]", "w")]
    [DataRow("css selector", "JButton[text='It\\'s']", "b2")]
    #endregion
    public void FindElementsTest(string strategy, string value, string expected)
    {
        // Arrange: build the document of the application.
        var document = SwingDocumentFactory.NewDocument([Window]);

        // Act: search all windows.
        var nodes = ElementLocator.FindElements(
            document,
            isNested: false,
            NewLocator(strategy, value)
        );

        // Assert: the references arrive in the order of the document.
        Assert.AreEqual(expected, string.Join(' ', nodes.Select(i => i.Reference)));
    }

    [TestMethod(DisplayName = "Verify that a nested search returns descendants of the parent and not the parent.")]
    #region *** Data Set ***
    [DataRow("xpath", "//JPanel", "p2")]
    [DataRow("xpath", ".//JButton", "b2 b3")]
    [DataRow("xpath", "./JButton", "b2")]
    [DataRow("xpath", ".", "")]
    [DataRow("xpath", "..", "")]
    [DataRow("tag name", "JPanel", "p2")]
    #endregion
    public void FindElementsNestedTest(string strategy, string value, string expected)
    {
        // Arrange: build the document of the outer panel, as the driver does for a parent.
        var document = SwingDocumentFactory.NewDocument(Window.Children[1]);

        // Act: search inside it.
        var nodes = ElementLocator.FindElements(
            document,
            isNested: true,
            NewLocator(strategy, value)
        );

        // Assert: neither the panel itself nor a control outside of it is found.
        Assert.AreEqual(expected, string.Join(' ', nodes.Select(i => i.Reference)));
    }

    [TestMethod(DisplayName = "Verify that a locator that is not valid names the W3C error.")]
    #region *** Data Set ***
    [DataRow("xpath", "//JButton[", WebDriverErrorCodes.InvalidSelector)]
    [DataRow("xpath", "count(//JButton)", WebDriverErrorCodes.InvalidSelector)]
    [DataRow("xpath", "//JButton/@text", WebDriverErrorCodes.InvalidSelector)]
    [DataRow("css selector", "JPanel > JButton", WebDriverErrorCodes.InvalidSelector)]
    [DataRow("link text", "Save", WebDriverErrorCodes.InvalidArgument)]
    [DataRow("xpath", "", WebDriverErrorCodes.InvalidArgument)]
    [DataRow(null, null, WebDriverErrorCodes.InvalidArgument)]
    #endregion
    public void FindElementsInvalidTest(string strategy, string value, string expected)
    {
        // Arrange: build the document of the application.
        var document = SwingDocumentFactory.NewDocument([Window]);

        // Act: search with the locator of this row.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => ElementLocator.FindElements(
                document,
                isNested: false,
                NewLocator(strategy, value)
            )
        );

        // Assert: the client can tell a wrong expression from a wrong request.
        Assert.AreEqual(expected, exception.Error);
    }

    [TestMethod(DisplayName = "Verify that characters XML forbids are replaced and all others survive.")]
    public void NewDocumentInvalidCharactersTest()
    {
        // Arrange: mix a control character and half a pair with an emoji and a Hebrew letter.
        var node = NewNode("b", "JButton", "a\u0001b\uD83Dc \U0001F600 \u05D0");

        // Act: write the document and read it again.
        var document = XDocument.Parse($"{SwingDocumentFactory.NewDocument(node)}");

        // Assert: the document is valid and only the two bad characters changed.
        Assert.AreEqual(
            "a\uFFFDb\uFFFDc \U0001F600 \u05D0",
            (string)document.Root.Attribute("text")
        );
    }

    // Creates a locator.
    private static LocatorModel NewLocator(string strategy, string value)
    {
        return new LocatorModel
        {
            Using = strategy,
            Value = value
        };
    }

    // Creates the window from the inside out.
    private static SwingNodeModel NewWindow()
    {
        var innerButton = NewNode("b3", "JButton", "Save");
        var innerPanel = NewNode("p2", "JPanel", text: null, innerButton);
        var outerButton = NewNode("b2", "JButton", "It's");
        var outerPanel = NewNode(
            "p1",
            "JPanel",
            text: null,
            outerButton,
            innerPanel
        );
        var saveButton = NewNode("b1", "JButton", "Save");

        return NewNode(
            "w",
            "JFrame",
            "Orders",
            saveButton,
            outerPanel
        );
    }

    // Creates a control whose path and name follow from its reference.
    private static SwingNodeModel NewNode(
        string reference,
        string type,
        string text,
        params SwingNodeModel[] children
    )
    {
        return new SwingNodeModel
        {
            Children = children,
            Id = $"/{reference}",
            Name = $"name-{reference}",
            Reference = reference,
            Text = text,
            Type = type
        };
    }
}
