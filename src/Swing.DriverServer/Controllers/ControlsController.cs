using System.Threading;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using Swashbuckle.AspNetCore.Annotations;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Controllers;

[ApiController]
[Route("wd/hub/session/{session}/swing")]
[Route("session/{session}/swing")]
[SwaggerTag(Catalog.Tag)]
public class ControlsController(ControlsRepository controls) : ControllerBase
{
    [HttpPost("element/{element}/activate")]
    [SwaggerOperation(Summary = Catalog.SetFrameActive)]
    public async Task<IActionResult> SetFrameActive(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMethodAsync(
            session,
            element,
            SwingAgentMethods.Activate,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/close")]
    [SwaggerOperation(Summary = Catalog.CloseFrame)]
    public async Task<IActionResult> CloseFrame(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMethodAsync(
            session,
            element,
            SwingAgentMethods.Close,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/collapse")]
    [SwaggerOperation(Summary = Catalog.CloseNode)]
    public async Task<IActionResult> CloseNode(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMethodAsync(
            session,
            element,
            SwingAgentMethods.Collapse,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/expand")]
    [SwaggerOperation(Summary = Catalog.ExpandNode)]
    public async Task<IActionResult> ExpandNode(
        string session,
        string element,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SwingWaitModel wait,
        CancellationToken cancellationToken
    )
    {
        await controls.SetExpandedAsync(
            session,
            element,
            wait,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/cell")]
    [SwaggerOperation(Summary = Catalog.FindCell)]
    public async Task<IActionResult> FindCell(
        string session,
        string element,
        SwingCellModel cell,
        CancellationToken cancellationToken
    )
    {
        var node = await controls.FindCellAsync(
            session,
            element,
            cell,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewElement(node));
    }

    [HttpPost("element/{element}/item")]
    [SwaggerOperation(Summary = Catalog.FindItem)]
    public async Task<IActionResult> FindItem(
        string session,
        string element,
        SwingItemModel item,
        CancellationToken cancellationToken
    )
    {
        var node = await controls.FindItemAsync(
            session,
            element,
            item,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewElement(node));
    }

    [HttpPost("element/{element}/node")]
    [SwaggerOperation(Summary = Catalog.FindNode)]
    public async Task<IActionResult> FindNode(
        string session,
        string element,
        SwingPathModel path,
        CancellationToken cancellationToken
    )
    {
        var node = await controls.FindNodeAsync(
            session,
            element,
            path,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewElement(node));
    }

    [HttpPost("element/at")]
    [SwaggerOperation(Summary = Catalog.GetElementAt)]
    public async Task<IActionResult> GetElementAt(
        string session,
        SwingPointModel point,
        CancellationToken cancellationToken
    )
    {
        var node = await controls.GetElementAtAsync(
            session,
            point,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewElement(node));
    }

    [HttpGet("element/pointer")]
    [SwaggerOperation(Summary = Catalog.GetElementAtPointer)]
    public async Task<IActionResult> GetElementAtPointer(
        string session,
        CancellationToken cancellationToken
    )
    {
        var node = await controls.GetElementAtPointerAsync(
            session,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(WebDriverResponse.NewElement(node));
    }

    [HttpGet("screens")]
    [SwaggerOperation(Summary = Catalog.GetScreens)]
    public async Task<IActionResult> GetScreens(string session, CancellationToken cancellationToken)
    {
        var screens = await controls.GetScreensAsync(
            session,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(screens);
    }

    [HttpPost("element/{element}/contextmenu")]
    [SwaggerOperation(Summary = Catalog.InvokeContextMenu)]
    public async Task<IActionResult> InvokeContextMenu(
        string session,
        string element,
        SwingPathModel path,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeContextMenuAsync(
            session,
            element,
            path,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/menu")]
    [SwaggerOperation(Summary = Catalog.InvokeElementMenu)]
    public async Task<IActionResult> InvokeElementMenu(
        string session,
        string element,
        SwingPathModel path,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMenuAsync(
            session,
            element,
            path,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/call")]
    [SwaggerOperation(Summary = Catalog.InvokeMember)]
    public async Task<IActionResult> InvokeMember(
        string session,
        string element,
        SwingCallModel call,
        CancellationToken cancellationToken
    )
    {
        var value = await controls.InvokeMemberAsync(
            session,
            element,
            call,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value);
    }

    [HttpPost("menu")]
    [SwaggerOperation(Summary = Catalog.InvokeMenu)]
    public async Task<IActionResult> InvokeMenu(
        string session,
        SwingPathModel path,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMenuAsync(
            session,
            element: null,
            path,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/property")]
    [SwaggerOperation(Summary = Catalog.InvokeProperty)]
    public async Task<IActionResult> InvokeProperty(
        string session,
        string element,
        SwingPropertyModel property,
        CancellationToken cancellationToken
    )
    {
        var value = await controls.InvokePropertyAsync(
            session,
            element,
            property,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value);
    }

    [HttpPost("element/{element}/maximize")]
    [SwaggerOperation(Summary = Catalog.SetFrameMaximized)]
    public async Task<IActionResult> SetFrameMaximized(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMethodAsync(
            session,
            element,
            SwingAgentMethods.Maximize,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/restore")]
    [SwaggerOperation(Summary = Catalog.RestoreFrame)]
    public async Task<IActionResult> RestoreFrame(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        await controls.InvokeMethodAsync(
            session,
            element,
            SwingAgentMethods.Restore,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("element/{element}/files")]
    [SwaggerOperation(Summary = Catalog.SetFiles)]
    public async Task<IActionResult> SetFiles(
        string session,
        string element,
        SwingFilesModel files,
        CancellationToken cancellationToken
    )
    {
        await controls.SetFilesAsync(
            session,
            element,
            files,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    // Holds the texts of the API document.
    private static class Catalog
    {
        public const string SetFrameActive = "Brings an internal frame, or the window of a control, to the front.";
        public const string CloseFrame = "Closes an internal frame or the window of a control. The application can ask a question first.";
        public const string CloseNode = "Closes a node of a tree.";
        public const string ExpandNode = "Opens a node of a tree and waits for nodes that load late.";
        public const string FindCell = "Finds a cell of a table by its row, or by texts of the row, and its column. Finds the row without a column.";
        public const string FindItem = "Finds an entry of a list or a combo box, or a tab, by its text or its position.";
        public const string FindNode = "Finds a node of a tree by the texts that lead to it, and opens the folders above it.";
        public const string GetElementAt = "Finds the control or the item at a place of the screen.";
        public const string GetElementAtPointer = "Finds the control or the item under the mouse.";
        public const string GetScreens = "Lists the place and size of every screen, the main one first.";
        public const string InvokeContextMenu = "Opens the context menu of a control and chooses an item, in one step.";
        public const string InvokeElementMenu = "Chooses an item below a menu, a menu bar or an internal frame.";
        public const string InvokeMember = "Calls an allowed method of a control.";
        public const string InvokeMenu = "Chooses an item of an open context menu or of the menu bar of the current window.";
        public const string InvokeProperty = "Reads an allowed property of a control, or writes it when the request has a value.";
        public const string SetFrameMaximized = "Maximizes an internal frame or the window of a control.";
        public const string RestoreFrame = "Gives an internal frame, its icon or a window the normal size.";
        public const string SetFiles = "Chooses files in a file chooser and confirms it.";
        public const string Tag = "Operates tables, trees, menus, internal frames and file choosers.";
    }
}
