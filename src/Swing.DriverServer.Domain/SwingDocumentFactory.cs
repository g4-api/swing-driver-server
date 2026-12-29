using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Turns the controls of an application into the XML document that clients read and locators search.
/// </summary>
/// <remarks>
/// Both use the same document, so an expression that works on the source also finds the control.
/// </remarks>
public static class SwingDocumentFactory
{
    #region *** Constants    ***
    /// <summary>
    /// The element around all windows. It stands for the application and is not a control.
    /// </summary>
    public const string RootName = "Application";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Builds the document of one control and everything inside it.
    /// </summary>
    /// <param name="node">The control, which becomes the root.</param>
    /// <returns>The document. Every element carries its <see cref="SwingNodeModel"/> as an annotation.</returns>
    public static XDocument NewDocument(SwingNodeModel node)
    {
        ArgumentNullException.ThrowIfNull(argument: node);

        return new XDocument(NewElement(node));
    }

    /// <summary>
    /// Builds the document of an application.
    /// </summary>
    /// <param name="windows">The open windows with their controls.</param>
    /// <returns>The document with one element per window below the root.</returns>
    public static XDocument NewDocument(IEnumerable<SwingNodeModel> windows)
    {
        ArgumentNullException.ThrowIfNull(argument: windows);

        return new XDocument(new XElement(RootName, windows.Select(NewElement)));
    }

    // Lists the attributes as the document shows them. A member the control does not have gets no attribute.
    // XPath searches read the same list, so a value copied from the document also finds the control.
    internal static IEnumerable<KeyValuePair<string, string>> GetAttributes(SwingNodeModel node)
    {
        return SwingNodeAttributes
            .GetAttributes(node)
            .Select(i => KeyValuePair.Create(i.Name, RemoveInvalidCharacters(i.Value)));
    }

    // Creates a control with its attributes and children.
    private static XElement NewElement(SwingNodeModel node)
    {
        var element = new XElement(node.Type);
        element.AddAnnotation(node);

        // Write the attributes that have a value, so a locator can test whether one exists.
        foreach (var (name, value) in GetAttributes(node))
        {
            element.SetAttributeValue(name, value);
        }

        // Keep the order of the application, because positions in a locator depend on it.
        foreach (var child in node.Children ?? [])
        {
            element.Add(NewElement(child));
        }

        return element;
    }

    // Replaces what XML forbids, such as control characters, because one of them breaks the whole document.
    private static string RemoveInvalidCharacters(string value)
    {
        const char replacement = '\uFFFD';

        // Most texts are fine and stay as they are.
        if (value.All(XmlConvert.IsXmlChar))
        {
            return value;
        }

        var buffer = value.ToCharArray();

        // Check every character, because one that XML forbids breaks the whole document.
        for (var i = 0; i < buffer.Length; i++)
        {
            // A character outside the first plane takes two places, which are valid only together.
            var isPairStart = i + 1 < value.Length && char.IsSurrogatePair(value, i);
            var isPairEnd = i > 0 && char.IsSurrogatePair(value, i - 1);

            // Replace it by a visible mark, so the length and the place of the rest stay the same.
            var isForbidden = !isPairStart && !isPairEnd && !XmlConvert.IsXmlChar(value[i]);

            if (isForbidden)
            {
                buffer[i] = replacement;
            }
        }

        return new string(buffer);
    }
    #endregion
}
