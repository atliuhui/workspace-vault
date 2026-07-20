<#
.SYNOPSIS
  Publish Workspace Vault artifacts into dist/.

.DESCRIPTION
  Runs `dotnet publish` for every publishable project under src/ and places the
  produced binaries directly into dist/<rid>/ (all executables sit side by side —
  e.g. dist/win-x64/WorkspaceVault.exe and dist/win-x64/wv.exe — sharing framework
  DLLs like WorkspaceVault.Core.dll).

  Each dist/<rid>/ folder is cleared once at the start of the RID's publish so
  stale files never leak into the produced artifact.

.PARAMETER Runtime
  One or more .NET RIDs to publish for. Defaults to the current host RID
  (win-x64 / osx-arm64 / linux-x64, etc.).

.PARAMETER Configuration
  MSBuild configuration. Defaults to Release.

.PARAMETER NoSingleFile
  Disable single-file publish (default is framework-dependent single-file; target
  machine must have the matching .NET runtime installed).

.PARAMETER SelfContained
  Bundle the .NET runtime into the output. Defaults to false — target machine is
  expected to have the .NET runtime installed. Combine with the default single-file
  mode to produce one large standalone executable.

.EXAMPLE
  # Publish for the current host into dist/<rid>/ (single-file, framework-dependent)
  ./tools/build.ps1

.EXAMPLE
  # Publish for all three supported hosts
  ./tools/build.ps1 -Runtime win-x64,osx-arm64,linux-x64

.EXAMPLE
  # Standalone build (bundles the .NET runtime, no runtime install required on target)
  ./tools/build.ps1 -SelfContained
#>
[CmdletBinding()]
param(
    [string[]] $Runtime,
    [string]   $Configuration = 'Release',
    [switch]   $NoSingleFile,
    [switch]   $SelfContained
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$srcRoot  = Join-Path $repoRoot 'src'
$distRoot = Join-Path $repoRoot 'dist'

function Resolve-HostRid {
    $info = & dotnet --info 2>$null
    foreach ($line in $info) {
        if ($line -match '^\s*RID:\s+(\S+)') { return $Matches[1] }
    }
    throw "Could not detect host RID from 'dotnet --info'."
}

if (-not $Runtime -or $Runtime.Count -eq 0) {
    $Runtime = @(Resolve-HostRid)
}

# Projects to publish: any *.csproj under src/ whose OutputType is Exe or WinExe.
$projects = Get-ChildItem -Path $srcRoot -Recurse -Filter '*.csproj' | Where-Object {
    $xml = [xml](Get-Content $_.FullName)
    $ot = $xml.Project.PropertyGroup.OutputType | Where-Object { $_ } | Select-Object -First 1
    $ot -in 'Exe','WinExe'
}

if (-not $projects) {
    throw "No publishable projects found under $srcRoot."
}

Write-Host "Repo:          $repoRoot"
Write-Host "Configuration: $Configuration"
Write-Host "Runtimes:      $($Runtime -join ', ')"
Write-Host "Projects:      $($projects.BaseName -join ', ')"
Write-Host "Single file:   $(-not $NoSingleFile)"
Write-Host "Self-contained: $([bool]$SelfContained)"
Write-Host ''

$publishProps = @()
$publishProps += "-p:SelfContained=$([bool]$SelfContained)".ToLower()
if (-not $NoSingleFile) {
    $publishProps += '-p:PublishSingleFile=true'
    $publishProps += '-p:IncludeNativeLibrariesForSelfExtract=true'
    $publishProps += '-p:DebugType=embedded'
    if ($SelfContained) {
        # Compression requires the runtime to be embedded.
        $publishProps += '-p:EnableCompressionInSingleFile=true'
    }
}

foreach ($rid in $Runtime) {
    $ridDir = Join-Path $distRoot $rid
    if (Test-Path $ridDir) {
        # Antivirus / Explorer can briefly hold onto freshly published folders
        # (especially after a previous single-file run just exited). Retry a
        # few times before giving up so a quick rebuild after `wv preview`
        # doesn't blow up.
        for ($i = 0; $i -lt 10; $i++) {
            Remove-Item -Recurse -Force $ridDir -ErrorAction SilentlyContinue
            if (-not (Test-Path $ridDir)) { break }
            Start-Sleep -Seconds 1
        }
        if (Test-Path $ridDir) {
            throw "Could not clear $ridDir — another process is holding a file there."
        }
    }
    New-Item -ItemType Directory -Path $ridDir -Force | Out-Null

    foreach ($proj in $projects) {
        Write-Host "==> Publishing $($proj.BaseName) for $rid -> $ridDir" -ForegroundColor Cyan
        # All publishable projects share the same dist/<rid>/ output folder so
        # every executable ends up alongside its siblings. Shared framework
        # DLLs (WorkspaceVault.Core.dll, etc.) simply get written twice with
        # identical bytes.
        & dotnet publish $proj.FullName `
            -c $Configuration `
            -r $rid `
            -o $ridDir `
            --nologo `
            -v minimal `
            @publishProps
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $($proj.BaseName) on $rid." }
    }

    # Prune native debug symbols that leak from unmanaged NuGet packages (Skia, HarfBuzz).
    # Managed symbols are already embedded via DebugType=embedded.
    if (-not $NoSingleFile) {
        Get-ChildItem -Path $ridDir -Filter '*.pdb' -File -ErrorAction SilentlyContinue |
            Remove-Item -Force
    }
}

Write-Host ''
Write-Host "Done. Artifacts in: $distRoot" -ForegroundColor Green
