using System;
using System.Collections.Generic;
using System.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Converts between the pixels of the desktop and the coordinates of Java.
/// </summary>
/// <remarks>
/// Since version 9 Java divides coordinates by the display scaling, and older versions do not. The size of the same
/// window in both worlds gives the factor, so the inspector does not have to know the version or the monitor.
/// </remarks>
public static class DesktopMap
{
    #region *** Constants    ***
    // The largest scaling Windows offers, and a little more.
    private const double MaximumScale = 5.5;

    // How far the factors of the width and the height may differ, because Java rounds the size.
    private const double ScaleTolerance = 0.06;
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Converts a place on the desktop to the coordinates of Java.
    /// </summary>
    /// <param name="window">The window in both worlds.</param>
    /// <param name="x">The horizontal position in physical pixels.</param>
    /// <param name="y">The vertical position in physical pixels.</param>
    /// <returns>The place in the coordinates of Java.</returns>
    public static (int X, int Y) ConvertToApplicationPoint(WindowPair window, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(argument: window);
        var scale = window.Scale;

        return (
            window.Application.X + (int)Math.Floor((x - window.Desktop.X) / scale),
            window.Application.Y + (int)Math.Floor((y - window.Desktop.Y) / scale)
        );
    }

    /// <summary>
    /// Converts a rectangle of Java to the pixels of the desktop.
    /// </summary>
    /// <param name="window">The window in both worlds, or null when it is unknown.</param>
    /// <param name="rectangle">The rectangle in the coordinates of Java.</param>
    /// <returns>The rectangle in physical pixels. Without a window the rectangle stays as it is.</returns>
    public static RectangleModel ConvertToDesktop(WindowPair window, RectangleModel rectangle)
    {
        ArgumentNullException.ThrowIfNull(argument: rectangle);

        if (window is null)
        {
            return rectangle;
        }

        var scale = window.Scale;

        return new RectangleModel
        {
            Height = (int)Math.Round(rectangle.Height * scale),
            Width = (int)Math.Round(rectangle.Width * scale),
            X = window.Desktop.X + (int)Math.Round((rectangle.X - window.Application.X) * scale),
            Y = window.Desktop.Y + (int)Math.Round((rectangle.Y - window.Application.Y) * scale)
        };
    }

    /// <summary>
    /// Finds the native window that shows a window of the application.
    /// </summary>
    /// <param name="application">The window in the coordinates of Java.</param>
    /// <param name="title">The title, which can be null.</param>
    /// <param name="candidates">The visible native windows of the process.</param>
    /// <returns>The pair, or null when no native window has the same shape.</returns>
    public static WindowPair FindWindow(
        RectangleModel application,
        string title,
        IEnumerable<NativeWindow> candidates
    )
    {
        ArgumentNullException.ThrowIfNull(argument: application);
        ArgumentNullException.ThrowIfNull(argument: candidates);

        if (application.Width <= 0 || application.Height <= 0)
        {
            return null;
        }

        // Two windows can have the same size. The title decides then, and the place after it.
        return candidates
            .Select(i => new WindowPair(application, i.Rectangle, i.Handle, i.Title))
            .Where(i => i.Scale is >= 1 - ScaleTolerance and <= MaximumScale && i.Distortion <= ScaleTolerance)
            .OrderByDescending(i => string.Equals(
                i.Title,
                title ?? string.Empty,
                StringComparison.Ordinal
            ))
            .ThenBy(i => i.Distance)
            .FirstOrDefault();
    }
    #endregion

    #region *** Nested Types ***
    /// <summary>
    /// Represents a visible window of Windows.
    /// </summary>
    /// <param name="Handle">The native handle.</param>
    /// <param name="Title">The title. Empty when there is none.</param>
    /// <param name="Rectangle">The place in physical pixels.</param>
    public record NativeWindow(long Handle, string Title, RectangleModel Rectangle);

    /// <summary>
    /// Represents the same window in both worlds.
    /// </summary>
    /// <param name="Application">The place in the coordinates of Java.</param>
    /// <param name="Desktop">The place in physical pixels.</param>
    /// <param name="Handle">The native handle.</param>
    /// <param name="Title">The native title.</param>
    public record WindowPair(
        RectangleModel Application,
        RectangleModel Desktop,
        long Handle,
        string Title
    )
    {
        /// <summary>
        /// Gets how far the two places are apart, which is small on the main monitor.
        /// </summary>
        public double Distance => Math.Abs(Desktop.X - (Application.X * Scale))
            + Math.Abs(Desktop.Y - (Application.Y * Scale));

        /// <summary>
        /// Gets the difference between the factors of the width and the height.
        /// </summary>
        public double Distortion => Math.Abs(Scale - ((double)Desktop.Height / Application.Height));

        /// <summary>
        /// Gets the physical pixels of one Java pixel.
        /// </summary>
        public double Scale => (double)Desktop.Width / Application.Width;
    }
    #endregion
}
