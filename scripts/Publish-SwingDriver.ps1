<#
.SYNOPSIS
    Publishes the Swing driver, the inspector and the simulator, and packs each one into a zip file.

.DESCRIPTION
    Publishes the driver and the inspector for 64-bit Windows with the agent next to them. Both need the .NET 10
    runtime on the target machine and no Java. The simulator is one jar and needs Java 8 or newer.

    Every zip file contains the licence and the third-party notices. The script writes only below artifacts\publish
    and artifacts\packages, and empties these two folders first.

.PARAMETER Version
    The version in the names of the zip files. Defaults to 0.0.0.0, which marks a local build.

.PARAMETER Configuration
    The build configuration.

.EXAMPLE
    .\scripts\Publish-SwingDriver.ps1

    Writes the three zip files to artifacts\packages.

.INPUTS
    None. The script does not read pipeline input.

.OUTPUTS
    System.IO.FileInfo. One object per zip file.

.NOTES
    Runs on Windows PowerShell 5.1 and on pwsh. Run Build-SwingAgent.ps1 first.
#>
#Requires -Version 5.1
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter()]
    [ValidatePattern('^\d+(\.\d+){3}$')]
    [string]$Version = '0.0.0.0',

    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

Set-StrictMode -Version 3.0

# A failed step must stop the script, so an incomplete folder is never packed.
$ErrorActionPreference = 'Stop'

$rootPath = Split-Path -Path $PSScriptRoot -Parent
$artifactsPath = Join-Path -Path $rootPath -ChildPath 'artifacts'
$agentPath = Join-Path -Path $artifactsPath -ChildPath 'agent'
$simulatorPath = Join-Path -Path $artifactsPath -ChildPath 'simulator\swing-simulator.jar'
$publishPath = Join-Path -Path $artifactsPath -ChildPath 'publish'
$packagesPath = Join-Path -Path $artifactsPath -ChildPath 'packages'

# The projects build without the agent, so a missing one shows only when a user starts a session.
$requiredPaths = @(
    (Join-Path -Path $agentPath -ChildPath 'swing-agent.jar'),
    (Join-Path -Path $agentPath -ChildPath 'jemmy-LICENSE.txt'),
    (Join-Path -Path $agentPath -ChildPath 'attach-x64\bin\java.exe'),
    $simulatorPath
)
foreach ($requiredPath in $requiredPaths) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        $message = "'$requiredPath' is missing. Run scripts\Build-SwingAgent.ps1 first."
        throw [System.IO.FileNotFoundException]::new($message)
    }
}

# Start empty, so a file that an earlier version published is not packed again.
foreach ($outputPath in @($publishPath, $packagesPath)) {
    if (Test-Path -LiteralPath $outputPath) {
        Remove-Item -LiteralPath $outputPath -Recurse -Force
    }

    New-Item -ItemType Directory -Path $outputPath | Out-Null
}

$applications = @(
    @{ Name = 'Swing.DriverServer'; Suffix = '-win-x64' },
    @{ Name = 'Swing.DriverServer.Inspector'; Suffix = '-win-x64' },
    @{ Name = 'Swing.DriverServer.Simulator'; Suffix = '' }
)

foreach ($application in $applications) {
    $name = $application.Name
    $targetPath = Join-Path -Path $publishPath -ChildPath $name

    if ($name -eq 'Swing.DriverServer.Simulator') {
        # The simulator is a finished jar and no .NET project.
        New-Item -ItemType Directory -Path $targetPath | Out-Null
        Copy-Item -LiteralPath $simulatorPath -Destination $targetPath
    }
    else {
        $projectPath = Join-Path -Path $rootPath -ChildPath "src\$name\$name.csproj"
        $publishArguments = @(
            'publish', $projectPath, '--configuration', $Configuration, '--runtime', 'win-x64',
            '--self-contained', 'false', '--output', $targetPath
        )
        & dotnet @publishArguments | Out-Host

        if ($LASTEXITCODE -ne 0) {
            $message = "The publish of '$name' failed with exit code $LASTEXITCODE."
            throw [System.InvalidOperationException]::new($message)
        }
    }

    # The licences ask for their text next to every copy.
    foreach ($noticeName in @('LICENSE', 'THIRD-PARTY-NOTICES.md')) {
        Copy-Item -LiteralPath (Join-Path -Path $rootPath -ChildPath $noticeName) -Destination $targetPath
    }

    # The licences of the .NET libraries are in the repository, because their packages do not copy them.
    Copy-Item -LiteralPath (Join-Path -Path $rootPath -ChildPath 'licenses') -Destination $targetPath -Recurse -Force

    $packagePath = Join-Path -Path $packagesPath -ChildPath "$name.$Version$($application.Suffix).zip"
    Compress-Archive -Path (Join-Path -Path $targetPath -ChildPath '*') -DestinationPath $packagePath
    Get-Item -LiteralPath $packagePath
}
