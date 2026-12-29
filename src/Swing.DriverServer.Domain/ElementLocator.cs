using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Finds controls in the document of an application.
/// </summary>
public static partial class ElementLocator
{
    #region *** Constants    ***
    /// <summary>
    /// Finds by a simple CSS selector: <c>#id</c>, <c>Type</c>, <c>[a='b']</c> or <c>Type[a='b']</c>.
    /// </summary>
    public const string CssSelector = "css selector";

    /// <summary>
    /// Finds by the path of the control, or by the name its developer gave it.
    /// </summary>
    public const string Id = "id";

    /// <summary>
    /// Finds by the Swing class, such as <c>JButton</c>.
    /// </summary>
    public const string TagName = "tag name";

    /// <summary>
    /// Finds by an XPath 3.1 expression. <see cref="XpathSearch"/> runs it.
    /// </summary>
    public const string Xpath = "xpath";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Checks that a locator is complete and names a known strategy.
    /// </summary>
    /// <param name="locator">The locator.</param>
    /// <exception cref="SwingDriverException">The locator is incomplete or not supported.</exception>
    public static void AssertLocator(LocatorModel locator)
    {
        // Check both parts here, so no request reaches the application for a locator without them.
        var isIncomplete = string.IsNullOrWhiteSpace(locator?.Using) || string.IsNullOrWhiteSpace(locator.Value);

        if (isIncomplete)
        {
            const string message = "The locator requires both 'using' and 'value'.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        // Name the strategy that is not supported, such as a link text, which Swing does not have.
        if (locator.Using is not (CssSelector or Id or TagName or Xpath))
        {
            throw NewStrategyException(locator.Using);
        }
    }

    /// <summary>
    /// Finds every control that matches a locator of any strategy except <see cref="Xpath"/>.
    /// </summary>
    /// <param name="document">The document of the application or of the parent control.</param>
    /// <param name="isNested">
    /// Whether the root is the parent control, which is never a result.
    /// </param>
    /// <param name="locator">The locator.</param>
    /// <returns>The controls in document order.</returns>
    /// <exception cref="SwingDriverException">The locator is incomplete, not supported or not valid.</exception>
    public static IReadOnlyList<SwingNodeModel> FindElements(
        XDocument document,
        bool isNested,
        LocatorModel locator
    )
    {
        ArgumentNullException.ThrowIfNull(argument: document);

        AssertLocator(locator);

        var elements = locator.Using switch
        {
            CssSelector => FindByCssSelector(document, locator.Value.Trim()),
            Id => FindById(document, locator.Value.Trim()),
            TagName => FindByType(document, locator.Value.Trim()),
            _ => throw NewStrategyException(locator.Using)
        };

        var nodes = elements
            .Where(i => !isNested || i != document.Root)
            .Select(i => i.Annotation<SwingNodeModel>())
            .Where(i => i is not null);

        return [.. nodes];
    }

    // Reads a selector into its parts. More of CSS has no meaning for Swing, so it is refused instead of guessed.
    private static IEnumerable<XElement> FindByCssSelector(XDocument document, string selector)
    {
        // The short form for an id also matches the name of a control.
        if (selector.StartsWith('#'))
        {
            return FindById(document, RemoveEscapes(selector[1..]));
        }

        var match = GetCssSelectorPattern().Match(selector);

        // Say what is supported, because this is only a small part of CSS.
        var isUnsupported = !match.Success || selector.Length == 0;

        if (isUnsupported)
        {
            var message = $"The CSS selector '{selector}' is not supported. Use #id, Type, [attribute='value'] or "
                + "Type[attribute='value'].";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidSelector,
                errorKind: null,
                message
            );
        }

        // A selector without a type matches every type.
        var type = match.Groups["type"].Value;
        var elements = type is "" or "*"
            ? document.Descendants()
            : FindByType(document, type);
        var attribute = match.Groups["attribute"].Value;
        var value = RemoveEscapes(match.Groups["value"].Value);

        // The attribute is optional, so a type alone gives all controls of that type.
        return attribute.Length == 0
            ? elements
            : elements.Where(i => (string)i.Attribute(attribute) == value);
    }

    // The path is unique and wins; names are chosen by developers and can repeat.
    private static IEnumerable<XElement> FindById(XDocument document, string id)
    {
        var byPath = document.Descendants().Where(i => (string)i.Attribute("id") == id).ToArray();

        // A path names one control for certain, so names count only when no path matches.
        return byPath.Length > 0
            ? byPath
            : document.Descendants().Where(i => (string)i.Attribute("name") == id);
    }

    // Compares the class name exactly, as XPath does.
    private static IEnumerable<XElement> FindByType(XDocument document, string type)
    {
        return document.Descendants().Where(i => i.Name.LocalName == type);
    }

    // Names the strategies that work, because clients offer many more.
    private static SwingDriverException NewStrategyException(string strategy)
    {
        var message = $"The locator strategy '{strategy}' is not supported. Use '{Xpath}', '{Id}', '{TagName}' or "
            + $"'{CssSelector}'.";

        // List the strategies, so the reader can correct the request at once.
        return new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );
    }

    // Turns \' into ' and so on.
    private static string RemoveEscapes(string value)
    {
        return GetCssEscapePattern().Replace(value, "$1");
    }

    [GeneratedRegex(@"\\(.)", RegexOptions.CultureInvariant)]
    private static partial Regex GetCssEscapePattern();

    [GeneratedRegex(
        @"^(?<type>\*|[A-Za-z]\w*)?(\[\s*(?<attribute>[A-Za-z]\w*)\s*=\s*(?<quote>[""'])(?<value>(\\.|(?!\k<quote>).)*)\k<quote>\s*\])?$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture
    )]
    private static partial Regex GetCssSelectorPattern();
    #endregion
}
