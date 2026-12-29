# Build AntigravityQuotaWidget thành 1 file .exe duy nhất cho Windows 11 (x64)
param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

$proj = Join-Path $PSScriptRoot "src\AntigravityQuota.Widget\AntigravityQuota.Widget.csproj"
$outDir = Join-Path $PSScriptRoot "publish\win-x64"

if ($SelfContained) {
    Write-Host "Publishing self-contained single-file EXE (không cần cài sẵn .NET 8 Runtime)..." -ForegroundColor Cyan
    dotnet publish $proj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $outDir
} else {
    Write-Host "Publishing lightweight single-file EXE (cần .NET 8 Desktop Runtime trên Windows 11)..." -ForegroundColor Cyan
    dotnet publish $proj -c Release -r win-x64 --no-self-contained `
        -p:PublishSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $outDir
}

Write-Host "`nHoàn tất! File chạy nằm tại: $outDir\AntigravityQuotaWidget.exe" -ForegroundColor Green
