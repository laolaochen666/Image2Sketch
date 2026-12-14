[CmdletBinding()]
param([switch]$CheckOnly, [string]$SWApiDir)
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess) { throw '请使用 64 位 PowerShell。' }
$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'bin'
if (!(Test-Path "$bin\Image2Sketch.dll")) { $bin = Join-Path $root 'src\Image2Sketch\bin\x64\Release' }
if (!$SWApiDir) {
    $setup = Get-ItemProperty 'HKLM:\SOFTWARE\SolidWorks\SOLIDWORKS 2024\Setup' -ErrorAction SilentlyContinue
    if (!$setup.'SolidWorks Folder') { throw '未定位 SOLIDWORKS 2024，请用 -SWApiDir 指定 api\redist 目录。' }
    $SWApiDir = Join-Path $setup.'SolidWorks Folder' 'api\redist'
}
$target = Join-Path $env:ProgramFiles 'Image2Sketch'
$regasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
$files = @('Image2Sketch.dll','OpenCvSharp.dll','OpenCvSharp.Extensions.dll','OpenCvSharpExtern.dll',
    'System.Buffers.dll','System.Drawing.Common.dll','System.Memory.dll','System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.dll','System.ValueTuple.dll','Assets\Image2SketchSmall.bmp','Assets\Image2SketchLarge.bmp')
$map = @{}
foreach ($name in $files) { $map[$name] = Join-Path $bin $name }
foreach ($part in 'sldworks','swconst','swpublished') {
    $name = "SolidWorks.Interop.$part.dll"
    $map[$name] = Join-Path $SWApiDir $name
}
foreach ($path in @($map.Values) + @($regasm)) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少文件 $path" }
}
if ((Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' Release) -lt 528040) { throw '需要 .NET Framework 4.8 或以上版本。' }
Write-Host "依赖检查通过，SOLIDWORKS API 目录为 $SWApiDir"
if ($CheckOnly) { return }
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw '请以管理员身份打开 64 位 PowerShell。' }
if (Get-Process SLDWORKS -ErrorAction SilentlyContinue) { throw '请保存文件并退出 SOLIDWORKS。' }
if (Test-Path -LiteralPath $target) { throw "已存在 $target，请先检查并卸载旧版。" }
New-Item -ItemType Directory -Path "$target\Assets" | Out-Null
foreach ($name in $map.Keys) {
    $dest = Join-Path $target $name
    Copy-Item -LiteralPath $map[$name] -Destination $dest
    if ((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $map[$name]).Hash) { throw "校验失败 $name" }
}
& $regasm "$target\Image2Sketch.dll" /codebase
if ($LASTEXITCODE) { throw '注册失败，请查看 RegAsm 输出。' }
$id = '{D71F88F4-8F19-4D52-AC38-5A4E2D6D8B31}'
foreach ($key in "HKLM:\SOFTWARE\Classes\CLSID\$id\InprocServer32","HKLM:\SOFTWARE\SolidWorks\Addins\$id","HKCU:\Software\SolidWorks\AddInsStartup\$id") {
    if (!(Test-Path -LiteralPath $key)) { throw "未找到注册项 $key" }
}
Write-Host '安装成功。启动 SOLIDWORKS，打开 工具 → 插件 查看 Image2Sketch。'
