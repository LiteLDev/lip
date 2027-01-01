# Installs the lip of dist/ with its Windows Installer package and runs e2e-windows-user.ps1 as a new
# standard user. With -InstallOnly, it stops once lip is installed and says the version expected.
param(
    [Parameter(Mandatory)]
    [string] $Runtime,

    [switch] $InstallOnly
)

$ErrorActionPreference = 'Stop'
$version = $env:LIP_VERSION
$name = "lip-$version-$Runtime"

# The portable archive.
$portable = Join-Path $env:RUNNER_TEMP 'portable'
Expand-Archive "dist/$name.zip" $portable
$said = (& (Join-Path $portable 'lip.exe') -v | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or $said -ne $version) {
    throw "lip -v of $name.zip says '$said' (exit code $LASTEXITCODE), not '$version'."
}
"lip -v of $name.zip says $said."

$dir = 'C:\e2e'
New-Item -ItemType Directory $dir | Out-Null
Copy-Item "dist/$name.msi", '.github/scripts/e2e-server.sh', '.github/scripts/e2e-windows-user.ps1' $dir
icacls $dir /grant 'Users:(OI)(CI)F' | Out-Null

# Windows Server, unlike Windows 10 and 11, lets only administrators run a Windows
# Installer package by default (the policy DisableMSI).
$policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer'
New-Item -Force $policy | Out-Null
Set-ItemProperty $policy DisableMSI 0 -Type DWord

# The runner has the Visual C++ runtime installed for the system. Mark it uninstalled so
# lip installs it for the user, as on a Windows machine without it.
foreach ($view in 'Registry64', 'Registry32') {
    $key = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', $view).OpenSubKey(
        'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', $true)
    if ($key) {
        $key.SetValue('Installed', 0, 'DWord')
        $key.Close()
    }
}

$password = ConvertTo-SecureString ('Pw-' + [guid]::NewGuid().ToString('N') + '!a1') -AsPlainText -Force
New-LocalUser -Name player -Password $password | Out-Null
$credential = New-Object PSCredential('player', $password)
$mode = if ($InstallOnly) { 'install' } else { 'server' }
# Not -Wait, which also waits for every process that this one leaves behind.
$p = Start-Process powershell -Credential $credential -LoadUserProfile -PassThru `
    -WorkingDirectory $dir -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', `
    '-File', "$dir\e2e-windows-user.ps1", "$dir\$name.msi", $dir, $version, $mode
# Caches the process handle, without which ExitCode is lost once the process exits.
$null = $p.Handle

$log = "$dir\out.txt"
$script:shown = 0
function Show-Log([bool] $All) {
    if (-not (Test-Path $log)) { return }
    try {
        $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite, Delete')
        try { $text = [IO.StreamReader]::new($stream).ReadToEnd() } finally { $stream.Dispose() }
    }
    catch [IO.IOException] { return }
    $end = if ($All) { $text.Length } else { $text.LastIndexOf("`n") + 1 }
    if ($end -gt $script:shown) {
        [Console]::Out.Write($text.Substring($script:shown, $end - $script:shown))
        $script:shown = $end
    }
}

# Longer than the deadlines of e2e-windows-user.ps1 and e2e-server.sh together.
$deadline = (Get-Date).AddMinutes(32)
while (-not $p.WaitForExit(2000)) {
    Show-Log $false
    if ((Get-Date) -gt $deadline) {
        & taskkill.exe /PID $p.Id /T /F
        Show-Log $true
        throw 'The test as a standard user did not end within 32 minutes.'
    }
}
Show-Log $true
if ($p.ExitCode -ne 0) {
    throw "The test as a standard user exited with $($p.ExitCode)."
}
