#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:ProgramFiles 'Image2Sketch'
$dll = Join-Path $installDir 'Image2Sketch.dll'
$regasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'

if (![Environment]::Is64BitProcess -or (Get-Process SLDWORKS -ErrorAction SilentlyContinue)) {throw "请退出 SOLIDWORKS 并使用 64 位 PowerShell"}
if (!(Test-Path $dll) -or !(Test-Path $regasm)){throw "未找到插件或 RegAsm"}
if ((Test-Path $dll) -and (Test-Path $regasm)) {
    Write-Host '正在注销 Image2Sketch COM 插件...' -ForegroundColor Cyan
    & $regasm $dll /unregister
    if ($LASTEXITCODE) {throw "注销失败"}
}

if (Test-Path $installDir) {
    Remove-Item $installDir -Recurse -Force
}

Write-Host 'Image2Sketch 已卸载。' -ForegroundColor Green

