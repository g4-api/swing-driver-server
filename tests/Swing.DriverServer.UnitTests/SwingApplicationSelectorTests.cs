using System.Collections.Generic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("SwingApplicationSelector")]
[TestCategory("UnitTest")]
public class SwingApplicationSelectorTests
{
    // Two applications with the same title, so only the process or the main class tells them apart.
    private static readonly SwingApplicationModel[] Applications =
    [
        new()
        {
            MainClass = @"C:\apps\Orders.jar",
            ProcessId = 10,
            WindowTitles =
            [
                "Orders",
                "Search"
            ]
        },
        new()
        {
            MainClass = "com.example.Stock",
            ProcessId = 20,
            WindowTitles = ["Orders"]
        }
    ];

    [TestMethod(DisplayName = "Verify that a selection that fits several applications fails and lists them.")]
    public void SelectApplicationAmbiguousTest()
    {
        // Act: select by the title that both applications have.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => SwingApplicationSelector.SelectApplication(
                Applications,
                NewOptions(title: "Orders")
            )
        );

        // Assert: the client learns why and between which applications it can choose.
        Assert.AreEqual(WebDriverErrorCodes.SessionNotCreated, exception.Error);
        Assert.AreEqual(SwingErrorKinds.AmbiguousApplication, exception.ErrorKind);
        Assert.HasCount(2, (List<SwingApplicationModel>)exception.ErrorData["candidates"]);
    }

    [TestMethod(DisplayName = "Verify that every option finds its application, and that options combine.")]
    #region *** Data Set ***
    [DataRow(10, null, null, 10)]
    [DataRow(null, "orders.jar", null, 10)]
    [DataRow(null, @"c:\apps\orders.jar", null, 10)]
    [DataRow(null, "com.example.Stock", null, 20)]
    [DataRow(null, null, " search ", 10)]
    [DataRow(20, null, "Orders", 20)]
    #endregion
    public void SelectApplicationMatchTest(
        int? processId,
        string mainClass,
        string title,
        int expected
    )
    {
        // Arrange: set only the options of this row.
        var options = new SwingAttachOptionsModel
        {
            MainClass = mainClass,
            ProcessId = processId,
            WindowTitle = title
        };

        // Act: select among both applications.
        var application = SwingApplicationSelector.SelectApplication(Applications, options);

        // Assert: exactly the expected application is chosen.
        Assert.AreEqual(expected, application.ProcessId);
    }

    [TestMethod(DisplayName = "Verify that a selection that fits no application fails and lists what is open.")]
    public void SelectApplicationNoMatchTest()
    {
        // Act: select by a title that no window has; a part of a title does not count.
        var exception = Assert.ThrowsExactly<SwingDriverException>(
            () => SwingApplicationSelector.SelectApplication(
                Applications,
                NewOptions(title: "Order")
            )
        );

        // Assert: the client sees both open applications for comparison.
        Assert.AreEqual(SwingErrorKinds.NoMatchingApplication, exception.ErrorKind);
        Assert.HasCount(2, (List<SwingApplicationModel>)exception.ErrorData["candidates"]);
    }

    // Creates a selection by title only.
    private static SwingAttachOptionsModel NewOptions(string title)
    {
        return new SwingAttachOptionsModel { WindowTitle = title };
    }
}
