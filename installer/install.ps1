<#
.SYNOPSIS
  Per-user installer for SimpleMDvwr (no admin required).

.DESCRIPTION
  Install: publishes (unless -SkipBuild), copies to %LOCALAPPDATA%\Programs\SimpleMDvwr,
  creates a Start Menu shortcut, registers an entry in Programs & Features, and adds
  SimpleMDvwr to the "Open with" list for .md/.markdown. First launch offers to set default.

  Uninstall (-Uninstall): reverses all of the above. User data in
  %LOCALAPPDATA%\SimpleMDvwr (settings, WebView2 cache) is left unless -PurgeData.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File installer\install.ps1
  powershell -ExecutionPolicy Bypass -File installer\install.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [switch]$SkipBuild,
    [switch]$PurgeData
)

$ErrorActionPreference = 'Stop'

$AppName  = 'SimpleMDvwr'
$Version  = '1.0.0'
$Publisher = 'Altien'
$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\$AppName"
$DataDir    = Join-Path $env:LOCALAPPDATA $AppName
$Exe        = Join-Path $InstallDir "$AppName.exe"
$StartMenu  = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$AppName.lnk"
$UninstKey  = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppName"

function Write-Shortcut {
    $ws = New-Object -ComObject WScript.Shell
    $lnk = $ws.CreateShortcut($StartMenu)
    $lnk.TargetPath = $Exe
    $lnk.WorkingDirectory = $InstallDir
    $lnk.IconLocation = "$Exe,0"
    $lnk.Description = 'Lightweight Markdown viewer'
    $lnk.Save()
}

function Install {
    # Warn (don't block) if the required runtime is missing.
    $hasRuntime = (& dotnet --list-runtimes 2>$null) -match 'Microsoft\.WindowsDesktop\.App 10\.'
    if (-not $hasRuntime) {
        Write-Warning "The .NET 10 Desktop Runtime was not detected. SimpleMDvwr needs it to run: https://dotnet.microsoft.com/download"
    }

    $repo = Split-Path $PSScriptRoot -Parent
    $proj = Join-Path $repo "$AppName.csproj"
    $publish = Join-Path $repo "bin\Release\net10.0-windows\win-x64\publish"

    if (-not $SkipBuild) {
        Write-Host "Publishing $AppName..."
        & dotnet publish $proj -c Release -r win-x64 | Out-Null
    }
    if (-not (Test-Path (Join-Path $publish "$AppName.exe"))) {
        throw "Publish output not found at $publish. Run without -SkipBuild, or publish first."
    }

    Write-Host "Installing to $InstallDir"
    New-Item -ItemType Directory -Force $InstallDir | Out-Null
    Copy-Item "$publish\*" $InstallDir -Recurse -Force
    Copy-Item $PSCommandPath (Join-Path $InstallDir 'install.ps1') -Force  # for uninstall

    Write-Shortcut

    $size = [int]((Get-ChildItem -Recurse $InstallDir | Measure-Object Length -Sum).Sum / 1KB)
    $uninstallCmd = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\install.ps1`" -Uninstall"
    New-Item -Path $UninstKey -Force | Out-Null
    Set-ItemProperty $UninstKey DisplayName     $AppName
    Set-ItemProperty $UninstKey DisplayVersion  $Version
    Set-ItemProperty $UninstKey Publisher       $Publisher
    Set-ItemProperty $UninstKey InstallLocation $InstallDir
    Set-ItemProperty $UninstKey DisplayIcon     $Exe
    Set-ItemProperty $UninstKey UninstallString $uninstallCmd
    Set-ItemProperty $UninstKey QuietUninstallString $uninstallCmd
    Set-ItemProperty $UninstKey EstimatedSize   $size -Type DWord
    Set-ItemProperty $UninstKey NoModify 1 -Type DWord
    Set-ItemProperty $UninstKey NoRepair 1 -Type DWord

    # Add to "Open with" (silent). First launch offers to set as default.
    & $Exe --register-quiet

    Write-Host "Installed. Launch from the Start Menu, or open any .md file." -ForegroundColor Green
}

function Remove-Item-Safe([string]$path) {
    if ($path -and (Test-Path $path)) { Remove-Item $path -Recurse -Force -ErrorAction SilentlyContinue }
}

function Uninstall {
    Write-Host "Uninstalling $AppName..."
    if (Test-Path $Exe) { try { & $Exe --unregister } catch { } }  # remove file association
    Remove-Item-Safe $StartMenu
    if (Test-Path $UninstKey) { Remove-Item $UninstKey -Recurse -Force -ErrorAction SilentlyContinue }
    Remove-Item-Safe $InstallDir
    if ($PurgeData) { Remove-Item-Safe $DataDir }
    Write-Host "Uninstalled." -ForegroundColor Green
}

if ($Uninstall) { Uninstall } else { Install }
