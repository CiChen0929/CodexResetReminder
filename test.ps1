$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1"
foreach ($flag in '--self-test','--quota-test','--standby-quota-test','--alarm-test','--notice-test','--volume-test','--wake-test','--lock-test','--power-test','--regress','--update-test','--icon-test') {
    $proc = Start-Process -FilePath "$PSScriptRoot\bin\CodexResetReminder.exe" -ArgumentList $flag -WindowStyle Hidden -Wait -PassThru
    if ($proc.ExitCode -ne 0) { throw "$flag failed with exit code $($proc.ExitCode)" }
    Write-Output "PASS $flag"
}
