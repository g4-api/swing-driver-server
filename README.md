# Swing Driver Server

Swing Driver Server is a W3C WebDriver server for Java Swing applications. It follows the protocol of the G4
[UIA driver server](https://github.com/g4-api/uia-driver-server) and
[SAP driver server](https://github.com/g4-api/sap-driver-server), and drives Swing from inside the application with
[Jemmy v2](https://github.com/openjdk/jemmy-v2).

It starts an application or attaches to a running one. Clicks and keys go straight to the controls, so the mouse stays
free and the window can be in the background.

## Contents

1. [Requirements](#requirements)
2. [Download a release](#download-a-release)
3. [Build and run](#build-and-run)
4. [Create a session](#create-a-session)
5. [Find controls](#find-controls)
6. [Settings](#settings)
7. [Repository structure](#repository-structure)
8. [Tests](#tests)
9. [Further reading](#further-reading)

## Requirements

1. Windows, and an application that runs on Java 8 or newer. The tests cover Java 8, 11, 17, 21 and 25.
2. The .NET 10 runtime for the driver, and the .NET 10 Desktop Runtime for the inspector.
3. The same Windows user as the application. When the application runs as administrator, run the driver so too.

The driver accepts requests from other computers, and a session can start programs. Run it only in a network you trust.

## Download a release

The [releases page](https://github.com/g4-api/swing-driver-server/releases) has three files for each version.

| File | Content |
| --- | --- |
| `Swing.DriverServer.<version>-win-x64.zip` | The driver, with the agent and the runtimes to attach |
| `Swing.DriverServer.Inspector.<version>-win-x64.zip` | The [inspector](docs/inspector.md) |
| `Swing.DriverServer.Simulator.<version>.zip` | The [simulator](docs/simulator.md), an application to try the driver on |

Extract the driver and run `Swing.DriverServer.exe`. It needs no Java of its own.

## Build and run

1. Build the Java parts. This needs git, network access on the first run, and a JDK 17 or newer.

    ```powershell
    .\scripts\Build-SwingAgent.ps1 -JdkPath 'C:\jdk-25'
    ```

2. Build the solution with the .NET 10 SDK.

    ```powershell
    dotnet build SwingDriverServer.slnx
    ```

3. Run the driver. The default port is `5557`.

    ```powershell
    dotnet run --project src\Swing.DriverServer -- --port 5557
    ```

4. Open `http://localhost:5557/status` to check it, or `http://localhost:5557/swagger` for the list of all routes.

To attach to 32-bit applications, also pass a 32-bit JDK with `-JdkPathX86`. The releases already contain that runtime.

## Create a session

The `swing:options` capability says what to start or where to attach. Every route works under `/` and under `/wd/hub`.

Start an application:

```json
{
    "capabilities": {
        "alwaysMatch": {
            "swing:options": {
                "app": "C:\\apps\\orders.jar",
                "arguments": ["--user", "demo"]
            }
        }
    }
}
```

Attach to a running one:

```json
{
    "capabilities": {
        "alwaysMatch": {
            "swing:options": {
                "attach": {
                    "windowTitle": "Orders"
                }
            }
        }
    }
}
```

| Option | Meaning |
| --- | --- |
| `app` | The jar or the program to start |
| `arguments` | The arguments of the application |
| `javaArguments` | The arguments of Java. They can name a class path and a main class instead of `app` |
| `javaPath` | The Java program. The default is `java` from the search path |
| `workingDirectory` | The folder the application starts in |
| `attach` | The application to attach to: `processId`, `mainClass` or `windowTitle` |
| `startTimeout` | The time for the start in milliseconds |
| `realInput` | `true` uses the real mouse and keyboard |

1. `GET /swing/applications` lists the running Swing applications.
2. When you delete the session, the driver closes the application only if it started it.
3. Java 21 and newer print a warning when an agent attaches. Starting the application through the driver avoids it.

## Find controls

| Strategy | Example |
| --- | --- |
| `xpath` | `//JButton[@text='Save']` |
| `css selector` | `#save` |
| `id` | `save`, the name that the developer gave the control |
| `tag name` | `JButton` |

XPath locators use XPath 3.1, so `//JButton[matches(@text, '^Save')]` works. [Locators](docs/locators.md) has the rules
and more examples.

`GET /session/{session}/source` returns the tree of controls as XML. Cells of tables, nodes of trees and entries of lists
are elements too. [Swing controls](docs/controls.md) describes them, and the routes for menus, files and allowed methods.

## Settings

The settings are in `appsettings.json` next to the program.

| Setting | Default | Meaning |
| --- | --- | --- |
| `SwingDriver:CommandTimeoutMilliseconds` | `30000` | The time one command may take |
| `SwingDriver:StartTimeoutMilliseconds` | `60000` | The time an application may take to start |
| `SwingAgent:AgentDirectory` | `agent` | The folder with the jars of the agent |
| `SwingAgent:AttachRuntimeX64` | `attach-x64` in the agent folder | The Java that attaches to 64-bit applications |
| `SwingAgent:AttachRuntimeX86` | `attach-x86` in the agent folder | The Java that attaches to 32-bit applications |

## Repository structure

| Path | Content |
| --- | --- |
| `SwingDriverServer.slnx` | The solution |
| `src/` | The driver, its libraries and the inspector |
| `tests/` | The tests |
| `java/` | The agent, the attach helper, the simulator and the test application |
| `scripts/` | The Java build and the packaging |
| `docs/` | The guides |

## Tests

```powershell
$env:SWING_DRIVER_JDKS = 'C:\jdks'
dotnet test SwingDriverServer.slnx
```

The live tests need the JDK folder that [the simulator guide](docs/simulator.md#run-the-tests) describes, and skip
themselves without it. GitHub runs all of them on every push to `development` and on every pull request. A push to
`main` also publishes a release.

## Further reading

1. [Swing controls](docs/controls.md)
2. [Swing Inspector](docs/inspector.md)
3. [Swing Simulator](docs/simulator.md)
4. [Endpoints](docs/endpoints.md)
5. [Troubleshooting](docs/troubleshooting.md)
6. [Third-party notices](THIRD-PARTY-NOTICES.md)
