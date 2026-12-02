<p align="center"><img src="src/Assets/lightcapture.svg" width="96" alt="LightCapture icon"></p>

# LightCapture · 轻录

轻录是一款面向 Windows / NVIDIA 的托盘工具，提供录屏、内存即时回放、框选 GIF、截图翻译和 FPS 浮窗。当前版本为 **v0.6.0**。

录制和即时回放基于 **OBS/libobs**，在本机持续捕获选定的整块显示器。游戏画面和切回桌面的过程进入同一份回放，保存片段后继续积累最近的画面。

## 功能

- AV1 NVENC 硬件编码，使用 WASAPI 捕获系统声音并编码为 AAC。
- 按 Alt+3 保存内存回放。录制显示器右上角静默提示保存进度，完成后显示 MP4 文件中的实际时长。Alt+Z 菜单保留本次操作结果或失败原因。独占全屏可能遮住角落的提示。
- Alt+Z 菜单按写入时间显示当前视频保存目录和桌面中的最近三条轻录成品，支持打开、定位和复制截图。
- 普通录像与回放共用一组编码器。按 Alt+5 录制时，OBS 原生 Hybrid MP4 直接写入 `Recording_*.partial.mp4`。正常停止并校验索引后改名为 `Recording_*.mp4`。
- 独立捕获后台进程、输出健康检查、捕获方式切换及失败重试。后台重启后回放从新画面重新累计，无法补回丢失的内容。
- 区域 GIF 支持设置帧率、宽度上限、时长和质量。FFmpeg 将帧直接传给 gifski，缺少 gifski 时使用 FFmpeg 调色板编码。
- PresentMon 提交帧率浮窗；托盘、快捷键、最小化启动、可选开机启动。
- 框选截图松手即存桌面。按住鼠标并让选区停稳 1.5 秒，看到「松手将识图」后松手，可同时翻译和识图。
- 开机启动开关立即生效，无需停止录制；新版启动时更新已有的旧版启动路径，已关闭的启动项保持关闭。

## 默认快捷键

| 功能 | 快捷键 |
| --- | --- |
| 呼出 / 隐藏菜单 | Alt+Z |
| 开始 / 停止普通录制 | Alt+5 |
| 开启 / 关闭即时回放 | Alt+Shift+F10 |
| 保存最近回放 | Alt+3 |
| FPS 浮窗 | Alt+R |
| 框选 GIF / 停止并保存 | Alt+2 |
| 框选截图到桌面 / 翻译识图 | Alt+4 |

设置中可修改快捷键。与 NVIDIA Overlay 等软件冲突时，请调整其中一方的按键。关闭窗口会收进托盘；真正退出请使用托盘菜单。

从 v0.3.2 / v0.3.3 升级时，默认录像键从 Alt+4 移到 Alt+5。已有的自定义按键优先。如果新快捷键被自定义动作占用，轻录会为新增或迁移的动作分配空闲的 Alt+Shift+数字，可在设置中查看。数字键默认对应键盘上方数字行，小键盘可用 `NumPad2` 等名称设置。

## 截图翻译

按 **Alt+4** 冻结当前屏幕，拖动框选，松手即将原尺寸 PNG 保存到 Windows 桌面。桌面重定向到 OneDrive 等位置时也会跟随。框选过程中按 Esc 或右键可取消。

选好区域后，**按住左键并停稳 1.5 秒**，光标旁的细线会逐渐填满，随后高亮「松手将识图」。此时松手，轻录保存 PNG 并将选区发给 Google。继续拖动会重置进度线。提前松手，或在按住鼠标时按 **Enter** 再松手，都只保存截图。结果窗中的「复制译文」会复制简体中文译文。整个提示过程静音。

识图固定使用 **Gemini 4 Hydrogen**（`gemini-4-hydrogen`），思考等级为 **LOW**。连接通过本机 HTTP 代理 `127.0.0.1:10808`。API 密钥从 Windows 环境变量 `GEMINI_API_KEY` 或 `GOOGLE_API_KEY` 读取。代理离线、密钥缺失或额度用尽时，结果窗口显示原因，已保存的截图仍可使用。[Google 模型文档](https://ai.google.dev/gemini-api/docs/models/gemini-4-hydrogen)

## 画质与体积

普通录像和即时回放使用显示器原生分辨率，共用 AV1 NVENC 编码器。默认画质为 CQP 20，数值越低，运动纹理和文字越清晰，文件通常也越大。回放同时受时长和内存容量限制，高码率画面可能提前用满缓存。

普通录像写入期间，OBS 按片段保存数据，停止时直接在原文件中完成 MP4 索引。若进程意外结束，可用 FFmpeg 从留下的 `.partial.mp4` 提取已写入的音视频。末尾未写完的片段可能丢失。[OBS Hybrid MP4 说明](https://obsproject.com/kb/hybrid-mp4)

```powershell
ffmpeg -fflags +discardcorrupt -i "Recording_示例.partial.mp4" -map 0:v:0 -map 0:a:0 -c copy "恢复的录像.mp4"
```

GIF 默认宽度上限为 600 像素、15 帧/秒，按选区比例计算高度。1920×1080 会输出 600×338，240×800 会保留原尺寸。可在设置中进一步降低宽度。gifski 的色彩与运动质量默认为 85，压缩质量默认为 60，设为 0 可跟随色彩质量。程序向 gifski 传入 BT.709 全色度画面。

升级时，旧版最长边设置迁移为宽度上限，超过 600 的值调整为 600，原先选得更小的值沿用。已保存的压缩质量继续生效。

## 从源码构建

当前以 Windows 11 x64 为测试环境。普通录像和回放需要支持 **AV1 硬件编码** 的 NVIDIA 显卡和驱动。构建需要 .NET 9 SDK 和 PowerShell，运行需要 .NET 9 Windows Desktop Runtime。[.NET 9 下载](https://dotnet.microsoft.com/download/dotnet/9.0)

```powershell
git clone https://github.com/fzlong/LightCapture.git
cd LightCapture
.\Setup-Dependencies.ps1
.\Build-OBS.ps1
.\app\LightCapture.exe
```

依赖脚本从官方 GitHub Releases 下载并校验 **OBS Studio 32.2.2 x64**、**PresentMon 2.6.0 x64**、**gifski 1.34.0**。OBS ABI 绑定到 32.2.2，请勿直接替换为其他版本。

GIF 和屏幕快照使用外部 FFmpeg。可将 `ffmpeg.exe` 所在目录加入 PATH，或将它放入 `app\tools`。普通录像和即时回放使用包内的 OBS 模块。[Windows FFmpeg 下载](https://ffmpeg.org/download.html) · [所需功能](tools/README.md)

已有官方 OBS ZIP 解压目录时可直接指定，仍需准备 `tools\PresentMon.exe`：

```powershell
.\Build-OBS.ps1 -ObsRoot C:\Dependencies\OBS-32.2.2 -OutputFolder .\app
```

请完整保留构建后的文件夹。`obs-runtime\bin\64bit\LightCapture.exe` 是内部后台副本，使用外层 `app\LightCapture.exe` 启动。源码仓库不包含原生依赖二进制、录像或个人配置。

## 使用与限制

默认新配置保留最近 60 秒、压缩缓存 512 MB；达到容量上限时可保存的时长会缩短。OBS 以关键帧为单位保留数据，显示值是估算值，整个程序的内存占用会高于缓存载荷。

配置与日志保存在 `%LOCALAPPDATA%\LightCapture`；视频默认保存在当前用户“视频”目录下的 `LightCapture`。开机启动只修改当前用户的 `LightCapture` Run 项，不要求整套程序以管理员身份运行；FPS 首次开启需要独立采集进程的管理员授权。

尚未验证所有游戏、独占全屏模式切换、HDR、多显示器或长时间运行。部分游戏、反作弊及受保护内容可能限制捕获；持续黑屏或冻结画面也不一定能被健康检查识别。FPS 显示的是 Present 提交频率，浮窗在独占全屏下可能被遮挡。FPS 的跨游戏兼容性仍需完善。

## 验证

以下命令验证构建、FPS 管道、快捷键迁移、截图保存和识图请求。截图测试默认使用生成的图像和模拟接口。

```powershell
dotnet build src/LightCapture.csproj -c Release
dotnet run --project capture-tests/CaptureRegression.csproj -c Release -- --hybrid-files
dotnet run --project tests/FpsRegression.csproj -c Release
dotnet run --project hotkey-tests/HotkeyRegression.csproj -c Release
dotnet run --project screenshot-tests/ScreenshotRegression.csproj -c Release -- --ui
```

其他测试：

- `startup-tests/StartupRegression.csproj`：实际隐藏设置窗体和当前用户启动项；会短暂修改轻录启动项并在 finally 恢复。请在本机知情运行，不要与正在修改启动设置的轻录同时运行。
- `gif-tests/GifRegression.csproj`：区域几何、参数迁移、真实 GIF 导出、静态色块、画幅比例与动画时长。将下载后的 `tools` 目录加入 PATH 可测试 gifski 路径；不提供 gifski 则测试 FFmpeg 兼容路径。
- `capture-tests/CaptureRegression.csproj`：旧 FFmpeg 捕获后端的恢复回归；当前主录制后端是 libobs。
- 截图测试的 `--ui` 在独立 Windows 桌面测试拖选和取消。`--capture` 在内存中测试本机显示器快照。`--live` 通过本机 10808 代理向 Google 发送测试程序绘制的英文 EXIT 标牌。
- 构建后运行 `app\LightCapture.exe --obs-self-test C:\Temp\LightCaptureTest` 验证真实显示器、NVENC、回放、缓存淘汰和后台恢复；`--obs-self-test-wgc` 验证 WGC。会录制当前屏幕并写入指定目录，不会自动操作前台游戏。

原生捕获和 GIF 测试需要相应的桌面、GPU 和 FFmpeg 环境。CI 验证应用构建、Hybrid MP4 文件处理、FPS、快捷键、离线截图回归，并构建 GIF 测试程序。

## 源码结构

| 位置 | 用途 |
| --- | --- |
| `src/MainWindow.cs` | 托盘菜单、设置和快捷键 |
| `src/ObsCaptureEngine.cs` | 捕获后台控制、状态监测与恢复 |
| `src/ObsWorker.cs`、`src/ObsNative.cs` | libobs 原生接口、捕获和输出 |
| `src/GifRecorder.cs`、`src/RegionSelector.cs` | 区域 GIF |
| `src/DesktopScreenshot.cs`、`src/ScreenshotResultWindow.cs`、`src/GeminiVision.cs` | 选区 PNG、识图结果和 Gemini 接口 |
| `src/FpsMonitor.cs` | PresentMon 采集、解析和 FPS 浮窗 |
| `Build-OBS.ps1` | 构建并打包所需 OBS 模块 |

## 开源许可

LightCapture 源码采用 **GPL-2.0-or-later**，见 [LICENSE](LICENSE)。

OBS Studio、FFmpeg、PresentMon、NAudio 等组件各自保留原许可和版权声明。gifski 作为独立命令行程序运行，采用 AGPL-3.0-or-later，许可文本随它放在 `tools/gifski-LICENSE.txt`。来源见 [third-party-notices](third-party-notices/README.md)。本项目不隶属于 OBS Project、NVIDIA、Intel 或 gifski 作者。
