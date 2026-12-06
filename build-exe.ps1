# 编译两个单文件 exe 到指定目录（默认 ..\exe）
#
# 用法：
#   .\build-exe.ps1
#   .\build-exe.ps1 -OutDir "D:\somewhere"
#
# 产物：
#   Vermilune_Aurora.exe   Avalonia 重写版（依赖 .NET 10 桌面运行时，约 26 MB）
#   Vermilune_legacy.exe   旧版 WPF（依赖 .NET 10 桌面运行时，约 4 MB）

param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\exe")
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Publish-One([string]$project, [string]$name) {
    $tmp = Join-Path $env:TEMP ("verm-publish-" + $name)
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
    Write-Host "==> $name"
    & dotnet publish $project -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none -o $tmp --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "$name 发布失败（exit $LASTEXITCODE）" }

    $produced = Get-ChildItem $tmp -Filter *.exe | Select-Object -First 1
    if ($null -eq $produced) { throw "$name 没有产出 exe" }
    $target = Join-Path $OutDir ($name + ".exe")
    Copy-Item $produced.FullName $target -Force
    $mb = [math]::Round((Get-Item $target).Length / 1MB, 1)
    Write-Host "    -> $target ($mb MB)"
}

Publish-One (Join-Path $root "Vermilune_Aurora\Vermilune.Avalonia.csproj") "Vermilune_Aurora"
Publish-One (Join-Path $root "Vermilune_legacy\Vermilune.csproj") "Vermilune_legacy"

Write-Host ""
Write-Host "完成，目录：$OutDir"
Get-ChildItem $OutDir -Filter "Vermilune*.exe" | Select-Object Name, @{ n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize