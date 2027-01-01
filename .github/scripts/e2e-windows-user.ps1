# Run as a new standard user, not an administrator: installs lip with its Windows Installer
# package for that user, as a double click of it does but without its dialogs, finds lip on the
# PATH of the user, as a new terminal would, checks its version, and runs e2e-server.sh with it.
#
# Usage: e2e-windows-user.ps1 MSI DIR VERSION MODE, where MSI is the package and DIR holds
# e2e-server.sh. MODE is server, or install to stop before e2e-server.sh. Writes to DIR\out.txt as
# it goes, as Start-Process -Credential shows no output.
param(
    [Parameter(Mandatory)]
    [string] $Msi,

    [Parameter(Mandatory)]
    [string] $Dir,

    [Parameter(Mandatory)]
    [string] $Version,

    [Parameter(Mandatory)]
    [ValidateSet('install', 'server')]
    [string] $Mode
)

$ErrorActionPreference = 'Stop'
$out = Join-Path $Dir 'out.txt'

function Write-Log {
    process {
        $text = "$_`r`n"
        for ($i = 0; ; $i++) {
            try { [IO.File]::AppendAllText($out, $text); return }
            catch [IO.IOException] { if ($i -ge 20) { throw }; Start-Sleep -Milliseconds 100 }
        }
    }
}

function Stop-Tree($Process) {
    $ErrorActionPreference = 'Continue'
    & taskkill.exe /PID $Process.Id /T /F 2>&1 | Out-Null
}

# Runs a program with its output in the log, and returns its exit code.
function Invoke-Logged([string] $File, [string[]] $Arguments, [int] $Seconds) {
    $stdout = Join-Path $Dir 'stdout.txt'
    $stderr = Join-Path $Dir 'stderr.txt'
    $process = Start-Process $File -ArgumentList $Arguments -NoNewWindow -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $null = $process.Handle
    $ended = $process.WaitForExit($Seconds * 1000)
    if (-not $ended) { Stop-Tree $process }
    Get-Content $stdout, $stderr -ErrorAction SilentlyContinue | Write-Log
    if (-not $ended) { throw "$File $Arguments did not exit within $Seconds seconds." }
    return $process.ExitCode
}

$lip = $null
$code = 1
try {
    whoami | Write-Log
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $env:USERPROFILE = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$sid").ProfileImagePath
    $env:HOME = $env:USERPROFILE
    $env:APPDATA = Join-Path $env:USERPROFILE 'AppData\Roaming'
    $env:LOCALAPPDATA = Join-Path $env:USERPROFILE 'AppData\Local'
    $env:TEMP = Join-Path $env:LOCALAPPDATA 'Temp'
    $env:TMP = $env:TEMP
    foreach ($directory in $env:APPDATA, $env:LOCALAPPDATA, $env:TEMP) {
        "Folder: $directory" | Write-Log
        New-Item -ItemType Directory -Force $directory | Out-Null
    }
    "LOCALAPPDATA: $env:LOCALAPPDATA" | Write-Log
    $log = Join-Path $Dir 'msi.log'
    $p = Start-Process msiexec -PassThru -ArgumentList '/i', "`"$Msi`"", '/qn', '/norestart', '/l*v', "`"$log`""
    $null = $p.Handle
    if (-not $p.WaitForExit(5 * 60 * 1000)) {
        Get-Content $log -Tail 50 -ErrorAction SilentlyContinue | Write-Log
        Stop-Tree $p
        throw 'msiexec did not exit within 5 minutes'
    }
    if ($p.ExitCode -ne 0) {
        Get-Content $log -Tail 50 | Write-Log
        throw "msiexec exited with $($p.ExitCode)"
    }

    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
        [Environment]::GetEnvironmentVariable('Path', 'User')
    $lip = (Get-Command lip -CommandType Application).Source
    "lip: $lip" | Write-Log
    if (-not $lip.StartsWith((Join-Path $env:LOCALAPPDATA 'Programs'), 'OrdinalIgnoreCase')) {
        throw "The package installed lip to $lip, not for the user."
    }

    $scheme = Get-ItemProperty 'HKCU:\Software\Classes\levimc'
    if ($scheme.'URL Protocol' -ne '') {
        throw 'The package did not register the URL scheme levimc for the user.'
    }
    $open = (Get-ItemProperty 'HKCU:\Software\Classes\levimc\shell\open\command').'(default)'
    "levimc:// opens with: $open" | Write-Log
    if ($open -ine "`"$lip`" --uri `"%1`"") {
        throw "The URL scheme levimc opens links with $open, not with $lip --uri."
    }
    if (Test-Path 'HKCU:\Software\Classes\lip') {
        throw 'The package registered the URL scheme lip.'
    }

    foreach ($ext in @('mcmodpack', 'mcmod', 'mcpack', 'mcaddon', 'mcworld')) {
        $with = Get-ItemProperty "HKCU:\Software\Classes\.$ext\OpenWithProgids"
        if ($null -eq $with."lip.$ext") {
            throw "The package did not register lip for .$ext files."
        }
        $openFile = (Get-ItemProperty "HKCU:\Software\Classes\lip.$ext\shell\open\command").'(default)'
        "lip.$ext opens with: $openFile" | Write-Log
        if ($openFile -ine "`"$lip`" --open `"%1`"") {
            throw "lip.$ext opens files with $openFile, not with $lip --open."
        }
    }

    $said = (& $lip -v | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $said -ne $Version) {
        throw "The installed lip -v says '$said' (exit code $LASTEXITCODE), not '$Version'."
    }
    "The installed lip -v says $said." | Write-Log

    if ($Mode -eq 'server') {
        $bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
        $lipPath = & $bash -c 'cygpath -u "$1"' _ $lip
        $ErrorActionPreference = 'Continue'
        & $bash (Join-Path $Dir 'e2e-server.sh') $lipPath 2>&1 | Write-Log
        $serverCode = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($serverCode -ne 0) {
            throw "e2e-server.sh exited with $serverCode"
        }

        $runtime = Join-Path $env:LOCALAPPDATA 'lip\Data\vc-runtime'
        if (-not (Get-ChildItem $runtime -Filter msvcp140.dll -Recurse)) {
            throw "lip did not install the Visual C++ runtime for the user in $runtime."
        }
        "lip installed the Visual C++ runtime for the user in $runtime." | Write-Log
    }
    $code = 0
}
catch {
    "::error::$_" | Write-Log
}
finally {
    if ($lip) {
        try {
            $stopped = Invoke-Logged $lip @('daemon', 'stop') 60
            if ($stopped -ne 0) { "lip daemon stop exited with $stopped." | Write-Log }
        }
        catch { "$_" | Write-Log }
    }
}
exit $code
