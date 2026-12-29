<#
.SYNOPSIS
    Builds the Java parts of the Swing driver: the agent, Jemmy, the attach helper, the simulator and the test
    application.

.DESCRIPTION
    Compiles the sources below java for Java 8 and writes the result to artifacts\agent. Jemmy is fetched from the
    archived openjdk/jemmy-v2 repository at one fixed commit, compiled without a change and packed into its own jar
    with its licence. The attach helper gets a small Java runtime, so the target machine needs no JDK.

    The script writes only below java\build and artifacts and changes no setting of the machine.

.PARAMETER JdkPath
    The JDK that compiles; version 17 or newer, with the architecture of this machine. Defaults to the JAVA_HOME environment variable.

.PARAMETER JdkPathX86
    A 32-bit JDK for Windows; version 13 or newer. It gives the attach helper a second runtime, which attaches to 32-bit
    applications. Without it the driver needs a configured 32-bit runtime for them.

.PARAMETER Force
    Builds Jemmy and the runtimes again, also when they are up to date.

.PARAMETER SkipRuntime
    Leaves out the Java runtimes of the attach helper. The driver then needs a configured runtime to attach.

.EXAMPLE
    .\scripts\Build-SwingAgent.ps1 -JdkPath 'C:\jdk-25'

    Builds everything with the given JDK, without a runtime for 32-bit applications.

.EXAMPLE
    .\scripts\Build-SwingAgent.ps1 -JdkPath 'C:\jdk-25' -JdkPathX86 'C:\jdk-17-x86'

    Builds everything, as a release does.

.INPUTS
    None. The script does not read pipeline input.

.OUTPUTS
    System.IO.FileInfo. One object per jar.

.NOTES
    Runs on Windows PowerShell 5.1, and on pwsh on Windows, Linux and Mac. The first run needs git and network access to github.com.
#>
#Requires -Version 5.1
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$JdkPath,

    [Parameter()]
    [ValidateNotNullOrEmpty()]
    [string]$JdkPathX86,

    [Parameter()]
    [switch]$Force,

    [Parameter()]
    [switch]$SkipRuntime
)

Set-StrictMode -Version 3.0

# A failed step must stop the build, so an old jar is never taken for a new one.
$ErrorActionPreference = 'Stop'

# Jemmy is archived. The commit identifies the exact source, because git derives it from the content.
$jemmyCommit = '620836372c637f5eb36b1a5333df92eb698ed191'
$jemmyRepository = 'https://github.com/openjdk/jemmy-v2.git'

$rootPath = Split-Path -Path $PSScriptRoot -Parent
$sourceRootPath = Join-Path -Path $rootPath -ChildPath 'java'
$buildPath = Join-Path -Path $sourceRootPath -ChildPath 'build'
$artifactsPath = Join-Path -Path $rootPath -ChildPath 'artifacts'
$agentPath = Join-Path -Path $artifactsPath -ChildPath 'agent'
$fixturePath = Join-Path -Path $artifactsPath -ChildPath 'fixture'
$simulatorPath = Join-Path -Path $artifactsPath -ChildPath 'simulator'
$jemmyPath = Join-Path -Path $buildPath -ChildPath 'jemmy-source'

function Invoke-NativeTool {
    <#
    .SYNOPSIS
        Runs a program and fails when the program fails.

    .PARAMETER Path
        The program.

    .PARAMETER ArgumentList
        The arguments of the program.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$Path,

        [Parameter(Mandatory = $true)]
        [string[]]$ArgumentList
    )

    # git and javac write progress to the error stream, which Windows PowerShell can turn into a failure under
    # 'Stop'. The exit code alone decides.
    $ErrorActionPreference = 'Continue'
    & $Path @ArgumentList | Out-Host
    $exitCode = $LASTEXITCODE

    if ($exitCode -ne 0) {
        $message = "'$Path' failed with exit code $exitCode."
        throw [System.InvalidOperationException]::new($message)
    }
}

function Remove-BuildDirectory {
    <#
    .SYNOPSIS
        Removes one directory of an earlier build.

    .PARAMETER Path
        The directory. It must lie below java\build or artifacts.
    #>
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$Path
    )

    # Refuse every path outside the two output folders, so a wrong value cannot remove a source.
    $target = [System.IO.Path]::GetFullPath($Path)
    $isOwned = $false
    foreach ($ownedPath in @($buildPath, $artifactsPath)) {
        $prefix = [System.IO.Path]::GetFullPath($ownedPath) + [System.IO.Path]::DirectorySeparatorChar
        if ($target.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
            $isOwned = $true
        }
    }

    if (-not $isOwned) {
        $message = "'$target' is not a build output."
        throw [System.InvalidOperationException]::new($message)
    }

    if ((Test-Path -LiteralPath $target) -and $PSCmdlet.ShouldProcess($target, 'Remove')) {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}

function Save-JemmySource {
    <#
    .SYNOPSIS
        Fetches the pinned commit of Jemmy, unless it is already there, and verifies it.

    .PARAMETER Path
        The folder for the source.

    .PARAMETER Commit
        The commit to fetch and verify.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$Path,

        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$Commit
    )

    # Fetch by commit, so a moved branch or tag cannot change what is built. Line endings stay as published.
    if (-not (Test-Path -LiteralPath (Join-Path -Path $Path -ChildPath '.git'))) {
        New-Item -ItemType Directory -Path $Path -Force | Out-Null
        Invoke-NativeTool -Path 'git' -ArgumentList @('-C', $Path, 'init', '--quiet')
        Invoke-NativeTool -Path 'git' -ArgumentList @('-C', $Path, 'config', 'core.autocrlf', 'false')
        Invoke-NativeTool -Path 'git' -ArgumentList @(
            '-C', $Path, '-c', 'credential.helper=', 'fetch', '--quiet', '--depth', '1', $jemmyRepository, $Commit
        )
        Invoke-NativeTool -Path 'git' -ArgumentList @('-C', $Path, 'checkout', '--quiet', '--detach', 'FETCH_HEAD')
    }

    # Check the commit and the working copy, because the notices promise an unmodified Jemmy.
    $actualCommit = & git -C $Path rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $actualCommit -ne $Commit) {
        $message = "The Jemmy source in '$Path' is at '$actualCommit' and not at '$Commit'. Remove the folder and retry."
        throw [System.InvalidOperationException]::new($message)
    }

    $changes = @(& git -C $Path status --porcelain)
    if ($LASTEXITCODE -ne 0 -or $changes.Count -gt 0) {
        $message = "The Jemmy source in '$Path' was changed. Remove the folder and retry."
        throw [System.InvalidOperationException]::new($message)
    }
}

function New-JavaArchive {
    <#
    .SYNOPSIS
        Compiles one source folder and packs it into a jar.

    .PARAMETER Name
        The name of the build folder for the classes.

    .PARAMETER SourcePath
        The folder with the Java sources. Other files in it are packed as resources.

    .PARAMETER ArchivePath
        The jar to write.

    .PARAMETER CompilerArgument
        The options of the compiler.

    .PARAMETER Manifest
        The lines of the manifest.

    .PARAMETER ExtraFile
        More files for the META-INF folder of the jar.
    #>
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$Name,

        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$SourcePath,

        [Parameter(Mandatory = $true)]
        [ValidateNotNullOrEmpty()]
        [string]$ArchivePath,

        [Parameter(Mandatory = $true)]
        [string[]]$CompilerArgument,

        [Parameter()]
        [string[]]$Manifest = @(),

        [Parameter()]
        [string[]]$ExtraFile = @()
    )

    if (-not $PSCmdlet.ShouldProcess($ArchivePath, 'Build')) {
        return
    }

    # Start from an empty folder, so a class whose source is gone does not stay in the jar.
    $classesPath = Join-Path -Path $buildPath -ChildPath "classes-$Name"
    Remove-BuildDirectory -Path $classesPath
    $metadataPath = Join-Path -Path $classesPath -ChildPath 'META-INF'
    New-Item -ItemType Directory -Path $metadataPath -Force | Out-Null

    # Pass the sources through a file, because the list of Jemmy is longer than a command line may be.
    $files = @(Get-ChildItem -LiteralPath $SourcePath -Recurse -File)
    $sources = @($files | Where-Object { $_.Extension -eq '.java' -and $_.Name -ne 'module-info.java' })
    $lines = @($sources | ForEach-Object { '"' + $_.FullName.Replace('\', '/') + '"' })
    $listPath = Join-Path -Path $buildPath -ChildPath "sources-$Name.txt"
    [System.IO.File]::WriteAllLines($listPath, [string[]]$lines)
    $outputArguments = @('-encoding', 'UTF-8', '-d', $classesPath, "@$listPath")
    Invoke-NativeTool -Path $compilerPath -ArgumentList ($CompilerArgument + $outputArguments)

    # Jemmy reads its version and its timeouts from files next to its classes.
    foreach ($resource in @($files | Where-Object { $_.Extension -ne '.java' })) {
        $relativePath = $resource.FullName.Substring($SourcePath.Length).TrimStart('\', '/')
        $targetPath = Join-Path -Path $classesPath -ChildPath $relativePath
        New-Item -ItemType Directory -Path (Split-Path -Path $targetPath -Parent) -Force | Out-Null
        Copy-Item -LiteralPath $resource.FullName -Destination $targetPath
    }

    foreach ($file in $ExtraFile) {
        Copy-Item -LiteralPath $file -Destination $metadataPath
    }

    # Fix the date, so the same source and compiler give the same jar.
    $manifestPath = Join-Path -Path $buildPath -ChildPath "manifest-$Name.txt"
    [System.IO.File]::WriteAllLines($manifestPath, [string[]]$Manifest)
    Invoke-NativeTool -Path $archiverPath -ArgumentList @(
        '--create', '--file', $ArchivePath, '--manifest', $manifestPath, '--date', '2026-01-01T00:00:00Z',
        '-C', $classesPath, '.'
    )

    Get-Item -LiteralPath $ArchivePath
}

# Name the missing piece and the way to give it, because the JDK is not part of the repository.
if ([string]::IsNullOrEmpty($JdkPath)) {
    $JdkPath = $env:JAVA_HOME
}
$programSuffix = ''
if ([System.IO.Path]::DirectorySeparatorChar -eq '\') {
    $programSuffix = '.exe'
}
$compilerPath = "javac$programSuffix"
if (-not [string]::IsNullOrEmpty($JdkPath)) {
    $compilerPath = Join-Path -Path $JdkPath -ChildPath "bin/javac$programSuffix"
}
if (-not (Test-Path -LiteralPath $compilerPath -PathType Leaf)) {
    $message = "No JDK was found in '$JdkPath'. Give the folder of a JDK 17 or newer with -JdkPath."
    throw [System.IO.FileNotFoundException]::new($message)
}
$archiverPath = Join-Path -Path $JdkPath -ChildPath "bin/jar$programSuffix"

New-Item -ItemType Directory -Path $buildPath, $agentPath, $fixturePath, $simulatorPath -Force | Out-Null
Save-JemmySource -Path $jemmyPath -Commit $jemmyCommit

# Ship the licence and the origin of Jemmy both inside its jar and next to it.
$licencePath = Join-Path -Path $agentPath -ChildPath 'jemmy-LICENSE.txt'
$originPath = Join-Path -Path $agentPath -ChildPath 'jemmy-SOURCE.txt'
$originLines = @(
    'Jemmy v2, unmodified. Copyright (c) Oracle and/or its affiliates.',
    'Licence: GNU General Public License version 2 with the Classpath exception, see jemmy-LICENSE.txt.',
    "Source: https://github.com/openjdk/jemmy-v2/tree/$jemmyCommit"
)
# The origin file names the commit and is written last, so it proves that the jar next to it is complete.
$jemmyArchivePath = Join-Path -Path $agentPath -ChildPath 'jemmy.jar'
$isJemmyCurrent = -not $Force -and (Test-Path -LiteralPath $jemmyArchivePath) -and
    (Test-Path -LiteralPath $originPath) -and
    [System.IO.File]::ReadAllText($originPath).Contains($jemmyCommit)
Copy-Item -LiteralPath (Join-Path -Path $jemmyPath -ChildPath 'LICENSE') -Destination $licencePath

# Jemmy is third-party code, so its warnings are not ours to fix. Our own sources compile without a warning.
$stagedOriginPath = Join-Path -Path $buildPath -ChildPath 'jemmy-SOURCE.txt'
[System.IO.File]::WriteAllLines($stagedOriginPath, [string[]]$originLines)
$jemmyParameters = @{
    Name = 'jemmy'
    SourcePath = Join-Path -Path $jemmyPath -ChildPath 'src'
    ArchivePath = $jemmyArchivePath
    CompilerArgument = @('--release', '8', '-nowarn', '-Xlint:none')
    ExtraFile = @($licencePath, $stagedOriginPath)
}
if (-not $isJemmyCurrent) {
    New-JavaArchive @jemmyParameters
    Copy-Item -LiteralPath $stagedOriginPath -Destination $originPath
}

$strictArguments = @('--release', '8', '-Xlint:all,-options', '-Werror')
$bootstrapParameters = @{
    Name = 'bootstrap'
    SourcePath = Join-Path -Path $sourceRootPath -ChildPath 'bootstrap/src'
    ArchivePath = Join-Path -Path $agentPath -ChildPath 'swing-agent.jar'
    CompilerArgument = $strictArguments
    Manifest = @('Premain-Class: g4.swing.bootstrap.AgentBootstrap', 'Agent-Class: g4.swing.bootstrap.AgentBootstrap')
}
New-JavaArchive @bootstrapParameters

$engineParameters = @{
    Name = 'engine'
    SourcePath = Join-Path -Path $sourceRootPath -ChildPath 'engine/src'
    ArchivePath = Join-Path -Path $agentPath -ChildPath 'swing-agent-engine.jar'
    CompilerArgument = $strictArguments + @('-classpath', $jemmyArchivePath)
}
New-JavaArchive @engineParameters

# The attach interface is no part of the Java 8 platform, so --release cannot be used for this one jar.
$attachParameters = @{
    Name = 'attach'
    SourcePath = Join-Path -Path $sourceRootPath -ChildPath 'attach/src'
    ArchivePath = Join-Path -Path $agentPath -ChildPath 'swing-attach.jar'
    CompilerArgument = @('-source', '8', '-target', '8', '-Xlint:-options')
    Manifest = @('Main-Class: g4.swing.attach.AttachMain')
}
New-JavaArchive @attachParameters

$fixtureParameters = @{
    Name = 'fixture'
    SourcePath = Join-Path -Path $sourceRootPath -ChildPath 'fixture/src'
    ArchivePath = Join-Path -Path $fixturePath -ChildPath 'swing-fixture.jar'
    CompilerArgument = $strictArguments
    Manifest = @('Main-Class: g4.swing.fixture.Main')
}
New-JavaArchive @fixtureParameters

$simulatorParameters = @{
    Name = 'simulator'
    SourcePath = Join-Path -Path $sourceRootPath -ChildPath 'simulator/src'
    ArchivePath = Join-Path -Path $simulatorPath -ChildPath 'swing-simulator.jar'
    CompilerArgument = $strictArguments
    Manifest = @('Main-Class: g4.swing.simulator.Simulator')
}
New-JavaArchive @simulatorParameters

# Attaching needs a runtime of the same architecture as the application, so each JDK gives one.
$runtimes = @(@{ Folder = 'attach'; JdkPath = $JdkPath })
if (-not [string]::IsNullOrEmpty($JdkPathX86)) {
    $runtimes += @{ Folder = 'attach-x86'; JdkPath = $JdkPathX86 }
}

foreach ($runtime in $runtimes) {
    $runtimePath = Join-Path -Path $agentPath -ChildPath $runtime.Folder
    $isRuntimeCurrent = -not $Force -and (Test-Path -LiteralPath (Join-Path -Path $runtimePath -ChildPath 'release'))
    if ($SkipRuntime -or $isRuntimeCurrent) {
        continue
    }

    # Only two modules are needed to attach, which keeps the runtime small.
    Remove-BuildDirectory -Path $runtimePath
    Invoke-NativeTool -Path (Join-Path -Path $runtime.JdkPath -ChildPath "bin/jlink$programSuffix") -ArgumentList @(
        '--add-modules', 'java.base,jdk.attach', '--strip-java-debug-attributes', '--no-header-files', '--no-man-pages',
        '--output', $runtimePath
    )
}
