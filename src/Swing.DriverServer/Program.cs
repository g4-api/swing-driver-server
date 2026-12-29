using System;

using Swing.DriverServer.Extensions;

const int DefaultPort = 5557;

// The other driver servers take the port the same way, so scripts can start any of them alike.
var portIndex = Array.IndexOf(args, "--port") + 1;
var hasPort = portIndex > 0 && portIndex < args.Length;
var port = hasPort && int.TryParse(args[portIndex], out var value)
    ? value
    : DefaultPort;

SwingDriverHost.WriteLogo(version: "0000.00.00.0000");

// Runs until the process is asked to stop, which also ends the applications of the open sessions.
await SwingDriverHost.NewApplication(args, url: $"http://+:{port}").RunAsync();
