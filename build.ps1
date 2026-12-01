# 构建脚本：编译原生插件 DLL + 发布配置器（单文件）
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipPlugin   # 只重新发布配置器
#
# 输出：
#   src\PPOPlugin\PPOPlugin.dll
#   dist\PotPlayerOptimizer.exe

param(
    [switch]$SkipPlugin
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
if (-not (Test-Path $vcvars)) {
    $candidates = Get-ChildItem 'C:\Program Files*\Microsoft Visual Studio\*\*\VC\Auxiliary\Build\vcvars64.bat' -ErrorAction SilentlyContinue
    if ($candidates) { $vcvars = $candidates[0].FullName }
}

if (-not $SkipPlugin) {
    if (-not (Test-Path $vcvars)) { throw "找不到 vcvars64.bat，请安装 Visual Studio 生成工具（C++ 桌面开发）。" }

    Write-Host '==> 编译 PPOPlugin.dll'
    Push-Location "$root\src\PPOPlugin"
    try {
        cmd /c "`"$vcvars`" >nul 2>&1 && cl /nologo /utf-8 /LD /MT /O2 /EHsc PPOPlugin.cpp /Fe:PPOPlugin.dll user32.lib gdi32.lib"
        if ($LASTEXITCODE -ne 0) { throw "插件编译失败（exit=$LASTEXITCODE）" }
    }
    finally { Pop-Location }
}

Write-Host '==> 发布配置器'
Get-Process PotPlayerOptimizer -ErrorAction SilentlyContinue | Stop-Process -Force
Push-Location $root
try {
    # 用 -p:SelfContained=false（而不是 --self-contained false）：
    # 新版 SDK 下命令行开关可能被忽略，导致发布成 100MB+ 的自包含单文件。
    dotnet publish "$root\src\PotPlayerOptimizer\PotPlayerOptimizer.csproj" `
        -c Release -r win-x64 -p:SelfContained=false `
        -p:PublishSingleFile=true `
        -o "$root\dist"
    if ($LASTEXITCODE -ne 0) { throw "配置器发布失败（exit=$LASTEXITCODE）" }
}
finally { Pop-Location }

Write-Host ''
Write-Host '完成：'
Get-Item "$root\src\PPOPlugin\PPOPlugin.dll", "$root\dist\PotPlayerOptimizer.exe" |
    Select-Object FullName, Length, LastWriteTime | Format-Table -AutoSize
