<p align="center"><img src="src/Assets/lightcapture.svg" width="96" alt="LightCapture icon"></p>

# LightCapture · 轻录

轻录是一款面向 Windows / NVIDIA 的托盘工具，提供录屏、内存即时回放、框选 GIF、截图翻译和 FPS 浮窗。当前版本为 **v0.4.0**。

录制和即时回放基于 **OBS/libobs**，在本机持续捕获选定的整块显示器。游戏画面和切回桌面的过程进入同一份回放，保存片段后继续积累最近的画面。

## 功能

- H.264 NVENC 硬件编码，WASAPI 系统声音。
- OBS 原生内存循环回放，按时间和压缩数据容量淘汰旧画面，保存时才写 MP4。
- 普通录制与回放共享编码器；普通录像先写 MKV，正常停止后无重编码转 MP4。
- 独立捕获后台进程、输出健康检查、捕获方式切换及失败重试。后台重启后回放从新画面重新累计，无法补回丢失的内容。
- 区域 GIF：默认 gifski 保色编码，FFmpeg 流式传帧，无需导出 PNG 序列或整段 SSIM 重试。可设置帧率、最长边、最长时长及质量；缺少 gifski 时使用 256 色 FFmpeg 兼容编码。
- PresentMon 提交帧率浮窗；托盘、快捷键、最小化启动、可选开机启动。
- 框选截图松手即存桌面。等两秒可自动翻译和识图，按 Enter 可跳过。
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

松手后有 **2 秒** 可以按 **Enter** 或点击「跳过识图」。跳过后 PNG 已保存在桌面。倒计时结束且文件保存成功后，轻录只将选区图像发送给 Google，结果窗口会显示可复制的简体中文译文和一两句画面说明。关闭结果窗口可取消正在等待的识图请求。

识图固定使用 **Gemini 4 Hydrogen**（`gemini-4-hydrogen`），思考等级为 **LOW**。连接通过本机 HTTP 代理 `127.0.0.1:10808`。API 密钥从 Windows 环境变量 `GEMINI_API_KEY` 或 `GOOGLE_API_KEY` 读取。代理离线、密钥缺失或额度用尽时，结果窗口显示原因，已保存的截图仍可使用。[Google 模型文档](https://ai.google.dev/gemini-api/docs/models/gemini-4-hydrogen)

## 画质与体积

普通录像和即时回放使用显示器原生分辨率，共用 H.264 NVENC 编码器。默认画质为 CQP 20，数值越低，运动纹理和文字越清晰，文件通常也越大。回放同时受时长和内存容量限制，高码率画面可能提前用满缓存。

GIF 默认最长边为 1152 像素、15 帧/秒。小于上限的选区按原尺寸输出。gifski 的色彩与运动质量默认为 85，压缩质量默认为 70。前者控制调色和运动细节，后者调低可缩小文件，调高可减少噪点，设为 0 则跟随前者。两个质量值用于 gifski，程序向它传入 BT.709 全色度画面。

升级时，原先使用 23、960 或 80 的对应默认值会分别更新。已有的其他自定义值会保留，旧版自定义 GIF 质量继续控制两个阶段。在新版里重新选择原数值并保存，之后启动会沿用你的选择。

## 从源码构建

当前以 **Windows 11 x64 + NVIDIA NVENC** 为测试环境。需要 [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)、PowerShell 和支持 NVENC 的 NVIDIA 驱动。运行构建后的框架依赖程序需要 .NET 9 Windows Desktop Runtime。

```powershell
git clone https://github.com/fzlong/LightCapture.git
cd LightCapture
.\Setup-Dependencies.ps1
.\Build-OBS.ps1
.\app\LightCapture.exe
```

依赖脚本从官方 GitHub Releases 下载并校验 **OBS Studio 32.2.2 x64**、**PresentMon 2.6.0 x64**、**gifski 1.34.0**。OBS ABI 绑定到 32.2.2，请勿直接替换为其他版本。

另行安装 [Windows FFmpeg](https://ffmpeg.org/download.html)，将 `ffmpeg.exe` 所在目录加入 PATH，或将它放入 `app\tools`。GIF 和普通录像转 MP4 会用到 FFmpeg；录制和内存回放使用随构建打包的 OBS 模块。具体所需功能见 [tools/README.md](tools/README.md)。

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

原生捕获和 GIF 测试需要相应的桌面、GPU 和 FFmpeg 环境。CI 验证应用构建、FPS、快捷键、离线截图回归，并构建 GIF 测试程序。

## 源码结构

| 位置 | 用途 |
| --- | --- |
| `src/MainWindow.cs` | 托盘菜单、设置和快捷键 |
| `src/ObsCaptureEngine.cs` | 捕获后台控制、状态监测与恢复 |
| `src/ObsWorker.cs`、`src/ObsNative.cs` | libobs 原生接口、捕获和输出 |
| `src/GifRecorder.cs`、`src/RegionSelector.cs` | 区域 GIF |
| `src/DesktopScreenshot.cs`、`src/ScreenshotResultWindow.cs`、`src/GeminiVision.cs` | 选区 PNG、识图倒计时和 Gemini 接口 |
| `src/FpsMonitor.cs` | PresentMon 采集、解析和 FPS 浮窗 |
| `Build-OBS.ps1` | 构建并打包所需 OBS 模块 |

## 开源许可

LightCapture 源码采用 **GPL-2.0-or-later**，见 [LICENSE](LICENSE)。

OBS Studio、FFmpeg、PresentMon、NAudio 等组件各自保留原许可和版权声明。gifski 作为独立命令行程序运行，采用 AGPL-3.0-or-later，许可文本随它放在 `tools/gifski-LICENSE.txt`。来源见 [third-party-notices](third-party-notices/README.md)。本项目不隶属于 OBS Project、NVIDIA、Intel 或 gifski 作者。
