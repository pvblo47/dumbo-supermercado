#Requires -Version 7.3
$ErrorActionPreference = 'Stop'
function Invoke-Checked {
    $command = $args[0]
    $arguments = $args[1..($args.Length - 1)]
    & $command @arguments
    if ($LASTEXITCODE) { throw "Falló $($args[0]) ($LASTEXITCODE)" }
}
Push-Location $PSScriptRoot
$original = @{}
$started = $false
$root = $null
try {
    Invoke-Checked dotnet build ../backend/src/Dumbo.Api -c Release --nologo
    Invoke-Checked dotnet build ../deploy/SeederH3 -c Release --nologo
    $root = [IO.Directory]::CreateTempSubdirectory('dumbo-e2e-').FullName
    $pg = Join-Path $root 'pg'
    $vars = @{
        PGHOST='127.0.0.1'; PGPORT='58180'; PGUSER='postgres'
        PGPASSWORD=[guid]::NewGuid().ToString('N')
        DUMBO_E2E_ROOT=$root
        DUMBO_DEMO_PASSWORD="Demo!9aA$([guid]::NewGuid().ToString('N').Substring(0,8))"
        DUMBO_DEMO_DB='Host=127.0.0.1;Port=58180;Database=dumbo_demo_h3;Username=postgres'
    }
    foreach ($key in $vars.Keys) {
        $original[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $vars[$key])
    }
    $pw = Join-Path $root 'init'
    try {
        Set-Content -LiteralPath $pw -Value $env:PGPASSWORD -Encoding ascii
        Invoke-Checked initdb -D $pg -U postgres -A scram-sha-256 "--pwfile=$pw" -E UTF8 --locale=C
    } finally { Remove-Item -LiteralPath $pw }
    Invoke-Checked pg_ctl -D $pg -l "$root/server.log" -o "-p 58180 -h 127.0.0.1" -w start
    $started = $true
    Invoke-Checked createdb dumbo_demo_h3
    Invoke-Checked dotnet run --project ../deploy/SeederH3 -c Release --no-build
    Invoke-Checked node node_modules/@playwright/test/cli.js test @args
    if ($env:DUMBO_CHECK_WEBPAY -eq '1') {
        Invoke-Checked createdb dumbo_payments_test
        $original['DUMBO_TEST_DATABASE'] = $env:DUMBO_TEST_DATABASE
        $env:DUMBO_TEST_DATABASE = $env:DUMBO_DEMO_DB.Replace('dumbo_demo_h3', 'dumbo_payments_test')
        Invoke-Checked dotnet test ../backend/tests/Dumbo.Api.Tests -c Release --filter 'FullyQualifiedName~Webpay'
    }
} finally {
    try {
        if ($started) { Invoke-Checked pg_ctl -D $pg -w stop }
        if ($root -and (Test-Path -LiteralPath $root)) { Remove-Item -LiteralPath $root -Recurse -Force }
    } finally {
        foreach ($key in $original.Keys) { [Environment]::SetEnvironmentVariable($key, $original[$key]) }
        Pop-Location
    }
}
