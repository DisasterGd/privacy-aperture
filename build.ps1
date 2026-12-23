[CmdletBinding()]
param(
    [switch]$RunTests,
    [string]$BuildOutputDirectory
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$nativeEnvironment = 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$outputDirectory = if ([String]::IsNullOrWhiteSpace($BuildOutputDirectory)) {
    Join-Path $projectRoot 'bin'
} elseif ([IO.Path]::IsPathRooted($BuildOutputDirectory)) {
    [IO.Path]::GetFullPath($BuildOutputDirectory)
} else {
    [IO.Path]::GetFullPath((Join-Path $projectRoot $BuildOutputDirectory))
}
$outputFile = Join-Path $outputDirectory 'PrivacyAperture.exe'
$nativeOutput = Join-Path $outputDirectory 'PrivacyAperture.Renderer.dll'
$nativeSource = Join-Path $projectRoot 'native\GpuRenderer.cpp'
$nativeObjectDirectory = Join-Path $projectRoot 'obj\native'
$manifest = Join-Path $projectRoot 'app.manifest'
$config = Join-Path $projectRoot 'app.config'
$iconSource = Join-Path $projectRoot 'assets\privacy-aperture-icon-source.png'
$iconFile = Join-Path $projectRoot 'assets\privacy-aperture.ico'
$iconGenerator = Join-Path $projectRoot 'tools\GenerateWindowsIcon.ps1'

if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw "找不到系统 C# 编译器：$compiler"
}

if (-not (Test-Path -LiteralPath $nativeEnvironment -PathType Leaf)) {
    throw "找不到 Visual C++ x64 构建环境：$nativeEnvironment"
}

if (-not (Test-Path -LiteralPath $iconSource -PathType Leaf)) {
    throw "找不到应用图标源文件：$iconSource"
}

if (-not (Test-Path -LiteralPath $iconFile -PathType Leaf) -or
    (Get-Item -LiteralPath $iconSource).LastWriteTimeUtc -gt (Get-Item -LiteralPath $iconFile).LastWriteTimeUtc) {
    & $iconGenerator -InputPath $iconSource -OutputPath $iconFile
}

if (-not (Test-Path -LiteralPath $outputDirectory -PathType Container)) {
    New-Item -Path $outputDirectory -ItemType Directory | Out-Null
}

if (-not (Test-Path -LiteralPath $nativeObjectDirectory -PathType Container)) {
    New-Item -Path $nativeObjectDirectory -ItemType Directory | Out-Null
}

$nativePdb = Join-Path $nativeObjectDirectory 'PrivacyAperture.Renderer.pdb'
$nativeImportLibrary = Join-Path $nativeObjectDirectory 'PrivacyAperture.Renderer.lib'
$nativeCommand = 'call "' + $nativeEnvironment + '" >nul && cl.exe /nologo /std:c++17 /O2 /MT /EHsc /W4 /DUNICODE /D_UNICODE ' +
    '/I "%WindowsSdkDir%Include\%WindowsSDKVersion%cppwinrt" ' +
    '/LD "' +
    $nativeSource + '" /Fo"' + $nativeObjectDirectory + '\\" /link /OUT:"' + $nativeOutput + '" /PDB:"' +
    $nativePdb + '" /IMPLIB:"' + $nativeImportLibrary + '" user32.lib d3d11.lib dxgi.lib d3dcompiler.lib WindowsApp.lib'
& cmd.exe /d /s /c $nativeCommand
if ($LASTEXITCODE -ne 0) {
    throw "原生 GPU 渲染器编译失败，退出码：$LASTEXITCODE"
}

$sourceFiles = @(
    Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' -File |
        Sort-Object Name |
        Select-Object -ExpandProperty FullName
)

$arguments = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/debug:pdbonly',
    "/out:$outputFile",
    "/win32manifest:$manifest",
    "/win32icon:$iconFile",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Xml.dll'
)

& $compiler @arguments @sourceFiles
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码：$LASTEXITCODE"
}

Copy-Item -LiteralPath $config -Destination ($outputFile + '.config') -Force

if ($RunTests) {
    & $outputFile '--smoke-test'
    if ($LASTEXITCODE -ne 0) {
        throw "自检失败，退出码：$LASTEXITCODE"
    }
}

Get-Item -LiteralPath $outputFile, $nativeOutput | Select-Object FullName, Length, LastWriteTime
