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

- **Folder:** `agent/attach-x64`
- **Copyright:** Oracle and/or its affiliates, and the vendor of the JDK that the build uses
- **Licence:** GNU General Public License version 2 with the Classpath exception, in the `legal` folder of the runtime
- **Source:** [openjdk/jdk][jdk]

The runtime holds only the modules `java.base`, `jdk.attach` and `jdk.internal.jvmstat`. The build creates it with
`jlink`.

[jdk]: https://github.com/openjdk/jdk
[jemmy]: https://github.com/openjdk/jemmy-v2/tree/620836372c637f5eb36b1a5333df92eb698ed191
