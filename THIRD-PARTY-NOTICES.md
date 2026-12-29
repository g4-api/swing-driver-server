# Third-Party Notices

The Swing driver is licensed under the Apache License 2.0. It ships the software below under its own licence.

## Jemmy v2

- **File:** `agent/jemmy.jar`
- **Copyright:** Oracle and/or its affiliates
- **Licence:** GNU General Public License version 2 with the Classpath exception, in `agent/jemmy-LICENSE.txt`
- **Source:** [openjdk/jemmy-v2 at commit 620836372c637f5eb36b1a5333df92eb698ed191][jemmy]

Jemmy is compiled from that commit without a change and stays in a jar of its own. The script
`scripts/Build-SwingAgent.ps1` fetches the source, verifies the commit and builds the jar.

## Java Runtime for Attaching

- **Folder:** `agent/attach`, and `agent/attach-x86` on Windows
- **Copyright:** Oracle and/or its affiliates, and the vendor of the JDK that the build uses
- **Licence:** GNU General Public License version 2 with the Classpath exception, in the `legal` folder of the runtime
- **Source:** [openjdk/jdk][jdk]

The runtime holds only the modules `java.base`, `jdk.attach` and `jdk.internal.jvmstat`. The build creates it with
`jlink`.

[jdk]: https://github.com/openjdk/jdk
[jemmy]: https://github.com/openjdk/jemmy-v2/tree/620836372c637f5eb36b1a5333df92eb698ed191

## SaxonCS-HE

- **File:** `SaxonCS-HE.dll` of the driver, also of the one inside the inspector
- **Copyright:** Saxonica Limited
- **Licence:** Mozilla Public License 2.0, in `licenses/SaxonCS-HE-LICENSE.txt`
- **Source:** [SaxonCS-HE on NuGet][saxon]

The driver uses it without a change to evaluate XPath 3.1. The library `G4.Xpath.Swing` brings it.

[saxon]: https://www.nuget.org/packages/SaxonCS-HE/13.1.0

## IBM Plex

The simulator contains the fonts IBM Plex Sans Regular and SemiBold. The inspector contains IBM Plex Sans and IBM Plex
Mono. The fonts are not changed, and the agent and the driver do not use them.

1. Copyright: IBM Corp., with the reserved font name "Plex".
2. Licence: SIL Open Font License 1.1. The text is in `java/simulator/src/g4/swing/simulator/fonts/OFL.txt` and inside
   the jar of the simulator, and in `src/swing-inspector/src/renderer/fonts/OFL.txt` and inside the inspector.

## Chakra Petch

The inspector contains the fonts Chakra Petch Medium, SemiBold and Bold, without a change.

1. Copyright: The Chakra Petch Project Authors.
2. Licence: SIL Open Font License 1.1. The text is in
   `src/swing-inspector/src/renderer/fonts/ChakraPetch-OFL.txt` and inside the inspector.

## Electron and Chromium

The inspector is built with Electron, which contains Chromium and Node.js.

1. Copyright: Electron contributors, GitHub Inc., the Chromium Authors and others.
2. Licence: MIT License for Electron, in `LICENSE.electron.txt`. The licences of Chromium and its parts are in
   `LICENSES.chromium.html`. Both files are beside the inspector.

## .NET Runtime

The driver inside the inspector brings the .NET and ASP.NET Core runtimes, without a change.

1. Copyright: .NET Foundation and contributors.
2. Licence: MIT License. The source is [dotnet/runtime](https://github.com/dotnet/runtime) and
   [dotnet/aspnetcore](https://github.com/dotnet/aspnetcore).

## Font Awesome Free

The buttons of the inspector use pictures from Font Awesome Free.

1. Copyright: Fonticons, Inc.
2. Licence: [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The shapes are not changed.
