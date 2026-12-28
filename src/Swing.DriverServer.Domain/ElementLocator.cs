using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.XPath;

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
    /// Finds by an XPath 1.0 expression.
    /// </summary>
    public const string Xpath = "xpath";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Finds every control that matches a locator.
    /// </summary>
    /// <param name="document">The document of the application or of the parent control.</param>
    /// <param name="isNested">
    /// Whether the root is the parent control. It is the context of a relative expression and never a result.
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

        if (string.IsNullOrWhiteSpace(locator?.Using) || string.IsNullOrWhiteSpace(locator.Value))
        {
            const string message = "The locator requires both 'using' and 'value'.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        // Search below the parent itself, or below the whole document.
        XNode context = isNested
            ? document.Root
            : document;
        var elements = locator.Using switch
        {
            CssSelector => FindByCssSelector(document, locator.Value.Trim()),
            Id => FindById(document, locator.Value.Trim()),
            TagName => FindByType(document, locator.Value.Trim()),
            Xpath => FindByXpath(context, locator.Value),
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
        if (selector.StartsWith('#'))
        {
            return FindById(document, RemoveEscapes(selector[1..]));
        }

        var match = CssSelectorPattern().Match(selector);

        if (!match.Success || selector.Length == 0)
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

        return attribute.Length == 0
            ? elements
            : elements.Where(i => (string)i.Attribute(attribute) == value);
    }

    // The path is unique and wins; names are chosen by developers and can repeat.
    private static IEnumerable<XElement> FindById(XDocument document, string id)
    {
        var byPath = document.Descendants().Where(i => (string)i.Attribute("id") == id).ToArray();

        return byPath.Length > 0
            ? byPath
            : document.Descendants().Where(i => (string)i.Attribute("name") == id);
    }

    // Compares the class name exactly, as XPath does.
    private static IEnumerable<XElement> FindByType(XDocument document, string type)
    {
        return document.Descendants().Where(i => i.Name.LocalName == type);
    }

    // Evaluates now and not while the result is read, so every mistake in the expression is caught here.
    private static XElement[] FindByXpath(XNode context, string expression)
    {
        try
        {
            // The document above the root is no control, so an expression that reaches it finds nothing there.
            var result = context.XPathEvaluate(expression) as IEnumerable<object>
                ?? throw new XPathException("The expression returns a value.");

            return [.. result.Where(i => i is not XDocument).Cast<XElement>()];
        }
        catch (Exception e) when (e is XPathException or InvalidOperationException or InvalidCastException)
        {
            var message = $"The XPath expression '{expression}' is not valid or does not select elements. {e.Message}";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidSelector,
                errorKind: null,
                message
            );
        }
    }

    // Names the strategies that work, because clients offer many more.
    private static SwingDriverException NewStrategyException(string strategy)
    {
        var message = $"The locator strategy '{strategy}' is not supported. Use '{Xpath}', '{Id}', '{TagName}' or "
            + $"'{CssSelector}'.";

        return new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );
    }

    // Turns \' into ' and so on.
    private static string RemoveEscapes(string value)
    {
        return CssEscapePattern().Replace(value, "$1");
    }

    [GeneratedRegex(@"\\(.)", RegexOptions.CultureInvariant)]
    private static partial Regex CssEscapePattern();

    [GeneratedRegex(
        @"^(?<type>\*|[A-Za-z]\w*)?(\[\s*(?<attribute>[A-Za-z]\w*)\s*=\s*(?<quote>[""'])(?<value>(\\.|(?!\k<quote>).)*)\k<quote>\s*\])?$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture
    )]
    private static partial Regex CssSelectorPattern();
    #endregion
}
