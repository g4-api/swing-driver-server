using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Suggests locators for a control. The driver checks each one afterwards.
/// </summary>
public static partial class LocatorCandidates
{
    #region *** Constants    ***
    // The attributes that identify a control for a person, the most stable first.
    private static readonly string[] CandidateAttributes =
    [
        "name",
        "text",
        "label",
        "tooltip"
    ];
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Writes a text as an XPath literal, also when it contains quotes.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The literal, or a <c>concat</c> call when the text has both kinds of quotes.</returns>
    public static string ConvertToXpathLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(argument: value);

        if (!value.Contains('\''))
        {
            return $"'{value}'";
        }

        if (!value.Contains('"'))
        {
            return $"\"{value}\"";
        }

        // XPath 1.0 has no escapes, so join the parts around each single quote.
        var parts = value.Split('\'').Select(i => $"'{i}'");

        return $"concat({string.Join(", \"'\", ", parts)})";
    }

    /// <summary>
    /// Suggests locators for a control, the most stable first and the path last.
    /// </summary>
    /// <param name="element">The control in the page source.</param>
    /// <returns>The suggestions, not checked yet. Empty for the application itself.</returns>
    public static IList<LocatorCandidate> NewCandidates(XElement element)
    {
        ArgumentNullException.ThrowIfNull(argument: element);

        var id = (string)element.Attribute("id");
        var candidates = new List<LocatorCandidate>();

        if (string.IsNullOrEmpty(id))
        {
            return candidates;
        }

        // The driver matches a name with the id strategy too, which is the shortest stable locator.
        var name = GetName(element);

        if (!string.IsNullOrEmpty(name))
        {
            candidates.Add(NewCandidate(ElementLocator.Id, name));
        }

        foreach (var condition in GetConditions(element))
        {
            candidates.Add(NewCandidate(
                ElementLocator.Xpath,
                $"//{element.Name.LocalName}[{condition}]"
            ));
        }

        // Name the table or the list of an entry, because its text often repeats in another one.
        var owner = element.Ancestors().FirstOrDefault(i => !string.IsNullOrEmpty(GetName(i)));

        if (string.IsNullOrEmpty(name) && owner is not null)
        {
            var prefix = $"//{owner.Name.LocalName}[@name={ConvertToXpathLiteral(GetName(owner))}]";
            var suffix = GetConditions(element).FirstOrDefault() ?? GetPosition(owner, element);
            candidates.Add(NewCandidate(
                ElementLocator.Xpath,
                $"{prefix}//{element.Name.LocalName}[{suffix}]"
            ));
        }

        candidates.Add(NewCandidate(ElementLocator.Id, id));

        return candidates;
    }

    // Writes one condition for each attribute that says something. A cell also needs its column.
    private static IEnumerable<string> GetConditions(XElement element)
    {
        var column = (string)element.Attribute("column");
        var prefix = string.IsNullOrEmpty(column)
            ? string.Empty
            : $"@column={ConvertToXpathLiteral(column)} and ";

        return CandidateAttributes
            .Select(i => (Name: i, Value: i == "name"
                ? GetName(element)
                : (string)element.Attribute(i)))
            .Where(i => !string.IsNullOrEmpty(i.Value))
            .Select(i => $"{prefix}@{i.Name}={ConvertToXpathLiteral(i.Value)}");
    }

    // Gets the name the developer chose. A name that Java made up changes with the order the windows open in.
    private static string GetName(XElement element)
    {
        var name = (string)element.Attribute("name") ?? string.Empty;

        return NewGeneratedNameExpression().IsMatch(name)
            ? string.Empty
            : name;
    }

    // Matches the names that Java gives to windows and to the panes inside them.
    [GeneratedRegex(@"^(?:(?:dialog|frame|win)\d+|null\..+)$")]
    private static partial Regex NewGeneratedNameExpression();

    // Tells which one it is among its brothers of the same type.
    private static string GetPosition(XElement owner, XElement element)
    {
        var index = element.ElementsBeforeSelf(element.Name).Count() + 1;
        var isOnlyLevel = owner.Descendants(element.Name).All(i => i.Parent == element.Parent);

        return isOnlyLevel
            ? index.ToString(CultureInfo.InvariantCulture)
            : $"@id={ConvertToXpathLiteral((string)element.Attribute("id"))}";
    }

    // Creates a suggestion that is not checked yet.
    private static LocatorCandidate NewCandidate(string strategy, string value)
    {
        return new LocatorCandidate
        {
            Strategy = strategy,
            Value = value
        };
    }
    #endregion
}
