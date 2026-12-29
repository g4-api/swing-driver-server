using System;
using System.Collections.Generic;
using System.Linq;

using G4.Xpath.Core;
using G4.Xpath.Swing;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Finds controls with one XPath 3.1 locator.
/// </summary>
/// <remarks>
/// The search works on the tree the agent returned, so it never blocks the application. A locator that is not valid
/// is reported as "no such element" with the cause after <c>Reason:</c>, as the UIA and SAP drivers do.
/// </remarks>
public sealed class XpathSearch
{
    #region *** Constants    ***
    // Keeps the compiled locators of all sessions, because flows repeat them.
    private static readonly XPathResolver Resolver = new();
    #endregion

    #region *** Fields       ***
    // The compiled expression.
    private readonly XPathLocator _expression;

    // The locator as the client sent it, for the messages.
    private readonly LocatorModel _locator;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Compiles a locator. A mistake in the expression is found here, before the driver calls the application.
    /// </summary>
    /// <param name="locator">The locator.</param>
    /// <param name="isNested">Whether the search starts at an element.</param>
    /// <exception cref="SwingDriverException">The expression is not valid or uses a blocked function.</exception>
    public XpathSearch(LocatorModel locator, bool isNested)
    {
        ArgumentNullException.ThrowIfNull(argument: locator);

        _locator = locator;
        var scope = isNested
            ? XPathScopes.Element
            : XPathScopes.Document;
        _expression = InvokeEngine(() => Resolver.GetLocator(locator.Value, scope));
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets a value indicating whether the search needs every window. False when it stays inside its element.
    /// </summary>
    public bool IsTreeRequired => _expression.IsTreeRequired;
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Searches every window.
    /// </summary>
    /// <param name="windows">The open windows with their controls.</param>
    /// <returns>The controls in document order; empty when none matches.</returns>
    /// <exception cref="SwingDriverException">The expression does not select elements.</exception>
    public IReadOnlyList<SwingNodeModel> FindElements(IEnumerable<SwingNodeModel> windows)
    {
        SwingElement[] elements = [.. windows.Select(i => new SwingElement(i))];

        return ConvertToNodes(InvokeEngine(() => _expression.FindElements(elements)));
    }

    /// <summary>
    /// Searches from one element.
    /// </summary>
    /// <param name="reference">The reference of the element.</param>
    /// <param name="nodes">
    /// The open windows when <see cref="IsTreeRequired"/> is true; otherwise the element alone.
    /// </param>
    /// <returns>The controls in document order; empty when none matches.</returns>
    /// <exception cref="SwingDriverException">
    /// The expression does not select elements, or the tree does not list the element.
    /// </exception>
    public IReadOnlyList<SwingNodeModel> FindElements(
        string reference,
        IEnumerable<SwingNodeModel> nodes
    )
    {
        SwingElement[] elements = [.. nodes.Select(i => new SwingElement(i))];
        var element = FindElement(elements, reference)
            ?? throw NewException(
                "The tree does not list the element, so its parent and siblings are not known. This happens for the "
                    + "hidden rows of a large table."
            );

        return ConvertToNodes(InvokeEngine(() => _expression.FindElements(element, elements)));
    }

    // Returns the controls behind the matches.
    private static IReadOnlyList<SwingNodeModel> ConvertToNodes(IReadOnlyList<ISwingElement> elements)
    {
        return [.. elements.Cast<SwingElement>().Select(i => i.Node)];
    }

    // Looks for the element on every level.
    private static SwingElement FindElement(IEnumerable<SwingElement> elements, string reference)
    {
        // Search the tree for the control that the request names, the parents before their children.
        foreach (var element in elements)
        {
            var match = element.Node.Reference == reference
                ? element
                : FindElement(element.Children, reference);

            // Stop at the first match, because a reference exists only once.
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    // Reports what the engine refuses. A client that waits for an element keeps waiting, and a person reads why.
    private T InvokeEngine<T>(Func<T> operation)
    {
        // Give every failure of the engine the error of a wrong locator, with the reason of the engine.
        try
        {
            return operation();
        }
        catch (Exception e) when (e is InvalidSelectorException or UnauthorizedAccessException)
        {
            throw NewException(e.Message);
        }
    }

    // Names the locator as the client sent it.
    private SwingDriverException NewException(string reason)
    {
        return new SwingDriverException(
            WebDriverErrorCodes.NoSuchElement,
            errorKind: null,
            $"No control matches the locator '{_locator.Using}' = '{_locator.Value}'. Reason: {reason}"
        );
    }
    #endregion

    #region *** Nested Types ***
    // Gives the engine access to one control of the tree.
    private sealed class SwingElement(SwingNodeModel node) : ISwingElement
    {
        // Created once, because the engine compares the instances.
        internal SwingElement[] Children { get; } = [.. (node.Children ?? []).Select(i => new SwingElement(i))];

        internal SwingNodeModel Node { get; } = node;

        public string Type => Node.Type;

        public IEnumerable<KeyValuePair<string, string>> GetAttributes()
        {
            return SwingDocumentFactory.GetAttributes(Node);
        }

        public IReadOnlyList<ISwingElement> GetChildren()
        {
            return Children;
        }
    }
    #endregion
}
