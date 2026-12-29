using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Picks the one application a session attaches to, and never guesses between several.
/// </summary>
public static class SwingApplicationSelector
{
    #region *** Methods      ***
    /// <summary>
    /// Returns the only application that matches every option that is set.
    /// </summary>
    /// <param name="applications">The running applications.</param>
    /// <param name="options">The selection. Without any option the only running application matches.</param>
    /// <returns>The application.</returns>
    /// <exception cref="SwingDriverException">None or several match. The error data lists the candidates.</exception>
    public static SwingApplicationModel SelectApplication(
        IReadOnlyCollection<SwingApplicationModel> applications,
        SwingAttachOptionsModel options
    )
    {
        // Require both inputs, because an empty selection has a meaning of its own.
        ArgumentNullException.ThrowIfNull(argument: applications);
        ArgumentNullException.ThrowIfNull(argument: options);

        var matches = applications.Where(i => TestApplication(application: i, options)).ToList();

        // One match is the only case in which the choice is certain.
        if (matches.Count == 1)
        {
            return matches[0];
        }

        // List what is open when nothing matched, and what matched when it was too much.
        var isAmbiguous = matches.Count > 1;
        var message = isAmbiguous
            ? $"{matches.Count} Swing applications match the selection. Set processId to choose one."
            : "No open Swing application matches the selection.";
        var errorKind = isAmbiguous
            ? SwingErrorKinds.AmbiguousApplication
            : SwingErrorKinds.NoMatchingApplication;

        throw new SwingDriverException(WebDriverErrorCodes.SessionNotCreated, errorKind, message)
        {
            ErrorData = new Dictionary<string, object>
            {
                ["candidates"] = isAmbiguous
                    ? matches
                    : [.. applications]
            }
        };
    }

    // Checks one application against every option that is set; an option that is not set matches everything.
    private static bool TestApplication(
        SwingApplicationModel application,
        SwingAttachOptionsModel options
    )
    {
        var isProcessMatch = options.ProcessId is null || options.ProcessId == application.ProcessId;
        var isTitleMatch = string.IsNullOrWhiteSpace(options.WindowTitle)
            || application.WindowTitles.Contains(
                options.WindowTitle.Trim(),
                StringComparer.OrdinalIgnoreCase
            );

        // Every given condition has to match, and a missing one matches everything.
        return isProcessMatch && isTitleMatch && TestMainClass(
            application.MainClass,
            options.MainClass
        );
    }

    // Compares a main class or jar. A jar also matches by its file name, because the folder differs per machine.
    private static bool TestMainClass(string actual, string expected)
    {
        // An option that is not set matches also a JVM that does not publish its main class.
        if (string.IsNullOrWhiteSpace(expected))
        {
            return true;
        }

        var name = expected.Trim();

        var fileName = Path.GetFileName(actual);

        // Accept the full name or its last part, which is what a user sees.
        return string.Equals(actual, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase);
    }
    #endregion
}
