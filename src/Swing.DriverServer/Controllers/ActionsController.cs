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
public class ActionsController(ControlsRepository controls) : ControllerBase
{
    [HttpDelete("session/{session}/actions")]
    [SwaggerOperation(Summary = Catalog.RemoveActions)]
    public async Task<IActionResult> RemoveActions(
        string session,
        CancellationToken cancellationToken
    )
    {
        await controls.RemoveActionsAsync(session, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    [HttpPost("session/{session}/actions")]
    [SwaggerOperation(Summary = Catalog.SendActions)]
    public async Task<IActionResult> SendActions(
        string session,
        ActionsModel actions,
        CancellationToken cancellationToken
    )
    {
        await controls.SendActionsAsync(session, actions, cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    // Holds the texts of the API document.
    private static class Catalog
    {
        public const string RemoveActions = "Releases the keys and buttons that are still pressed.";
        public const string SendActions = "Plays keys, pointer and wheel. The viewport is the whole screen.";
        public const string Tag = "Sends keyboard, mouse and wheel input.";
    }
}
