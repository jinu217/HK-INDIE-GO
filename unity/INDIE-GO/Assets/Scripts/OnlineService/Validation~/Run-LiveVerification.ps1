param(
    [Parameter(Mandatory = $true)][string]$Executable,
    [ValidateSet('Escape', 'Classic', 'KillTheKing')][string]$Mode = 'Escape',
    [switch]$ActiveSkills,
    [switch]$SwapSkills,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('indiego-live-' + [Guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($SwapSkills -and !$ActiveSkills) { throw '-SwapSkills requires -ActiveSkills' }
if ($ActiveSkills -and $Mode -eq 'Classic') { throw 'Classic disables active skills' }
$exe = (Resolve-Path -LiteralPath $Executable).Path
$run = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$clients = @{}

function Start-Client([string]$role) {
    $log = Join-Path $run "$role.log"
    $arguments = @('-batchmode', '-nographics', '-noaudio', '-onlineLiveQa', $role,
        ('"{0}"' -f $run), '-onlineLiveQaMode', $Mode, '-logFile', ('"{0}"' -f $log))
    if ($ActiveSkills) { $arguments += '-onlineLiveQaSkills' }
    if ($SwapSkills) { $arguments += '-onlineLiveQaSwapSkills' }
    $clients[$role] = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) `
        -WindowStyle Hidden -PassThru -ArgumentList $arguments
    Write-Output "Started $role PID $($clients[$role].Id)"
}

function Wait-Marker([string]$marker, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while (!(Test-Path -LiteralPath (Join-Path $run $marker))) {
        foreach ($role in $clients.Keys) {
            if (Test-Path -LiteralPath (Join-Path $run "$role.fail")) { throw "$role failed" }
            if ($clients[$role].HasExited -and !(Test-Path -LiteralPath (Join-Path $run "$role.done"))) {
                throw "$role exited with code $($clients[$role].ExitCode)"
            }
        }
        if ((Get-Date) -gt $deadline) { throw "Timeout: $marker" }
        Start-Sleep -Milliseconds 500
    }
    Write-Output "Observed $marker"
}

try {
    Start-Client host
    Wait-Marker 'room.txt' 120
    Start-Client kick
    Wait-Marker 'kick-confirmed' 140
    Start-Client guest
    Wait-Marker 'host.done' 650
    Wait-Marker 'guest.done' 30
    Wait-Marker 'kick.done' 30
    Write-Output "$Mode Photon live verification passed"
} finally {
    foreach ($role in $clients.Keys) {
        $process = $clients[$role]
        if (!$process.HasExited -and !$process.WaitForExit(5000)) { Stop-Process -Id $process.Id -Force }
    }
    foreach ($name in 'room.txt', 'room.tmp') {
        $path = Join-Path $run $name
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Get-ChildItem -LiteralPath $run -Filter '*.report' | ForEach-Object {
        Write-Output $_.Name
        Get-Content -LiteralPath $_.FullName
    }
    Get-ChildItem -LiteralPath $run -Filter '*.fail' | ForEach-Object {
        Write-Output $_.Name
        Get-Content -LiteralPath $_.FullName
    }
    Write-Output "Results: $run"
}
