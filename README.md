# Timedis

课堂用轻量级桌面时钟（Windows / C# WinForms / .NET Framework 4.0–4.8）。无边框、不占任务栏、自绘无闪烁，支持定时提醒、外观自定义、鼠标穿透与躲避、命令行控制，适合投影或讲台电脑常驻显示。解压即用，配置写在 exe 同级的独立目录里：标准版 `data time\`，贝塔版 `data time-bate\`；配置文件不写注册表（默认开启开机自启时，会在当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写入一条启动项，可在设置中关闭）。

本仓库包含两个版本：

| 名称 | 目录 | 当前版本 | 说明 |
| --- | --- | --- | --- |
| timedis | `source/Timedis/` | V1.0.4 | 标准版，日常使用选这个 |
| timedis-bate | `source/Timedis-bate/` | V1.1.0 | 多一组扩展功能（置顶提升、横幅滚动、逐字拉出、提醒后执行命令等），可同机共存 |

## 目录

```
source/Timedis/      timedis V1.0.4 源码（build.ps1、README.md、td/）
source/Timedis-bate/    timedis-bate V1.1.0 源码（build.ps1、README.md、td/）
release/             已编译成品，两个版本各 5 个框架
```

## 成品

`release/` 下按 `timedis V版本号_net最低要求.exe` 命名（贝塔版在 timedis 后加 `-bate`），例如 `timedis V1.0.4_net4.0.exe`、`timedis-bate V1.1.0_net4.0.exe`：

| 文件 | 适用系统 |
| --- | --- |
| `*_net4.0.exe` | 装了 .NET Framework 4.0 及以上的电脑（兼容面最广，Win7 老机器优先选这个） |
| `*_net4.5.exe` | 装了 4.5 / 4.5.1 / 4.5.2 及以上 |
| `*_net4.6.exe` | 装了 4.6 / 4.6.1 / 4.6.2 及以上 |
| `*_net4.7.exe` | 装了 4.7 / 4.7.1 / 4.7.2 及以上 |
| `*_net4.8.exe` | 装了 4.8（Win10 1809 以后与 Win11 默认自带） |

同一个版本号下这五个 exe 功能完全一致，只是编译时引用的框架不同：低版本可以在高版本框架上运行，反之不行。不确定装了什么框架时，直接选数字最小的那个；双击提示缺少 .NET Framework 就换数字更大的再试。

两版相互独立，配置目录不同，可同机同目录共存。每个 exe 旁边要有同名的 `.exe.config`，一起解压即可。同一目录下的五个框架变体视为同一产品：共用单实例互斥、命令行控制与一条开机自启项，换用另一框架 exe 时不会重复启动或在注册表里留下多条自启项。

## 构建

需要 .NET SDK（4.8 或更高）：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\Timedis\build.ps1
powershell -ExecutionPolicy Bypass -File ".\source\Timedis-bate\build.ps1"
```

每个脚本一次编译 net40 / net45 / net46 / net47 / net48 五个目标，产物按 `release\` 的命名规则落在各自 `dist\` 下。Linux 上也能交叉编译，但没有验证过运行。

## 说明

- 仓库只提交源码、文档与已编译成品，不含任何运行时的配置、日志或个人数据。
- 完整功能说明、命令行参数、配置项见 `source/Timedis/td/README.md`；Timedis-bate 的差异见 `source/Timedis-bate/README.md`。
- 两个版本配置独立，可装在同一台机器上。
- `release/timedis V1.0.4/` 与 `release/timedis-bate V1.1.0/` 下的 exe 均由本仓库最新源码用 .NET SDK 编译生成，已逐项核对产物与配套配置；本轮已在 Windows 真机（2560×1440、125% 缩放、.NET Framework 4.8）上运行复测：设置页六个页签、时钟显示、命令行开关均正常。
- 两版暂未附带许可证文件（LICENSE）。
