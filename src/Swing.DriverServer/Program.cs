using System;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Swing.DriverServer.Extensions;

const string DefaultHost = "+";
const int DefaultPort = 5557;

// The other driver servers take the port the same way, so scripts can start any of them alike.
var port = int.TryParse(GetOption("--port"), out var portValue)
    ? portValue
    : DefaultPort;

// A tool that starts its own driver, such as the inspector, keeps it on this computer with localhost.
var host = GetOption("--host") ?? DefaultHost;

SwingDriverHost.WriteLogo(version: "0000.00.00.0000");
var application = SwingDriverHost.NewApplication(args, url: $"http://{host}:{port}");

// End with the program that started this driver, so a crash of it leaves no driver behind.
if (int.TryParse(GetOption("--parent-process"), out var processId))
{
    var lifetime = application.Services.GetRequiredService<IHostApplicationLifetime>();
    _ = SwingDriverHost.WaitProcessAsync(processId, lifetime);
}

// Runs until the process is asked to stop, which also ends the applications of the open sessions.
await application.RunAsync();

return;

// Returns the text after an option, or null when the option is missing.
string GetOption(string name)
{
    var index = Array.IndexOf(args, name) + 1;

    // An option without a value counts as missing, so the default applies.
    return index > 0 && index < args.Length
        ? args[index]
        : null;
}
