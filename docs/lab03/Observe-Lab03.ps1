[CmdletBinding()]
param(
    [string]$Executable = (Join-Path $PSScriptRoot '..\..\CoWorkly\bin\Release\net8.0-windows\CoWorkly.exe'),
    [string]$EvidenceDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$invariant = [Globalization.CultureInfo]::InvariantCulture
$Executable = (Resolve-Path -LiteralPath $Executable).Path
if (!$EvidenceDirectory) {
    $EvidenceDirectory = Join-Path ([IO.Path]::GetTempPath()) ("coworkly-lab03-" + [Guid]::NewGuid().ToString('N'))
}
$EvidenceDirectory = (New-Item -ItemType Directory -Path $EvidenceDirectory).FullName
$expectedCsv = @('seat_id,number,status', '101,"A1",Free', '102,"A2",MyBooking', '103,"A3",Busy')

function Start-Role([string]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($Executable, $Arguments)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($info)
    [pscustomobject]@{
        Process = $process
        Output = $process.StandardOutput.ReadToEndAsync()
        Errors = $process.StandardError.ReadToEndAsync()
    }
}

function Get-Sample([string]$Stage, $Role) {
    $id = $Role.Process.Id
    $process = Get-Process -Id $id -ErrorAction SilentlyContinue
    if (!$process) {
        return "SAMPLE $Stage pid=$id exited=yes exit=$($Role.Process.ExitCode)"
    }

    try {
        return [string]::Format($invariant,
            'SAMPLE {0} pid={1} threads={2} handles={3} workingMiB={4:F2} privateMiB={5:F2} cpuMs={6:F1}',
            @($Stage, $id, $process.Threads.Count, $process.HandleCount, ($process.WorkingSet64 / 1MB),
              ($process.PrivateMemorySize64 / 1MB), $process.TotalProcessorTime.TotalMilliseconds))
    }
    finally {
        $process.Dispose()
    }
}

function Assert-Observation([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}

function Close-Role($Role) {
    if ($null -eq $Role) { return }
    try {
        if (!$Role.Process.HasExited) {
            $Role.Process.Kill()
            $Role.Process.WaitForExit()
        }
    }
    finally { $Role.Process.Dispose() }
}

function Run-Scenario([string]$Scenario, [int]$ReceiverCode, [int]$SenderCode, [bool]$ExpectCsv) {
    $receiver = $null
    $sender = $null
    $pipe = 'coworkly-lab03-' + [Guid]::NewGuid().ToString('N')
    $csv = Join-Path $EvidenceDirectory "$Scenario.csv"
    $output = [Collections.Generic.List[string]]::new()
    $output.Add("=== $Scenario | pipe=$pipe ===")
    try {
        $option = if ($Scenario -eq 'peer-close') { ' close' } else { '' }
        $receiver = Start-Role ('--lab03 receive {0} "{1}"{2}' -f $pipe, $csv, $option)
        Start-Sleep -Milliseconds 650
        if ($Scenario -eq 'hold') { $output.Add((Get-Sample 'startup receiver' $receiver)) }
        $sender = Start-Role "--lab03 send $pipe $Scenario"
        if ($Scenario -eq 'hold') {
            Start-Sleep -Milliseconds 950
            $output.Add((Get-Sample 'exchange receiver' $receiver))
            $output.Add((Get-Sample 'exchange sender' $sender))
            $exists = Test-Path -LiteralPath $csv
            Assert-Observation (!$receiver.Process.HasExited -and !$sender.Process.HasExited -and !$exists) 'Expected two live processes and no CSV while the spare writer owns the pipe.'
            $output.Add("CHECK spare writer live: receiver=running sender=running csv=no")
        }

        Assert-Observation ($receiver.Process.WaitForExit(10000)) "Receiver timeout: $Scenario"
        Assert-Observation ($sender.Process.WaitForExit(10000)) "Sender timeout: $Scenario"
        if ($Scenario -eq 'hold') {
            $output.Add((Get-Sample 'after receiver' $receiver))
            $output.Add((Get-Sample 'after sender' $sender))
        }
        $received = $receiver.Output.GetAwaiter().GetResult()
        $sent = $sender.Output.GetAwaiter().GetResult()
        $errors = $receiver.Errors.GetAwaiter().GetResult() + $sender.Errors.GetAwaiter().GetResult()
        $output.AddRange([string[]](($received.Trim(), $sent.Trim() -join "`n") -split '\r?\n' | Sort-Object))
        if ($errors.Trim()) { $output.Add($errors.Trim()) }

        $status = "receiver=$($receiver.Process.ExitCode) sender=$($sender.Process.ExitCode)"
        Assert-Observation ($receiver.Process.ExitCode -eq $ReceiverCode -and $sender.Process.ExitCode -eq $SenderCode) "$Scenario unexpected exit codes: $status"
        Assert-Observation ($received -match "end=read handle=0x[0-9A-F]+ peer=$($sender.Process.Id)") "Receiver OS-reported peer differs: $Scenario"
        Assert-Observation ($sent -match "end=write handle=0x[0-9A-F]+ peer=$($receiver.Process.Id)") "Sender OS-reported peer differs: $Scenario"
        Assert-Observation ((Test-Path -LiteralPath $csv) -eq $ExpectCsv) "Unexpected output file: $Scenario"
        if ($ExpectCsv) {
            Assert-Observation (((Get-Content -LiteralPath $csv) -join "`n") -ceq ($expectedCsv -join "`n")) "CSV rows did not match: $Scenario"
            Assert-Observation ($received -match 'READ part=header requested=4 bytes=0' -and $received -match 'EOF frames=3') "EOF was not observed: $Scenario"
            $file = [IO.File]::Open($csv, 'Open', 'ReadWrite', 'None')
            $file.Dispose()
        }
        if ($Scenario -eq 'split') {
            Assert-Observation ($received -match 'READ part=payload requested=\d+ bytes=2') 'A partial payload read was not observed.'
        }
        if ($Scenario -eq 'hold') {
            Assert-Observation ($sent -match 'CLOSED primary writer spare=0x' -and $sent -match 'CLOSE spare writer') 'Spare writer lifetime was not logged.'
        }
        if ($Scenario -eq 'peer-close') {
            Assert-Observation ($received -match 'CLOSE receiver after first frame' -and $sent -match 'ERROR io: IOException') 'Unexpected peer closure behavior.'
        }
        Assert-Observation (@(Get-ChildItem -LiteralPath $EvidenceDirectory -Filter '.coworkly-*.tmp' -Force).Count -eq 0) 'Temporary CSV was not removed.'
        $output.Add("PASS $Scenario $status csv=$($ExpectCsv.ToString().ToLowerInvariant())")
    }
    finally {
        Close-Role $sender
        Close-Role $receiver
        $output | Set-Content -LiteralPath (Join-Path $EvidenceDirectory "$Scenario.txt") -Encoding UTF8
        $output
    }
}

$os = [Environment]::OSVersion.Version
$version = (Get-Item -LiteralPath $Executable).VersionInfo.FileVersion
$runtime = Get-Content -Raw -LiteralPath ([IO.Path]::ChangeExtension($Executable, '.runtimeconfig.json')) | ConvertFrom-Json
"HOST Windows $os | PowerShell $($PSVersionTable.PSVersion) | app $version | $($runtime.runtimeOptions.tfm) | account $([Environment]::UserName)"
"EVIDENCE $EvidenceDirectory"
Run-Scenario normal 0 0 $true
Run-Scenario split 0 0 $true
Run-Scenario hold 0 0 $true
Run-Scenario peer-close 0 2 $false
Run-Scenario truncated 3 0 $false
Run-Scenario oversize 3 0 $false
Run-Scenario stall 4 0 $false
'PASS all seven scenarios'
