using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Middlewares;

/// <summary>
/// Turns every failure into the error response of the W3C protocol.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="logger">Receives the failures.</param>
public class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    #region *** Methods      ***
    /// <summary>
    /// Creates the response to a body that is not valid JSON or has a member of the wrong type.
    /// </summary>
    /// <param name="_">The request, which the framework passes and the response does not need.</param>
    /// <returns>The response.</returns>
    public static IActionResult NewBadRequest(ActionContext _)
    {
        const string message = "The body of the request is missing or not valid.";
        var exception = new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );

        // Use the shape of a WebDriver error, because clients cannot read the default one of ASP.NET.
        return new ObjectResult(NewResponse(exception))
        {
            StatusCode = GetStatusCode(exception.Error)
        };
    }

    /// <summary>
    /// Runs the rest of the pipeline and reports its failure.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the response is written.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        // Let the request run, and turn whatever it throws into an answer of the protocol.
        try
        {
            await next(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client is gone, so nobody reads a response.
        }
        catch (Exception e) when (!context.Response.HasStarted)
        {
            // Expected failures carry their code. Everything else is a defect, so log it with its stack trace.
            if (e is not SwingDriverException exception)
            {
                logger.LogError(
                    e,
                    "The request {Method} {Path} failed.",
                    context.Request.Method,
                    context.Request.Path
                );
                exception = new SwingDriverException(e.Message, e);
            }
            else
            {
                logger.LogWarning(
                    "The request {Method} {Path} failed with '{Error}' ({ErrorKind}).",
                    context.Request.Method,
                    context.Request.Path,
                    exception.Error,
                    exception.ErrorKind
                );
            }

            context.Response.StatusCode = GetStatusCode(exception.Error);

            // Send the error in the body, where every WebDriver client looks for it.
            await context.Response.WriteAsJsonAsync(NewResponse(exception)).ConfigureAwait(false);
        }
    }

    // Maps the error to the status the W3C protocol defines for it.
    private static int GetStatusCode(string error)
    {
        return error switch
        {
            WebDriverErrorCodes.ElementNotInteractable => StatusCodes.Status400BadRequest,
            WebDriverErrorCodes.InvalidArgument => StatusCodes.Status400BadRequest,
            WebDriverErrorCodes.InvalidSelector => StatusCodes.Status400BadRequest,
            WebDriverErrorCodes.InvalidSessionId => StatusCodes.Status404NotFound,
            WebDriverErrorCodes.NoSuchElement => StatusCodes.Status404NotFound,
            WebDriverErrorCodes.NoSuchWindow => StatusCodes.Status404NotFound,
            WebDriverErrorCodes.StaleElementReference => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status500InternalServerError
        };
    }

    // Adds the cause to the data, where clients of this driver look for it.
    private static Dictionary<string, object> NewResponse(SwingDriverException exception)
    {
        var data = new Dictionary<string, object>(exception.ErrorData);

        // Add the exact Swing reason for clients that know it; others ignore the field.
        if (exception.ErrorKind is not null)
        {
            data[SwingErrorKinds.DataKey] = exception.ErrorKind;
        }

        // The names and the empty stack trace are fixed by the protocol.
        return new Dictionary<string, object>
        {
            ["value"] = new Dictionary<string, object>
            {
                ["error"] = exception.Error,
                ["message"] = exception.Message,
                ["stacktrace"] = string.Empty,
                ["data"] = data
            }
        };
    }
    #endregion
}
