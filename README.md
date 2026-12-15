# Timedis

课堂用轻量级桌面时钟（Windows / C# WinForms / .NET Framework 4.0–4.8）。无边框、不占任务栏、自绘无闪烁，支持定时提醒、外观自定义、鼠标穿透与躲避、命令行控制，适合投影或讲台电脑常驻显示。解压即用，配置写在 exe 同级的 `data time\` 里，不写注册表。

本仓库包含两个版本：

| 名称 | 目录 | 当前版本 | 说明 |
| --- | --- | --- | --- |
| Timedis | `source/Timedis/` | 1.0.4 | 基础版，日常使用选这个 |
| Timedis 2 | `source/Timedis 2/` | 1.1.0 | 多一组扩展功能（置顶提升、横幅滚动、逐字拉出、提醒后执行命令等），可同机共存 |

## 目录

```
source/Timedis/      Timedis 1.0.4 源码（build.ps1、README.md、td/）
source/Timedis 2/    Timedis 2 1.1.0 源码（build.ps1、README.md、td/）
release/             已编译成品，两个版本各 5 个框架
```

## 成品

`release/` 下按 `产品名 版本号_.NET最低要求_最低系统_架构.exe` 命名：

| 文件 | 适用系统 |
| --- | --- |
| `*_.NET4.0_*.exe` | 装了 .NET Framework 4.0 及以上的电脑（兼容面最广，Win7 老机器优先选这个） |
| `*_.NET4.5_*.exe` | 装了 4.5 / 4.5.1 / 4.5.2 及以上 |
| `*_.NET4.6_*.exe` | 装了 4.6 / 4.6.1 / 4.6.2 及以上 |
| `*_.NET4.7_*.exe` | 装了 4.7 / 4.7.1 / 4.7.2 及以上 |
| `*_.NET4.8_*.exe` | 装了 4.8（Win10 1809 以后与 Win11 默认自带） |

同一个版本号下这五个 exe 功能完全一致，只是编译时引用的框架不同：低版本可以在高版本框架上运行，反之不行。不确定装了什么框架时，直接选数字最小的那个；双击提示缺少 .NET Framework 就换数字更大的再试。

两版相互独立，配置不通用。每个 exe 旁边要有同名的 `.exe.config`，一起解压即可。

## 构建

需要 .NET SDK（4.8 或更高）：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\Timedis\build.ps1
powershell -ExecutionPolicy Bypass -File ".\source\Timedis 2\build.ps1"
```

每个脚本一次编译 net40 / net45 / net46 / net47 / net48 五个目标，产物按 `release\` 的命名规则落在各自 `dist\` 下。Linux 上也能交叉编译，但没有验证过运行。

## 说明

- 仓库只提交源码、文档与已编译成品，不含任何运行时的配置、日志或个人数据。
- 完整功能说明、命令行参数、配置项见 `source/Timedis/td/README.md`；Timedis 2 的差异见 `source/Timedis 2/README.md`。
- 两个版本使用不同的程序名（`timedis.exe` / `timedis2.exe`）与互斥区，可装在同一台机器上。
- `release/Timedis 1.0.4/` 的 exe 为 Windows 上编译并人工验证过的产物，未改动；`release/Timedis 2 1.1.0/` 的 exe 是为配合改名（产品名与托盘文字由 Timedis BATE 改为 Timedis 2）用 .NET SDK 交叉编译重新生成的，已核对元数据，尚未在 Windows 真机复测。
- 两版暂未附带许可证文件（LICENSE）。
