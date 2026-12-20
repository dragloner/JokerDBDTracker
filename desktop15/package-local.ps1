# Windows x64, PowerShell 7. Build into a fresh directory, never package the live install.
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $env:Path = "$HOME\.cargo\bin;$env:Path"
    $env:CARGO_HOME = [IO.Path]::GetFullPath("$PSScriptRoot\..\artifacts\cargo-home")
    $out = Join-Path (Resolve-Path ../artifacts).Path ("package15-"+[guid]::NewGuid().ToString("N"))
    $stage = Join-Path $out 'app'
    New-Item -ItemType Directory -Path "$stage/engine" | Out-Null
    if (!(Test-Path node_modules)) {
        npm.cmd ci --no-audit --no-fund
        if ($LASTEXITCODE) {throw 'npm ci failed'}
    }
    npm.cmd run build
    if ($LASTEXITCODE) {throw 'Frontend build failed'}
    cargo build --manifest-path src-tauri/Cargo.toml --release --features custom-protocol --locked -j 8
    if ($LASTEXITCODE) {throw 'Tauri build failed'}
    Copy-Item src-tauri/target/release/jokerdbdtracker.exe "$stage/JokerDBDTracker.exe"
    Copy-Item -LiteralPath ../LICENSE -Destination "$stage/LICENSE.txt"
    if (Test-Path src-tauri/target/release/WebView2Loader.dll) {Copy-Item src-tauri/target/release/WebView2Loader.dll "$stage/"}
    if (!(Test-Path ../obj/project.assets.json) -or !(Select-String -Quiet -SimpleMatch '/win-x64"' ../obj/project.assets.json)) {
        dotnet restore ../JokerDBDTracker.csproj -r win-x64 -p:TrackerEngine=true
        if ($LASTEXITCODE) {throw 'Engine restore failed'}
    }
    dotnet publish ../JokerDBDTracker.csproj -c Release -r win-x64 --self-contained true --no-restore -p:TrackerEngine=true -p:IntermediateOutputPath=obj/engine15release/ -p:OutputPath=artifacts/engine15release/ -o "$stage/engine"
    if ($LASTEXITCODE) {throw 'Engine build failed'}
    $file = "JokerDBDTracker-v1.5.1-win-x64.zip"
    $zip = Join-Path $out $file
    if (Get-ChildItem $stage -Recurse -File | Where-Object Name -Match '^(watch-history|settings|catalog|timecodes)\.json|\.log$|\.bak$|\.pdb$') {throw 'Unexpected runtime data in archive'}
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($item in 'JokerDBDTracker.exe','LICENSE.txt','engine/JokerDBDTracker.exe','engine/JokerDBDTracker.dll','engine/WebView2Loader.dll','engine/Assets/Intro/psi-enter.wav'){
            if (!$archive.GetEntry($item).Length) {throw "Missing $item"}
        }
        Write-Host $archive.Entries.Count 'entries'
    } finally { $archive.Dispose() }
    $digest = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$digest  $file" | Set-Content "$zip.sha256" -Encoding ascii
    Write-Output $zip
    Write-Output $digest
} finally {Pop-Location}
