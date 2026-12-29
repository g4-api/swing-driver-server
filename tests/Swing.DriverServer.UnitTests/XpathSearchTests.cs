using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("ElementLocator")]
[TestCategory("UnitTest")]
public class XpathSearchTests
{
    // A window with a button beside a panel that holds a button and a field.
    private static readonly SwingNodeModel Window = NewWindow();

    [TestMethod(DisplayName = "Verify that a search of all windows returns the controls in document order.")]
    #region *** Data Set ***
    [DataRow("//JButton[@text='Save']", "b1 b2")]
    [DataRow("//JButton[lower-case(@text)='save'][last()]", "b1 b2")]
    [DataRow("(//JButton)[last()]", "b2")]
    [DataRow("//JTextField[@text='a\uFFFDb']", "t1")]
    [DataRow("//JTextField[@name='name-t1' and @enabled='false']", "t1")]
    [DataRow("/Application", "")]
    [DataRow("//JTree", "")]
    #endregion
    public void FindElementsTest(string expression, string expected)
    {
        // Act: search as the driver does without a parent.
        var nodes = NewSearch(expression, isNested: false).FindElements([Window]);

        // Assert: the references arrive in the order of the document.
        Assert.AreEqual(expected, string.Join(' ', nodes.Select(i => i.Reference)));
    }

    [TestMethod(DisplayName = "Verify that a search from an element reads the windows only when it can leave the element.")]
    #region *** Data Set ***
    [DataRow("//JButton", false, "b2")]
    [DataRow("./JTextField", false, "t1")]
    [DataRow("//JPanel", false, "")]
    [DataRow("..", true, "w")]
    [DataRow("../JButton", true, "b1")]
    [DataRow("preceding-sibling::*", true, "b1")]
    #endregion
    public void FindElementsNestedTest(string expression, bool isTreeRequired, string expected)
    {
        // Arrange: start at the panel.
        var search = NewSearch(expression, isNested: true);
        var panel = Window.Children[1];

        // Act: pass what the search asks for.
        var root = search.IsTreeRequired
            ? Window
            : panel;
        var nodes = search.FindElements(panel.Reference, [root]);

        // Assert: the scope and the matches are right.
        Assert.AreEqual(isTreeRequired, search.IsTreeRequired);
        Assert.AreEqual(expected, string.Join(' ', nodes.Select(i => i.Reference)));
    }

    [TestMethod(DisplayName = "Verify that a locator the engine refuses is no such element with the reason.")]
    #region *** Data Set ***
    [DataRow("//JButton[")]
    [DataRow("count(//JButton)")]
    [DataRow("//JButton/@text")]
    [DataRow("doc('file:///c:/secret.xml')")]
    #endregion
    public void FindElementsInvalidTest(string expression)
    {
        // Act: compile and search, because a value is found only by the search.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => NewSearch(expression, isNested: false).FindElements([Window])
        );

        // Assert: the message holds the locator and the cause.
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, exception.Error);
        Assert.Contains(expression, exception.Message);
        Assert.Contains("Reason: ", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that an element the tree does not list is named as the cause.")]
    public void FindElementsUnlistedTest()
    {
        // Act: ask for the parent of a row that the table does not show.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => NewSearch("..", isNested: true).FindElements(reference: "hidden", [Window])
        );

        // Assert: the person reads why nothing was found.
        Assert.AreEqual(WebDriverErrorCodes.NoSuchElement, exception.Error);
        Assert.Contains("does not list the element", exception.Message);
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

    // Creates a search with the locator of a test.
    private static XpathSearch NewSearch(string expression, bool isNested)
    {
        var locator = new LocatorModel
        {
            Using = ElementLocator.Xpath,
            Value = expression
        };

        return new XpathSearch(locator, isNested);
    }

    // Creates the window. The text of the field holds a character that XML forbids.
    private static SwingNodeModel NewWindow()
    {
        var innerButton = NewNode("b2", "JButton", "Save");
        var field = NewNode("t1", "JTextField", "a\u0001b");
        var panel = NewNode(
            "p1",
            "JPanel",
            text: null,
            innerButton,
            field
        );
        var button = NewNode("b1", "JButton", "Save");

        return NewNode(
            "w",
            "JFrame",
            "Orders",
            button,
            panel
        );
    }
}
