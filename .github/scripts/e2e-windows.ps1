# Builds the Windows Installer package for lip and runs e2e-windows-user.ps1 as a new standard user.
param(
    [Parameter(Mandatory)]
    [string] $Runtime
)

$ErrorActionPreference = 'Stop'

$arch = $Runtime -replace '^win-'
./cli/packaging/wix/build.ps1 -Version $env:LIP_VERSION -Arch $arch -BinDir bin -OutDir dist

$dir = 'C:\e2e'
New-Item -ItemType Directory $dir | Out-Null
Copy-Item "dist/lip-$env:LIP_VERSION-win-$arch.msi", '.github/scripts/e2e-server.sh', '.github/scripts/e2e-windows-user.ps1' $dir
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
$p = Start-Process powershell -Credential $credential -LoadUserProfile -Wait -PassThru `
    -WorkingDirectory $dir -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', `
    '-File', "$dir\e2e-windows-user.ps1", "$dir\lip-$env:LIP_VERSION-win-$arch.msi", $dir
Get-Content "$dir\out.txt"
if ($p.ExitCode -ne 0) {
    throw "The test as a standard user exited with $($p.ExitCode)."
}
