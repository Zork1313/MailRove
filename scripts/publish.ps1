<#
.SYNOPSIS
    Publishes MailRove for Windows x64.
.DESCRIPTION
    By default produces the portable self-contained single-file build in .\publish\self-contained
    (no runtime to install). -Mode FrameworkDependent or -Mode All also produces the variant that
    requires the .NET 10 Desktop Runtime. Builds and runs the tests first (unless -SkipTests).
.EXAMPLE
    .\scripts\publish.ps1
    .\scripts\publish.ps1 -Zip
    .\scripts\publish.ps1 -Mode All -Zip
#>
[CmdletBinding()]
param(
    [ValidateSet('All', 'FrameworkDependent', 'SelfContained')]
    [string]$Mode = 'SelfContained',
    [switch]$SkipTests,
    [switch]$Zip
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\MailRove\MailRove.csproj'
$outRoot = Join-Path $root 'publish'
$rid = 'win-x64'
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release -SkipTests:$SkipTests

function Publish-Variant([string]$name, [string]$zipSuffix, [string[]]$extra) {
    $out = Join-Path $outRoot $name
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    Write-Host "==> Publish $name" -ForegroundColor Cyan
    dotnet publish $project -c Release -r $rid -o $out -nologo -p:DebugType=None -p:DebugSymbols=false @extra
    if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed" }
    Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md'), (Join-Path $root 'CHANGELOG.md') $out -Force
    $exe = Join-Path $out 'MailRove.exe'
    $size = [math]::Round(((Get-ChildItem $out -Recurse | Measure-Object Length -Sum).Sum / 1MB), 1)
    Write-Host ("    {0}  ({1} MB)" -f $exe, $size) -ForegroundColor Green
    if ($Zip) {
        $zipPath = Join-Path $outRoot "MailRove-$version-$rid-$zipSuffix.zip"
        if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
        Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zipPath
        $hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLower()
        # LF line ending so that `sha256sum -c` also works on Linux and macOS.
        [IO.File]::WriteAllText("$zipPath.sha256", "$hash  $(Split-Path $zipPath -Leaf)`n", [Text.Encoding]::ASCII)
        Write-Host "    $zipPath" -ForegroundColor Green
    }
}

if ($Mode -in 'All', 'FrameworkDependent') {
    Publish-Variant 'framework-dependent' 'framework-dependent' @('--self-contained', 'false')
}
if ($Mode -in 'All', 'SelfContained') {
    # WPF needs its native libraries extracted at startup in single-file mode; COM late binding is compatible.
    Publish-Variant 'self-contained' 'portable' @(
        '--self-contained', 'true',
        '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:EnableCompressionInSingleFile=true'
    )
}

Write-Host "Publish completed: $outRoot" -ForegroundColor Green
