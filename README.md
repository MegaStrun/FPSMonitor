# FPSMonitor

Windows 上的便携游戏帧率监控工具。游戏进入前台时，右上角显示一行半透明白字。信息条支持鼠标穿透，不抢占游戏焦点。

```text
FPS  160   │   6.25 ms
```

## 快速开始

1. 在 GitHub 仓库的 **Releases** 中下载 `FPSMonitor-Portable-x64.zip`。运行环境为 Windows 10/11 x64 和 .NET Framework 4.8。
2. 完整解压到可写目录，保留 `engine` 文件夹，双击 `FPSMonitor.exe`。无需单独安装 PresentMon、服务或驱动。
3. 在控制面板选择显示项目并收起到托盘。切回游戏后，按 `Ctrl + Alt + F10` 可隐藏或恢复信息条。

可选指标包括 FPS、帧时间、1% Low、游戏 GPU 占用、GPU 温度、专用显存、CPU 占用和系统内存。支持调整排序、字号、不透明度、阴影、四角位置和边距。

## 日常使用

- 默认显示右上角白色半透明单行 FPS 和帧时间。面板上方为模拟预览，游戏内使用实时数据。勾选项目并用箭头排序，设置会保存到当前目录的 settings.json。
- 在「运行设置」中勾选「登录 Windows 时自动启动」。静默启动默认选中，仅影响登录自启。手动双击程序或托盘图标可重新打开控制面板。默认快捷键 Ctrl + Alt + F10 隐藏或恢复信息条。
- 自启动默认关闭。启用后仅在当前用户 HKCU\Software\Microsoft\Windows\CurrentVersion\Run 写入 FPSMonitor.Portable，路径指向本目录的 EXE。移动、删除目录前请取消勾选并退出程序。已移动时请在新位置重新勾选。
- 默认关闭窗口仅收起到托盘。要完全退出，请使用面板右下角或托盘菜单的「退出程序」。
- 默认自动识别前台全屏窗口和常见游戏安装目录。可在「游戏管理」指定游戏或排除误识别的程序。窗口模式下若无显示，请添加真正渲染画面的游戏 EXE，启动器通常不是渲染进程。启用后台隐藏时，切出后会暂停，切回后重新采集。

## 数据和限制

采集由随包提供的 Intel PresentMon 2.6.1 x64 命令行子进程完成，仅在候选窗口匹配时启动，通过 ETW 获取帧事件，用管道接收数据，不写逐帧记录。主程序与采集器都在游戏进程外运行，不注入 DLL、不读写游戏内存、不接管游戏图形调用。请遵循游戏自身规则，不能保证所有反作弊系统兼容。无边框全屏或窗口模式适合外部悬浮窗，真正的独占全屏可能看不到信息条。

- 帧率按最活跃交换链最近一秒的提交间隔计算，可能与帧生成后的显示帧率不同。1% Low 取最近 30 秒最慢 1% 帧的平均间隔换算，样本不足 100 帧时显示横线。
- CPU、内存为全系统用量。游戏 GPU 占用取该进程最忙的 GPU 引擎。专用显存、温度依赖系统性能计数器及显卡驱动，无法匹配时尝试选用专用显存占用最高的适配器。缺失项显示横线。集成显卡专用显存可能为零。
- 提示采集权限不足时，退出程序后可右键以管理员身份运行，或让管理员把当前账户加入 Performance Log Users（性能日志用户）组并重新登录。软件不会自动提权或更改用户组。
- 采集器来自 https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1 ，许可见 engine/LICENSE.txt 和 engine/THIRD_PARTY.txt。主程序会校验采集器的 SHA-256，不要单独替换它。

## 从源码构建

在 Windows x64 桌面环境下使用 PowerShell。构建脚本调用 .NET Framework 自带的 C# 编译器，无需安装 Visual Studio。首次运行会从上方官方发布页下载 PresentMon 2.6.1 x64 并校验 SHA-256。离线构建可提前将该版本放在 `vendor\PresentMon.exe`。

```powershell
.\build.ps1 -Test
```

脚本构建便携包、执行基础测试并编译集成测试。输出为 `dist\FPSMonitor-Portable-x64.zip`。仅构建时可省略 `-Test`。

如需验证真实帧采集，请在具备 ETW 权限和 Direct3D 11 支持的桌面环境中另行运行以下命令。测试使用独立的屏幕外渲染窗口，无需启动游戏。

```powershell
.\out\checks\Integration.exe
```

## 隐私与许可

主程序在本地处理帧事件。配置文件 `settings.json` 可能包含游戏安装路径，反馈问题前请隐去用户名、本机路径及其他个人信息。

FPSMonitor 源码采用 [MIT 许可证](LICENSE)。PresentMon 的[许可](vendor/LICENSE.txt)和[第三方声明](vendor/THIRD_PARTY.txt)单独保留。
