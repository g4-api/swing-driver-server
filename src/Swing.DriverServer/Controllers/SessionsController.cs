using System.Collections.Generic;
using System.Net.Mime;
using System.Runtime.InteropServices;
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
public class SessionsController(
    ElementsRepository elements,
    ISwingApplicationHost host,
    SessionsRepository sessions
) : ControllerBase
{
    [HttpGet("swing/applications")]
    [SwaggerOperation(Summary = Catalog.GetApplications)]
    public async Task<IActionResult> GetApplications(CancellationToken cancellationToken)
    {
        var applications = await host.GetApplicationsAsync(cancellationToken).ConfigureAwait(false);

        return WebDriverResponse.New(applications);
    }

    [HttpGet("session/{session}/dom")]
    [SwaggerOperation(Summary = Catalog.GetDocument)]
    public async Task<IActionResult> GetDocument(
        string session,
        CancellationToken cancellationToken
    )
    {
        var document = await elements
            .GetDocumentAsync(session, element: null, cancellationToken)
            .ConfigureAwait(false);

        return Content($"{document}", MediaTypeNames.Application.Xml);
    }

    [HttpGet("session/{session}/element/{element}/dom")]
    [SwaggerOperation(Summary = Catalog.GetElementDocument)]
    public async Task<IActionResult> GetElementDocument(
        string session,
        string element,
        CancellationToken cancellationToken
    )
    {
        var document = await elements.GetDocumentAsync(
            session,
            element,
            cancellationToken
        ).ConfigureAwait(false);

        return Content($"{document}", MediaTypeNames.Application.Xml);
    }

    [HttpGet("session/{session}")]
    [SwaggerOperation(Summary = Catalog.GetSession)]
    public IActionResult GetSession(string session)
    {
        return WebDriverResponse.New(NewSessionValue(sessions.GetSession(session)));
    }

    [HttpGet("session/{session}/source")]
    [SwaggerOperation(Summary = Catalog.GetSource)]
    public async Task<IActionResult> GetSource(string session, CancellationToken cancellationToken)
    {
        var document = await elements
            .GetDocumentAsync(session, element: null, cancellationToken)
            .ConfigureAwait(false);

        return WebDriverResponse.New($"{document}");
    }

    [HttpGet("status")]
    [SwaggerOperation(Summary = Catalog.GetStatus)]
    public IActionResult GetStatus()
    {
        var status = new Dictionary<string, object>
        {
            ["message"] = "The Swing driver is ready.",
            ["os"] = new Dictionary<string, string>
            {
                ["arch"] = $"{RuntimeInformation.OSArchitecture}",
                ["name"] = RuntimeInformation.OSDescription
            },
            ["ready"] = true,
            ["sessions"] = sessions.Sessions
        };

        return WebDriverResponse.New(status);
    }

    [HttpPost("session")]
    [SwaggerOperation(Summary = Catalog.NewSession)]
    public async Task<IActionResult> NewSession(
        NewSessionModel capabilities,
        CancellationToken cancellationToken
    )
    {
        var session = await sessions.NewSessionAsync(
            capabilities,
            cancellationToken
        ).ConfigureAwait(false);

        return WebDriverResponse.New(NewSessionValue(session));
    }

    [HttpDelete("session/{session}")]
    [SwaggerOperation(Summary = Catalog.RemoveSession)]
    public async Task<IActionResult> RemoveSession(string session)
    {
        await sessions.RemoveSessionAsync(session).ConfigureAwait(false);

        return WebDriverResponse.New(value: null);
    }

    // Describes a session with the facts of its application, which help to read a log later.
    private static Dictionary<string, object> NewSessionValue(SwingSession session)
    {
        var agent = session.Application.Agent;

        return new Dictionary<string, object>
        {
            ["sessionId"] = session.Id,
            ["capabilities"] = new Dictionary<string, object>
            {
                ["browserName"] = "swing",
                ["platformName"] = "windows",
                ["swing:application"] = new Dictionary<string, object>
                {
                    ["architecture"] = agent.Architecture,
                    ["javaVersion"] = agent.JavaVersion,
                    ["owned"] = session.Application.IsOwned,
                    ["processId"] = agent.ProcessId
                }
            }
        };
    }

    // Holds the texts of the API document.
    private static class Catalog
    {
        public const string GetApplications = "Lists the running Swing applications that a session can attach to.";
        public const string GetDocument = "Reads the controls of every open window as an XML document.";
        public const string GetElementDocument = "Reads one control with everything inside it as an XML document.";
        public const string GetSession = "Reads the capabilities of a session.";
        public const string GetSource = "Reads the controls of every open window as the page source.";
        public const string GetStatus = "Tells whether the driver is ready, and lists the open sessions.";
        public const string NewSession = "Starts an application or attaches to one, as swing:options says.";
        public const string RemoveSession = "Ends a session, and its application when the driver started it.";
        public const string Tag = "Creates, reads and ends sessions.";
    }
}
