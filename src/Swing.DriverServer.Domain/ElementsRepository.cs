using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Finds, reads and operates the controls of a session.
/// </summary>
/// <remarks>
/// The reference of the agent is the element identifier of the client. The agent alone knows whether the control
/// still exists, so the driver keeps no list that could be out of date.
/// </remarks>
/// <param name="sessions">The open sessions.</param>
public class ElementsRepository(SessionsRepository sessions)
{
    #region *** Methods      ***
    /// <summary>
    /// Clears the text of a control.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the change.</returns>
    public Task ClearElementAsync(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        return InvokeAsync<object>(
            session,
            SwingAgentMethods.Clear,
            NewParameters(element),
            cancellationToken
        );
    }

    /// <summary>
    /// Finds the controls that match a locator.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="parent">The element to search in, or null for every open window.</param>
    /// <param name="locator">The locator.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The controls in document order; empty when none matches.</returns>
    public async Task<IReadOnlyList<SwingNodeModel>> FindElementsAsync(
        string session,
        string parent,
        LocatorModel locator,
        CancellationToken cancellationToken
    )
    {
        // Read everything in one call, so the search sees one moment of the application.
        var document = await GetDocumentAsync(
            session,
            parent,
            cancellationToken
        ).ConfigureAwait(false);

        return ElementLocator.FindElements(document, isNested: parent is not null, locator);
    }

    /// <summary>
    /// Builds the XML document of the application or of one element.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element, or null for every open window.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The document.</returns>
    public async Task<XDocument> GetDocumentAsync(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var parameters = element is null
            ? null
            : NewParameters(element);
        var nodes = await InvokeAsync<SwingNodeModel[]>(
            session,
            SwingAgentMethods.GetTree,
            parameters,
            cancellationToken
        ).ConfigureAwait(false);

        return element is null
            ? SwingDocumentFactory.NewDocument(nodes)
            : SwingDocumentFactory.NewDocument(nodes[0]);
    }

    /// <summary>
    /// Reads the current state of a control.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The control without its children.</returns>
    public Task<SwingNodeModel> GetElementAsync(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        return InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.GetElement,
            NewParameters(element),
            cancellationToken
        );
    }

    /// <summary>
    /// Clicks a control.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the click or opened a dialog.</returns>
    public Task InvokeClickAsync(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        return InvokeAsync<object>(
            session,
            SwingAgentMethods.Click,
            NewParameters(element),
            cancellationToken
        );
    }

    /// <summary>
    /// Lets a control paint itself.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The PNG image in Base64.</returns>
    public Task<string> NewScreenshotAsync(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        return InvokeAsync<string>(
            session,
            SwingAgentMethods.Capture,
            NewParameters(element),
            cancellationToken
        );
    }

    /// <summary>
    /// Types a text into a control, behind the text it has.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The element.</param>
    /// <param name="model">The text.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled every key.</returns>
    /// <exception cref="SwingDriverException">The request has no text, or the control takes none.</exception>
    public Task SendTextAsync(
        string session,
        string element,
        ElementValueModel model,
        CancellationToken cancellationToken
    )
    {
        // Older clients send one item per key.
        var text = model?.Text ?? (model?.Value is null
            ? null
            : string.Concat(model.Value));

        if (text is null)
        {
            const string message = "The request has no text.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        var parameters = new Dictionary<string, string>
        {
            ["ref"] = element,
            ["text"] = text
        };

        return InvokeAsync<object>(session, SwingAgentMethods.Type, parameters, cancellationToken);
    }

    // Names the control for the agent.
    private static Dictionary<string, string> NewParameters(string element)
    {
        return new Dictionary<string, string>
        {
            ["ref"] = element
        };
    }

    // Calls the agent of a session, which has to be open.
    private Task<T> InvokeAsync<T>(
        string session,
        string method,
        object parameters,
        CancellationToken cancellationToken
    )
    {
        return sessions.GetSession(session).InvokeAsync<T>(method, parameters, cancellationToken);
    }
    #endregion
}
