param(
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release",
    [string]$OutputDir = "dist"
)

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectPath = Join-Path $scriptDir "ReplayDataExtractor.csproj"
$publishDir = Join-Path $scriptDir (Join-Path $OutputDir $Runtime)

if (!(Test-Path $projectPath)) {
    Write-Error "Project file not found: $projectPath"
    exit 1
}

Write-Host "Publishing standalone single-file executable..."
dotnet publish $projectPath `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    /p:PublishSingleFile=true `
    /p:IncludeNativeLibrariesForSelfExtract=true `
    /p:PublishTrimmed=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

foreach ($file in @("LICENSE", "THIRD_PARTY_LICENSES.md")) {
    $source = Join-Path $scriptDir $file
    if (Test-Path $source) {
        Copy-Item $source $publishDir -Force
    }
}

Write-Host "Published to: $publishDir"
