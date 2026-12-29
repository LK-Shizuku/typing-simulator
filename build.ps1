# 编译“模拟打字机”。
# 使用 Windows 自带的 .NET Framework 4.x C# 编译器，不需要安装 Visual Studio 或 .NET SDK。
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$output = Join-Path $root '模拟打字机.exe'

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) {
    throw '未找到 .NET Framework 4.x 的 csc.exe，无法编译。'
}

$sourceFiles = @(
    (Join-Path $root 'src\AssemblyInfo.cs'),
    (Join-Path $root 'src\Program.cs'),
    (Join-Path $root 'src\TypingEngine.cs'),
    (Join-Path $root 'src\MainForm.cs')
)

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/codepage:65001',
    '/utf8output',
    '/reference:System.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    "/out:$output"
)

$manifest = Join-Path $root 'src\app.manifest'
if (Test-Path -LiteralPath $manifest) {
    $compilerArgs += "/win32manifest:$manifest"
}

$icon = Join-Path $root 'assets\app.ico'
if (Test-Path -LiteralPath $icon) {
    $compilerArgs += "/win32icon:$icon"
}

$compilerArgs += $sourceFiles

& $csc @compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "编译失败（csc 退出码 $LASTEXITCODE）。"
}

Write-Host "编译成功：$output"
