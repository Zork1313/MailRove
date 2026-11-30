<#
.SYNOPSIS
    Restores, builds and tests the MailRove solution.
.EXAMPLE
    .\scripts\build.ps1
    .\scripts\build.ps1 -Configuration Debug -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'MailRove.sln'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The .NET SDK was not found. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0"
}

Write-Host "==> Restore" -ForegroundColor Cyan
dotnet restore $solution
if ($LASTEXITCODE -ne 0) { throw "Restore failed" }

Write-Host "==> Build ($Configuration)" -ForegroundColor Cyan
dotnet build $solution -c $Configuration --no-restore -nologo -warnaserror
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

if (-not $SkipTests) {
    Write-Host "==> Test" -ForegroundColor Cyan
    dotnet test (Join-Path $root 'tests\MailRove.Tests') -c $Configuration --no-build -nologo
    if ($LASTEXITCODE -ne 0) { throw "Tests failed" }
}

Write-Host "Build completed." -ForegroundColor Green
