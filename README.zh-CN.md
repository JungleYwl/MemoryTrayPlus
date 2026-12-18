# MemoryTray Plus

在 Windows 桌面或任务栏查看内存占用。默认的胶囊悬浮窗每 3 秒轮播占用最高的三个应用，鼠标停留即可查看各自占用的内存和百分比。

[English](README.md) · [版本说明及 SHA-256](https://github.com/JungleYwl/MemoryTrayPlus/releases/tag/v1.1.0) · [讨论区](https://github.com/JungleYwl/MemoryTrayPlus/discussions)

**[下载 Windows 免安装版 v1.1.0](https://github.com/JungleYwl/MemoryTrayPlus/releases/download/v1.1.0/MemoryTrayPlus.exe)**，保存到常用文件夹后双击运行。中文系统默认显示简体中文，其他系统默认显示英文。右键悬浮窗或托盘图标，选择 **Language / 语言** 即可切换并保存。升级时请从托盘退出旧版，再替换原位置的 EXE。当前版本未进行代码签名，Windows 可能提示安全警告。详见[签名流程](docs/signing.md)。可先核对发布页的 SHA-256 校验值。

<p align="center"><img src="docs/overview.gif" width="436" alt="前三名轮播和增长预览，使用示例数据"></p>

## 编译与启动

[代码签名政策](CODE_SIGNING_POLICY.md) · [隐私政策](PRIVACY.md) · [免费签名配置](docs/signpath.md)

建议使用 Windows 10 或 11 的 64 位桌面环境，安装 .NET Framework 4.8。项目使用 Windows Forms 和 .NET Framework 自带的 C# 编译器，无需安装 Visual Studio 或启动后端服务。

下载仓库并解压，在包含 `build.ps1` 的目录打开 PowerShell，执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\artifacts\MemoryTrayPlus.exe
```

启动后可在系统托盘看到内存百分比。若当前账号可提升权限，Windows 可能弹出管理员授权提示。取消后仍可监控，部分进程的详情和操作会受限。

## 日常使用

![五种桌面显示模式及横向、纵向任务栏预览](docs/modes.png)

| 想做什么 | 操作 |
| --- | --- |
| 看内存前三名 | 在胶囊上悬停，或点击左侧百分比。点列表中的应用可临时预览，随后继续轮播。 |
| 找出内存增长最快的应用 | 点击胶囊中的应用名进入「内存排行」，或右键打开「增长排行」。 |
| 减少遮挡 | 右键切换胶囊、迷你、极简、日常、详细五种模式。可拖动悬浮窗，或设置常驻角落、全屏隐藏、鼠标穿透。 |
| 放到任务栏 | 右键勾选「在任务栏显示」。程序适配主任务栏的横向或纵向布局，空位不足时暂时只显示托盘图标。 |
| 收起或恢复 | 点击其他窗口可收起已打开的面板。左键单击托盘图标隐藏或恢复悬浮窗，右键可打开设置或退出。 |

应用占用按同名进程的工作集合计，百分比以整机物理内存为分母。多个进程可能共享内存，因此各项之和可能与系统总占用不同。

<p align="center"><img src="docs/rank-sample.png" width="49%" alt="内存排行"><img src="docs/growth.png" width="43%" alt="增长排行"></p>

## 游戏前的一键清理

<p align="center"><img src="docs/games.png" width="40%" alt="选择游戏"><img src="docs/cleanup.png" width="49%" alt="三角洲行动清理示例"></p>

1. 右键打开「一键清理」，点击「选择游戏」。支持三角洲行动、英雄联盟、无畏契约、反恐精英 2 等 [25 款游戏](Games.cs)。自动识别时，优先选择正在运行且占用最高的游戏。
2. 选择「按需推荐」或手动勾选应用。首次使用时按游戏预估用量，积累数据后参考本次和最近三次游戏的内存峰值，并留出 1 至 2 GiB 余量。推荐优先考虑影音应用和浏览器。
3. 点击「保存为默认」可为当前游戏记住清单。下次打开时自动勾选，仍需手动确认执行。
4. **先保存工作，再核对清单并确认清理。** 有窗口的应用会收到正常关闭请求。手动选择的后台进程可能被强制结束，未保存的数据可能丢失。

清理会跳过已识别的游戏、反作弊组件、常用语音工具和受保护进程。执行前会复核进程身份。实际释放量取决于应用是否退出及其共享内存情况。

## 温度、记录与隐私

- **温度**会标注传感器来源。可读取 LibreHardwareMonitor 或 OpenHardwareMonitor 通过 WMI 提供的 CPU、GPU 温度，也可读取系统热区或 NVMe 硬盘温度。连续采样约一分钟后显示同一传感器的温差。没有可用传感器时显示暂无读数。
- **记录与提醒**可从「历史记录与异常」查看。可设置内存、CPU、系统盘剩余空间、半小时内存增长和网络延迟等阈值，弹出提醒默认关闭。
- **本地数据**保存在 `%LOCALAPPDATA%\MemoryTrayPlus\`。设置文件为 `settings.json`，历史和异常记录为 `history.txt`、`events.txt`，游戏配置为 `games-clean.json`。这些文件可能包含应用名、程序路径和内存占用记录，分享日志前请先检查。
- **网络延迟**默认通过 Ping 检测本机网关，也可以在设置中指定主机名或 IP。

## 运行测试

在已登录的 Windows 桌面运行以下命令。测试期间可能短暂显示测试窗口。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

测试覆盖温度变化、任务栏布局、五种显示模式、列表滚动、窗口收起、游戏推荐和进程关闭确认。进程关闭测试只操作专门启动的示例程序。测试生成的预览图可能包含本机应用名称，脚本会在测试结束时清理临时目录。

[MIT 许可证](LICENSE)
