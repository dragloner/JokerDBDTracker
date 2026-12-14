$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\.."
try {
    if (!(Test-Path obj/project.assets.json)) {
        dotnet restore JokerDBDTracker.csproj
        if ($LASTEXITCODE) {throw "Engine restore failed"}
    }
    dotnet build JokerDBDTracker.csproj -c Debug -p:TrackerEngine=true -p:IntermediateOutputPath=obj/engine15/ -o desktop15/engine --no-restore
    if ($LASTEXITCODE) { throw "Engine build failed" }
} finally { Pop-Location }
