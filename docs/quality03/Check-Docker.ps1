param([string]$Configuration='Release')
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$work=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ("cw-quality-"+[Guid]::NewGuid()))
$oldPath=$env:PATH
try {
    Copy-Item "$PSScriptRoot/fixture/*" $work
    dotnet build "$work/fake.csproj" -c Release -p:UseSharedCompilation=false -m:1 -o "$work/tools"
    if($LASTEXITCODE){throw "Fixture build failed"}
    $toolsDirectory=(Get-Item "$work/tools").FullName
    $env:PATH=$toolsDirectory+";"+$oldPath
    if((Get-Command docker.exe).Source -ne (Resolve-Path "$work/tools/docker.exe").Path){throw "Fixture resolution failed"}
    [void][Reflection.Assembly]::LoadFrom("$root/CoWorkly/bin/$Configuration/net8.0-windows/CoWorkly.dll")
    foreach($mode in 'conflict','down','ok'){
        $env:Q_MODE=$mode
        $env:Q_LOG="$work/$mode.log"
        $message=if($mode -eq 'conflict'){[CoWorkly.Data.DatabaseBootstrap]::StartContainer($work.FullName)}else{[CoWorkly.Data.DatabaseBootstrap]::ResetDatabase($work.FullName)}
        $calls=@(Get-Content $env:Q_LOG)
        $expected=@('info --format {{.ServerVersion}}')
        if($mode -ne 'conflict'){$expected+='compose down -v'}
        if($mode -ne 'down'){$expected+='compose up -d --wait'}
        if(($calls -join '|') -ne ($expected -join '|') -or (($mode -eq 'ok') -ne [string]::IsNullOrEmpty($message))){throw "Unexpected result for $mode"}
        "PASS $mode | $($calls -join ' -> ')"
    }
} finally {
    $env:PATH=$oldPath
    Remove-Item Env:Q_LOG,Env:Q_MODE -ErrorAction SilentlyContinue
}
