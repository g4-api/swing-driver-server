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
public class WindowsController(
    ElementsRepository elements,
    WindowsRepository windows
) : ControllerBase
{
    [HttpGet("session/{session}/window")]
    [SwaggerOperation(Summary = Catalog.GetHandle)]
    public async Task<IActionResult> GetHandle(string session, CancellationToken cancellationToken)
    {
        var window = await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(window.Reference);
    }

    [HttpGet("session/{session}/window/handles")]
    [SwaggerOperation(Summary = Catalog.GetHandles)]
    public async Task<IActionResult> GetHandles(string session, CancellationToken cancellationToken)
    {
        var open = await windows.GetWindowsAsync(session, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(open.Select(i => i.Reference));
    }

    [HttpGet("session/{session}/window/rect")]
    [SwaggerOperation(Summary = Catalog.GetRectangle)]
    public async Task<IActionResult> GetRectangle(
        string session,
        CancellationToken cancellationToken
    )
    {
        var window = await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewRectangle(window));
    }

    [HttpGet("session/{session}/title")]
    [SwaggerOperation(Summary = Catalog.GetTitle)]
    public async Task<IActionResult> GetTitle(string session, CancellationToken cancellationToken)
    {
        var window = await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(window.Text ?? string.Empty);
    }

    [HttpGet("session/{session}/screenshot")]
    [SwaggerOperation(Summary = Catalog.NewScreenshot)]
    public async Task<IActionResult> NewScreenshot(
        string session,
        CancellationToken cancellationToken
    )
    {
        var window = await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false);
        var image = await elements
            .NewScreenshotAsync(session, window.Reference, cancellationToken)
            .ConfigureAwait(false);

        return WebDriverResponse.New(image);
    }

    [HttpDelete("session/{session}/window")]
    [SwaggerOperation(Summary = Catalog.RemoveWindow)]
    public async Task<IActionResult> RemoveWindow(
        string session,
        CancellationToken cancellationToken
    )
    {
        var open = await windows.RemoveWindowAsync(
            session,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(open.Select(i => i.Reference));
    }

    [HttpPost("session/{session}/window/maximize")]
    [SwaggerOperation(Summary = Catalog.SetMaximized)]
    public async Task<IActionResult> SetMaximized(
        string session,
        CancellationToken cancellationToken
    )
    {
        var window = await windows.SetMaximizedAsync(
            session,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewRectangle(window));
    }

    [HttpPost("session/{session}/window")]
    [SwaggerOperation(Summary = Catalog.SwitchWindow)]
    public async Task<IActionResult> SwitchWindow(
        string session,
        WindowHandleModel window,
        CancellationToken cancellationToken
    )
    {
        await windows.SwitchWindowAsync(session, window, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    // Holds the texts of the API document.
    private static class Catalog
    {
        public const string GetHandle = "Reads the handle of the current window.";
        public const string GetHandles = "Reads the handles of the open windows.";
        public const string GetRectangle = "Reads the place and size of the current window.";
        public const string GetTitle = "Reads the title of the current window.";
        public const string NewScreenshot = "Takes a PNG image of the current window, also when other windows cover it.";
        public const string RemoveWindow = "Closes the current window and reads the handles of the others.";
        public const string SetMaximized = "Maximizes the current window.";
        public const string SwitchWindow = "Switches to a window by its handle or its exact title.";
        public const string Tag = "Reads and switches windows.";
    }
}
