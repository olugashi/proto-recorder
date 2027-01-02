# Installs the setup file, uses the installed program and uninstalls it.
# Usage: pwsh build/test-installer.ps1 <setup file> <file baseline.binpb of an ICD>
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Icd)
$ErrorActionPreference = 'Stop'

function Assert($condition, $message) {
    if (-not $condition) { throw "Failed: $message" }
    Write-Host "OK: $message"
}

$app = Join-Path $env:LOCALAPPDATA 'Programs\ProtoRecorder'
$data = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid())
$silent = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'proto-recorder\proto-recorder.lnk'

$process = Start-Process $Setup -ArgumentList $silent -Wait -PassThru
Assert ($process.ExitCode -eq 0) 'the setup finished'
Assert (Test-Path "$app\ProtoRecorder.exe") 'the program is installed for the current user'
Assert (Test-Path $shortcut) 'the Start menu has a shortcut'

# Only Windows itself stays on the PATH, as on a computer without .NET.
$env:PATH = "$env:SystemRoot\System32;$env:SystemRoot"
$env:DOTNET_ROOT = ''
$url = 'http://127.0.0.1:5124'
# Another folder, because a shortcut does not start the program in its own one.
$start = @{ FilePath = "$app\ProtoRecorder.exe"; ArgumentList = '--urls', 'http://127.0.0.1:5124', '--Browser', 'false', '--DataFolder', $data; WorkingDirectory = $env:SystemRoot; PassThru = $true }

$server = Start-Process @start
try {
    $page = $null
    for ($i = 0; $i -lt 60 -and -not $page; $i++) {
        try { $page = Invoke-WebRequest $url -UseBasicParsing } catch { Start-Sleep 1 }
    }
    Assert ($page.Content -match '<div id="root">') 'the start page opens'
    $listening = @(Get-NetTCPConnection -State Listen -OwningProcess $server.Id | Select-Object -ExpandProperty LocalAddress -Unique)
    Assert ("$listening" -eq '127.0.0.1') 'only this computer can connect'
    Invoke-RestMethod "$url/api/icd?name=Bakery&version=1.0.0" -Method Put -InFile $Icd -ContentType 'application/octet-stream' | Out-Null
    Assert ((Invoke-RestMethod "$url/api/icd").name -eq 'Bakery') 'an ICD is loaded'

    $second = Start-Process @start
    Assert ($second.WaitForExit(30000)) 'a second start only opens the running program'
}
finally {
    Stop-Process $server
    $server.WaitForExit()
}

$process = Start-Process "$app\unins000.exe" -ArgumentList $silent -Wait -PassThru
for ($i = 0; $i -lt 30 -and (Test-Path "$app\ProtoRecorder.exe"); $i++) { Start-Sleep 1 }
Assert (-not (Test-Path "$app\ProtoRecorder.exe")) 'the program is uninstalled'
Assert (Test-Path "$data\icd.json") 'the data stays'
