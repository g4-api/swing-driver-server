# G4.Swing.Agents

Starts a Java Swing application or attaches to a running one, controls it, and records what the user does. It works
with Java 8 to 25 on Windows, Linux and Mac.

## Record an application

```csharp
using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

var host = new SwingApplicationHost(new SwingAgentSettings());
var options = new SwingAttachOptionsModel { ProcessId = 4711 };
var timeout = TimeSpan.FromSeconds(30);

await using var application = await host.ConnectApplicationAsync(options, timeout, CancellationToken.None);
application.Agent.StepRecorded += (_, e) => Console.WriteLine($"{e.Step.Name} {e.Step.Locators[0]}");
await application.Agent.InvokeAsync<object>(
    SwingAgentMethods.Record,
    new { enabled = true },
    timeout,
    CancellationToken.None
);
```

1. A step names the G4 action that repeats it, such as `InvokeClick`.
2. Every locator found only this control at the moment of the recording. The first one is the most stable.
3. The text of a password field never leaves the application; the step holds `***`.

## Attach needs a Java runtime

The build copies the agent into the folder `agent` next to your program. To attach to a running application, the
package also needs a Java runtime with the module `jdk.attach`. Set it with `SwingAgentSettings.AttachRuntime`, or
put it into `agent/attach`. The downloads of the
[Swing driver](https://github.com/g4-api/swing-driver-server/releases) contain a small one for every system. Starting
an application needs no such runtime.

## Licences

The package contains [Jemmy](https://github.com/openjdk/jemmy-v2) without changes. Its licence and the exact source are
in the folder `agent`.
