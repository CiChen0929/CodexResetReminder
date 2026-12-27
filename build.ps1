$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { throw 'Install .NET Framework 4.8 before building.' }
New-Item -Path "$PSScriptRoot\bin" -ItemType Directory -Force | Out-Null
& $csc /nologo /optimize+ /platform:x86 /target:winexe /reference:System.Runtime.Serialization.dll "/win32icon:$PSScriptRoot\Reminder.ico" "/resource:$PSScriptRoot\01-Variation-1.mp3,01-Variation-1.mp3" "/resource:$PSScriptRoot\02-Variation-7.mp3,02-Variation-7.mp3" "/resource:$PSScriptRoot\03-Aria.mp3,03-Aria.mp3" "/resource:$PSScriptRoot\Metal-Pipe-Falling.mp3,Metal-Pipe-Falling.mp3" "/out:$PSScriptRoot\bin\CodexResetReminder.exe" "$PSScriptRoot\Reminder.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
