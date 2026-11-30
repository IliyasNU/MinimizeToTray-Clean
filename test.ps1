param([string]$WorkDirectory)
$ErrorActionPreference = 'Stop'
if (-not $WorkDirectory) { $WorkDirectory = Join-Path $env:TEMP ('MTTClean-tests-' + [Guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Path $WorkDirectory -Force
$WorkDirectory = (Resolve-Path -LiteralPath $WorkDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
Push-Location $PSScriptRoot
try {
    $resources = @(Get-ChildItem -LiteralPath 'languages' -Filter '*.json' | ForEach-Object { '/resource:' + $_.FullName + ',lang.' + $_.Name })
    $sources = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | ForEach-Object { $_.FullName })
    $testExe = Join-Path $WorkDirectory 'Tests.exe'
    $testSource = Join-Path $PSScriptRoot 'tests\Tests.cs'
    & $compiler /nologo /target:exe /main:Tests /warnaserror+ /utf8output "/out:$testExe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll $resources $sources $testSource
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testExe $WorkDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
} finally { Pop-Location }
