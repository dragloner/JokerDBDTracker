param([switch]$Smoke)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $env:Path = "$HOME\.cargo\bin;$env:Path"
    $env:CARGO_HOME = [IO.Path]::GetFullPath("$PSScriptRoot\..\artifacts\cargo-home")
    if (!(Test-Path node_modules)) {
        npm.cmd ci --no-audit --no-fund
        if ($LASTEXITCODE) {throw "npm ci failed"}
    }
    npm.cmd run build
    if ($LASTEXITCODE) {throw "Frontend build failed"}
    & ./build-engine.ps1
    $feature = if ($Smoke) {'smoke'} else {'custom-protocol'}
    cargo build --locked --manifest-path src-tauri/Cargo.toml --features $feature
    if ($LASTEXITCODE) {throw "Tauri build failed"}
    $folder = if ($Smoke) {'../artifacts/native-test15'} else {'../artifacts/JokerDBDTracker-1.5.1'}
    New-Item -ItemType Directory -Force "$folder/engine" | Out-Null
    Copy-Item src-tauri/target/debug/jokerdbdtracker.exe "$folder/JokerDBDTracker.exe" -Force
    if (Test-Path src-tauri/target/debug/WebView2Loader.dll) {Copy-Item src-tauri/target/debug/WebView2Loader.dll "$folder/"}
    Get-ChildItem engine -Exclude Logs,*.pdb,*.xml | Copy-Item -Destination "$folder/engine" -Force -Recurse
    if ($Smoke) {
        Set-Location ..
        New-Item -ItemType Directory -Force artifacts/smoke15/local,artifacts/smoke15/data | Out-Null
        $source = Join-Path $HOME 'AppData/Local/JokerDBDTracker/catalog.json'
        $streams = Get-Content -LiteralPath $source -Raw -Encoding utf8 | ConvertFrom-Json
        $pair = @($streams | Select-Object -First 40 | Get-Random -Count 2)
        if ($pair.Count -ne 2) {throw "Two cached streams required"}
        ConvertTo-Json -InputObject $pair -Depth 6 | Set-Content artifacts/smoke15/local/catalog.json -Encoding utf8NoBOM
        $pair | ForEach-Object {Write-Host $_.VideoId $_.Title}
        '{"LastWatchedByVideoId":{},"LastPlaybackSecondsByVideoId":{}}' | Set-Content artifacts/smoke15/data/watch-history.json -Encoding utf8NoBOM
        & .\artifacts\native-test15\JokerDBDTracker.exe | Out-Null
        if ($LASTEXITCODE) {throw "Native player test failed with exit code $LASTEXITCODE"}
        Get-Content artifacts/native15.log
    }
} finally {Pop-Location}
