$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { throw 'Install .NET Framework 4.8 before building.' }
New-Item -Path "$PSScriptRoot\bin" -ItemType Directory -Force | Out-Null
& $csc /nologo /optimize+ /platform:x86 /target:winexe "/out:$PSScriptRoot\bin\CodexResetReminder.exe" "$PSScriptRoot\Reminder.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
