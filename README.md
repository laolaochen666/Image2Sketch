# Image2Sketch · 图片转 SOLIDWORKS 草图

把 Logo、卡通图案和插画变成零件中可编辑的二维草图。选择基准面或平面模型面，导入图片，调整轮廓并指定宽度，即可生成样条曲线或折线，再用 SOLIDWORKS 做凸台拉伸或拉伸切除。整个过程无需 DXF 中转。

**[下载 v0.1.1 安装包（Windows x64）](https://github.com/laolaochen666/Image2Sketch/releases/download/v0.1.1/Image2Sketch-v0.1.1-win-x64-Apache-2.0.zip)** · [全部版本](https://github.com/laolaochen666/Image2Sketch/releases) · [反馈问题](https://github.com/laolaochen666/Image2Sketch/issues)

| 示例 PNG | 识别预览，绿色为轮廓 |
| :---: | :---: |
| ![带尖耳和两个内孔的猫头](docs/sample.png) | ![保留耳尖和眼睛内孔的识别预览](docs/preview.png) |

在 SOLIDWORKS 2024 SP5 的临时零件中，用上图设置平滑 2.0、宽度 60 mm，得到 **4 条样条、3 个闭合轮廓**。退出草图后拉伸 5 mm，生成 1 个实体。这个例子也可用于检查安装结果。

## 功能

- 导入 PNG、JPG、JPEG、BMP、TIF 和 TIFF。透明 PNG 可以直接按 Alpha 通道识别。
- 提供自动去背景、深色主体、浅色主体和透明 PNG 四种模式。调整参数后可预览轮廓和孔洞。
- 对像素边缘做高斯平滑，在明显尖角处分段，弧边拟合为原生样条，直边可保留为直线。平滑设为 0 可切回折线。
- 按识别到的主体宽度等比缩放，以毫米为单位，居中放在草图原点附近。生成后自动退出草图编辑。

## 安装预编译版

适用于 Windows 11 x64、SOLIDWORKS 2024 SP5 x64、.NET Framework 4.8 或更高的 4.x 运行时。安装预编译版无需 Visual Studio。需要本机具备 SOLIDWORKS API Interop 组件以及管理员权限。

1. 从上方下载 **Image2Sketch-v0.1.1-win-x64-Apache-2.0.zip**，不要选 GitHub 自动生成的 Source code。核对发布页 SHA256 后完整解压，例如解压到 `C:\Temp\Image2Sketch`。目录内应直接包含 `bin` 和 `installer`。
2. 保存工作并退出所有 SOLIDWORKS 窗口。若已安装旧版，先按下方说明卸载。
3. 以管理员身份打开 **64 位 Windows PowerShell**，切换到解压目录。先检查依赖，通过后再执行安装。

```powershell
Set-Location 'C:\Temp\Image2Sketch'
.\installer\Install.ps1 -CheckOnly
.\installer\Install.ps1
```

脚本从注册表定位 SOLIDWORKS，读取本机的 sldworks、swconst 和 swpublished 三个 Interop 程序集，复制到 `C:\Program Files\Image2Sketch`，使用 64 位 RegAsm 注册 COM 并启用当前用户的启动项。插件未做强名称签名，RegAsm 可能提示 RA0000。请仅安装可信来源且校验通过的文件。

如果找不到 API，请将路径换成实际包含三个 Interop DLL 的文件夹。

```powershell
.\installer\Install.ps1 -SWApiDir 'D:\SOLIDWORKS\api\redist'
```

## 第一次使用

1. 启动 SOLIDWORKS，打开 **工具 → 插件**，勾选 Image2Sketch。需要随软件加载时勾选“启动”。
2. 新建一个零件，退出草图编辑，选中 **前视基准面** 或单个平面模型面。
3. 从 Image2Sketch 菜单或工具栏打开 **图片转草图**，点击“打开图片”，选择包内的 `docs\sample.png`。
4. 使用自动模式，检查绿色轮廓是否完整。设置最终图案宽度，向下滚动左侧面板，点击 **生成到当前零件草图**。
5. 在特征树中选中新草图，执行 **拉伸凸台/基体**。如果要在已有实体上刻图，可改用拉伸切除。

## 参数怎么调

| 参数 | 起点 | 适用场景 |
| --- | ---: | --- |
| 黑白阈值 | 160 | 在深色或浅色主体模式下分离前景与背景 |
| 背景颜色容差 | 32 | 自动模式下仍有背景残留时提高，边缘被吃掉时降低 |
| 最小面积 | 18 px² | 提高可以去噪，降低可以保留小孔 |
| 轮廓简化 | 1.2 px | 控制折线简化和尖角识别，过大会丢失细节 |
| 样条平滑 | 2.0 px | 卡通图案先试 2～3，尖角失真时降至 1，几何图标可设 0 |
| 最终宽度 | 50 mm | 根据主体采样点范围缩放，高度随比例变化 |

**使用限制**　仅支持零件文档，一次最多 20,000 个轮廓采样点。线稿会提取笔画两侧的边界。透明背景或高对比度纯色背景效果较好。预览连接的是采样点，实际样条插值可能略有偏差，精密配合请在 CAD 中复核尺寸。细线重叠、自交或小孔消失时，尝试降低平滑和最小面积，或使用更高分辨率的图片。更改参数后需重新生成草图。

## 卸载和排错

关闭 SOLIDWORKS，在解压目录用管理员 Windows PowerShell 运行下列脚本。它会注销插件并删除插件安装目录，请勿把个人文件存放在该目录中。

```powershell
.\installer\Uninstall.ps1
```

- **脚本被阻止**　确认来源和校验值，检查下载的 ZIP 在 Windows 属性中是否有“解除锁定”选项。受组织策略管理的电脑请联系管理员。
- **找不到插件**　检查安装脚本是否成功结束，确认使用的是 64 位 PowerShell，并重启 SOLIDWORKS。
- **无法加载 OpenCvSharpExtern**　确认安装目录有该 DLL，并检查 Microsoft Visual C++ 2015–2022 x64 运行库。
- **无法生成草图**　检查是否只选中了一个平面，且没有正在编辑的草图。复杂图案可先用示例 PNG 对照排查。

## 从源码构建

安装 .NET SDK 8 或具有 .NET 桌面开发工作负载的 Visual Studio 2022。项目使用 C#、.NET Framework 4.8、SOLIDWORKS COM API 和 OpenCvSharp 4.10。首次构建需访问 NuGet。以下示例使用 .NET SDK 8，在仓库根目录执行。

```powershell
$setup = Get-ItemProperty 'HKLM:\SOFTWARE\SolidWorks\SOLIDWORKS 2024\Setup'
$api = Join-Path $setup.'SolidWorks Folder' 'api\redist'
dotnet msbuild Image2Sketch.sln /restore /p:Configuration=Release /p:Platform=x64 "/p:SWApiDir=$api"
```

输出位于 `src\Image2Sketch\bin\x64\Release`。构建成功后，在管理员 PowerShell 中运行同一份 `installer\Install.ps1`。脚本会自动识别源码构建目录。SOLIDWORKS Interop 文件由本机提供，不随仓库和安装包发布。

| 源文件 | 职责 |
| --- | --- |
| Addin.cs | COM 注册、菜单及命令回调 |
| PluginForm.cs | 图片选择、参数和预览 |
| ContourProcessor.cs | 前景分离、轮廓与孔洞提取 |
| CurveFit.cs | 边缘平滑、尖角分段和重采样 |
| SketchWriter.cs | 单位换算及草图实体写入 |

## 开源许可

Image2Sketch 的项目代码采用 [Apache License 2.0](LICENSE)。第三方组件保留各自的许可条款。SOLIDWORKS 及其 API Interop 程序集不在本项目的授权范围内。

第三方组件包括 [OpenCvSharp](https://github.com/shimat/opencvsharp)、[OpenCV](https://github.com/opencv/opencv) 和 Microsoft .NET 库。安装包的 `licenses` 目录包含相应许可文本及声明。
