using System;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class InspectorHelpersTests
{
    [TestMethod(DisplayName = "Verify that invoker arguments are typed as strings, Booleans, integers, and doubles.")]
    public void ConvertToArgumentsTypesTest()
    {
        // Act: parse a mixed argument list, including commas and spaces inside quotes.
        var arguments = ArgumentParser.ConvertToArguments("\"a value\" , 'a, b', 42, -7, 1.5, true, FALSE, plain text");

        // Assert: each token has the expected type and value.
        object[] expected =
        [
            "a value",
            "a, b",
            42,
            -7,
            1.5,
            true,
            false,
            "plain text"
        ];
        Assert.AreSequenceEqual(expected, arguments);
    }

    [TestMethod(DisplayName = "Verify that empty input yields no arguments and malformed quotes are rejected.")]
    #region *** Data Set ***
    [DataRow("\"unterminated")]
    [DataRow("\"a\" b")]
    [DataRow("x\"y\"")]
    #endregion
    public void ConvertToArgumentsInvalidTest(string text)
    {
        // Act and Assert: malformed quoting is a format error.
        Assert.ThrowsExactly<FormatException>(() => ArgumentParser.ConvertToArguments(text));
        Assert.IsEmpty(ArgumentParser.ConvertToArguments("   "));
    }

    [TestMethod(DisplayName = "Verify that overlay bounds frame the control with a DPI-scaled border and a tag band above it.")]
    #region *** Data Set ***
    [DataRow(1.0, 98, 80, 104, 42)]
    [DataRow(1.5, 97, 70, 106, 53)]
    #endregion
    public void ConvertToWindowBoundsTest(double scale, int x, int y, int width, int height)
    {
        // Arrange: a 100x20 control at (100, 100).
        var rectangle = NewRectangle(100, 100, 100, 20);

        // Act: compute the overlay bounds.
        var bounds = HighlightGeometry.ConvertToWindowBounds(rectangle, scale);

        // Assert: border on every side, tag band above, all in physical pixels.
        Assert.AreEqual(x, bounds.X);
        Assert.AreEqual(y, bounds.Y);
        Assert.AreEqual(width, bounds.Width);
        Assert.AreEqual(height, bounds.Height);
        Assert.IsNull(HighlightGeometry.ConvertToWindowBounds(new RectangleModel(), scale));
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
