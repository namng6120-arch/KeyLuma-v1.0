param(
    [string]$Target = '',
    [switch]$Qa
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Target)) {
    $Target = Join-Path $root 'dist\KeyLuma.exe'
} elseif (-not [IO.Path]::IsPathRooted($Target)) {
    $Target = Join-Path $root $Target
}

$outDir = Split-Path -Parent $Target
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$framework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$references = @(
    'System.dll',
    'System.Core.dll',
    'System.Web.Extensions.dll',
    'System.Xaml.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    "$framework\WPF\WindowsFormsIntegration.dll"
)
$references += @('WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll', 'UIAutomationTypes.dll') |
    ForEach-Object { Join-Path "$framework\WPF" $_ }

$themePath = Join-Path $root 'assets\Theme.xaml'
$iconPath = Join-Path $root 'assets\KeyLuma.ico'
$auroraPath = Join-Path $root 'assets\Aurora.gif'

$argsForCompiler = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/langversion:5',
    "/out:$([IO.Path]::GetFullPath($Target))",
    "/resource:$themePath,Theme.xaml",
    "/resource:$auroraPath,Aurora.gif"
)

if (Test-Path $iconPath) {
    $argsForCompiler += @("/win32icon:$iconPath", "/resource:$iconPath,Icon.ico")
}

$argsForCompiler += $references | ForEach-Object { "/r:$_" }

$sourceDirs = @('src\Core', 'src\S75', 'src\UI', 'src\Hub')
$argsForCompiler += Join-Path $root 'src\Program.cs'
foreach ($dir in $sourceDirs) {
    $argsForCompiler += (Get-ChildItem -LiteralPath (Join-Path $root $dir) -Filter '*.cs' | Sort-Object Name).FullName
}

if ($Qa) {
    $argsForCompiler += '/define:KEYLUMA_QA'
    $argsForCompiler += Join-Path $root 'tools\Validate.cs'
}

& "$framework\csc.exe" @argsForCompiler
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "Built: $Target"
