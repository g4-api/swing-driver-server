using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc;

using Swashbuckle.AspNetCore.Annotations;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Controllers;

[ApiController]
[Route("wd/hub")]
[Route("/")]
[SwaggerTag(Catalog.Tag)]
public class ElementsController(ElementsRepository elements) : ControllerBase
{
    [HttpPost("session/{session}/element/{element}/clear")]
    [SwaggerOperation(Summary = Catalog.ClearElement)]
    public async Task<IActionResult> ClearElement(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await elements.ClearElementAsync(session, element, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("session/{session}/element/{element}/click")]
    [SwaggerOperation(Summary = Catalog.InvokeClick)]
    public async Task<IActionResult> InvokeClick(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await elements.InvokeClickAsync(session, element, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("session/{session}/element/{element}/element")]
    [SwaggerOperation(Summary = Catalog.FindChild)]
    public async Task<IActionResult> FindChild(
        string session,
        string element,
        LocatorModel locator,
        CancellationToken cancellationToken
    )
    {
        var nodes = await elements
            .FindElementsAsync(session, element, locator, cancellationToken)
            .ConfigureAwait(false);

        return nodes.Count > 0
            ? WebDriverResponse.New(WebDriverResponse.NewElement(nodes[0]))
            : throw NewNotFoundException(locator);
    }

    [HttpPost("session/{session}/element/{element}/elements")]
    [SwaggerOperation(Summary = Catalog.FindChildren)]
    public async Task<IActionResult> FindChildren(
        string session,
        string element,
        LocatorModel locator,
        CancellationToken cancellationToken
    )
    {
        var nodes = await elements
            .FindElementsAsync(session, element, locator, cancellationToken)
            .ConfigureAwait(false);

        return WebDriverResponse.New(nodes.Select(WebDriverResponse.NewElement));
    }

    [HttpPost("session/{session}/element")]
    [SwaggerOperation(Summary = Catalog.FindElement)]
    public async Task<IActionResult> FindElement(
        string session,
        LocatorModel locator,
        CancellationToken cancellationToken
    )
    {
        var nodes = await elements
            .FindElementsAsync(session, parent: null, locator, cancellationToken)
            .ConfigureAwait(false);

        return nodes.Count > 0
            ? WebDriverResponse.New(WebDriverResponse.NewElement(nodes[0]))
            : throw NewNotFoundException(locator);
    }

    [HttpPost("session/{session}/elements")]
    [SwaggerOperation(Summary = Catalog.FindElements)]
    public async Task<IActionResult> FindElements(
        string session,
        LocatorModel locator,
        CancellationToken cancellationToken
    )
    {
        var nodes = await elements
            .FindElementsAsync(session, parent: null, locator, cancellationToken)
            .ConfigureAwait(false);

        return WebDriverResponse.New(nodes.Select(WebDriverResponse.NewElement));
    }

    [HttpGet("session/{session}/element/{element}/attribute/{name}")]
    [SwaggerOperation(Summary = Catalog.GetAttribute)]
    public async Task<IActionResult> GetAttribute(
        string session,
        string element,
        string name,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(SwingNodeAttributes.GetAttribute(node, name));
    }

    [HttpGet("session/{session}/element/{element}/enabled")]
    [SwaggerOperation(Summary = Catalog.GetEnabled)]
    public async Task<IActionResult> GetEnabled(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(node.Enabled);
    }

    [HttpGet("session/{session}/element/{element}/name")]
    [SwaggerOperation(Summary = Catalog.GetName)]
    public async Task<IActionResult> GetName(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(node.Type);
    }

    [HttpGet("session/{session}/element/{element}/rect")]
    [SwaggerOperation(Summary = Catalog.GetRectangle)]
    public async Task<IActionResult> GetRectangle(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewRectangle(node));
    }

    [HttpGet("session/{session}/element/{element}/selected")]
    [SwaggerOperation(Summary = Catalog.GetSelected)]
    public async Task<IActionResult> GetSelected(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(node.Selected ?? false);
    }

    [HttpGet("session/{session}/element/{element}/text")]
    [SwaggerOperation(Summary = Catalog.GetText)]
    public async Task<IActionResult> GetText(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var node = await elements.GetElementAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(node.Text ?? string.Empty);
    }

    [HttpGet("session/{session}/element/{element}/screenshot")]
    [SwaggerOperation(Summary = Catalog.NewScreenshot)]
    public async Task<IActionResult> NewScreenshot(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var image = await elements.NewScreenshotAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(image);
    }

    [HttpPost("session/{session}/element/{element}/value")]
    [SwaggerOperation(Summary = Catalog.SendValue)]
    public async Task<IActionResult> SendValue(
        string session,
        string element,
        ElementValueModel value,
        CancellationToken cancellationToken
    )
    {
        await elements.SendTextAsync(
            session,
            element,
            value,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    // Reports that nothing matched, with the locator for the log of the client.
    private static SwingDriverException NewNotFoundException(LocatorModel locator)
    {
        var message = $"No control matches the locator '{locator.Value}' ({locator.Using}).";

        return new SwingDriverException(
            WebDriverErrorCodes.NoSuchElement,
            errorKind: null,
            message
        );
    }

    // Holds the texts of the API document.
    private static class Catalog
    {
        public const string ClearElement = "Clears the text of a control.";
        public const string FindChild = "Finds the first matching control inside a control.";
        public const string FindChildren = "Finds every matching control inside a control.";
        public const string FindElement = "Finds the first matching control in the open windows.";
        public const string FindElements = "Finds every matching control in the open windows.";
        public const string GetAttribute = "Reads one attribute of a control, or null when it has none.";
        public const string GetEnabled = "Tells whether a control accepts input.";
        public const string GetName = "Reads the Swing class of a control.";
        public const string GetRectangle = "Reads the place and size of a control.";
        public const string GetSelected = "Tells whether a button, a check box or a radio button is selected.";
        public const string GetText = "Reads the text of a control. A password is never returned.";
        public const string InvokeClick = "Clicks a control. Returns also when the click opened a dialog.";
        public const string NewScreenshot = "Takes a PNG image of a control, also when other windows cover it.";
        public const string SendValue = "Types a text into a control.";
        public const string Tag = "Finds, reads and operates controls.";
    }
}
