<#
  Claude Notifier launcher.
    ClaudeNotifier.ps1            start the notifier in the background (no-op if it is already running)
    ClaudeNotifier.ps1 -Show      same, or open the card if it is already running (desktop shortcut)
    ClaudeNotifier.ps1 -Install   build, add the Claude Code hooks to ~/.claude/settings.json and start
  The C# source is compiled with the .NET Framework compiler (csc) into a DLL that is
  loaded from memory; no Python or extra runtime needed.
#>
param([switch]$Detached, [switch]$Install, [switch]$Build, [switch]$Show)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$dataDir = Join-Path $env:USERPROFILE '.claude\notifier'
$binDir = Join-Path $dataDir 'bin'
$dll = Join-Path $binDir 'ClaudeNotifier.dll'
$src = Join-Path $base 'ClaudeNotifier.cs'

function Test-Running {
    $m = $null
    if ([System.Threading.Mutex]::TryOpenExisting('Local\ClaudeNotifierGui', [ref]$m)) { $m.Dispose(); return $true }
    return $false
}

function Build-Notifier {
    New-Item -ItemType Directory -Force $binDir | Out-Null
    if ((Test-Path $dll) -and ((Get-Item $src).LastWriteTimeUtc -le (Get-Item $dll).LastWriteTimeUtc)) { return }
    $csc = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
    $log = Join-Path $binDir 'build.log'
    $wpf = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
    & $csc -nologo -target:library -optimize -out:"$dll" `
        -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Web.Extensions.dll `
        -r:"$wpf\UIAutomationClient.dll" -r:"$wpf\UIAutomationTypes.dll" -r:"$wpf\WindowsBase.dll" "$src" *> $log
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, see $log" }
}

function Import-Notifier {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing, System.Web.Extensions, UIAutomationClient, UIAutomationTypes, WindowsBase
    [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
}

function Start-Detached {
    # Started through WMI so it outlives the process (e.g. a Claude Code hook) that launched it;
    # conhost --headless keeps the console hidden.
    $ps = Join-Path $PSHOME 'powershell.exe'
    $cmd = "`"$env:WINDIR\System32\conhost.exe`" --headless `"$ps`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -Detached"
    Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmd } | Out-Null
}

if ($Build) { Build-Notifier; Write-Output "Built $dll"; exit 0 }

if ($Install) {
    Build-Notifier
    Import-Notifier
    $settings = [ClaudeNotifier.Installer]::Install($base)
    Write-Output "Hooks written to $settings"
    if (-not (Test-Running)) { Start-Detached }
    exit 0
}

if (Test-Running) {
    if ($Show) {
        # desktop shortcut while it is already running: open the card
        try {
            $cfg = Get-Content (Join-Path $dataDir 'config.json') -Raw | ConvertFrom-Json
            Invoke-WebRequest -UseBasicParsing -Method Post -TimeoutSec 3 -Body '{}' `
                -Uri "http://127.0.0.1:$($cfg.Port)/ui/show?k=$($cfg.Token)" | Out-Null
        } catch { }
    }
    exit 0
}
if (-not $Detached) { Start-Detached; exit 0 }

Build-Notifier
Import-Notifier
[ClaudeNotifier.Program]::Run($base)
