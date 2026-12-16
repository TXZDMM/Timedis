# 发行包

解压即用，不需要安装；首次运行会在 exe 同级创建配置目录：标准版 `data time\`，贝塔版 `data time-bate\`（自定义音频放 `userdata\`）。

所有文件命名规则：`timedis V版本号_net最低要求.exe`（测试版在 timedis 后加 `-bate`），例如 `timedis V1.0.4_net4.0.exe`、`timedis-bate V1.1.0_net4.0.exe`。同名的 `.exe.config` 必须和 exe 放在一起。

## 命名规则

| 用途 | 正式版 | 测试版 |
| --- | --- | --- |
| 发行包与文件名前缀 | `timedis` | `timedis-bate` |
| 界面与关于页产品名 | `Timedis` | `Timedis-bate` |
| 源码目录 | `source/Timedis` | `source/Timedis-bate` |
| 内部可执行文件名 | `timedis.exe` | `timedis2.exe`（保留旧文件名，兼容已有配置与 `timedis2` 命令） |

`-bate` 是沿用既有发行包的固定拼写，不与 `beta` 混用。

| 文件 | 适用系统 |
| --- | --- |
| `*_net4.0.exe` | 装了 .NET Framework 4.0 及以上的电脑（兼容面最广，Win7 老机器优先选这个） |
| `*_net4.5.exe` | 装了 4.5 / 4.5.1 / 4.5.2 及以上 |
| `*_net4.6.exe` | 装了 4.6 / 4.6.1 / 4.6.2 及以上 |
| `*_net4.7.exe` | 装了 4.7 / 4.7.1 / 4.7.2 及以上 |
| `*_net4.8.exe` | 装了 4.8（Win10 1809 以后与 Win11 默认自带） |

同一个版本号下这五个 exe 功能完全一致，只是编译时引用的框架不同：**低版本可以在高版本框架上运行，反之不行**。
不确定装了什么框架时，直接选数字最小的那个；如果双击提示缺少 .NET Framework，就换数字更大的再试。

两个产品相互独立，配置目录分开：`timedis`（V1.0.4，`data time\`）与 `timedis-bate`（V1.1.0，`data time-bate\`），可同机共存。

设置 → 关于 → 卸载程序会删除当前产品同目录下的各框架 exe/config、对应配置目录和开机自启项，不会删除另一版本的文件与配置。

## 从源码重建

源码在 `source/` 下，各自带一个 `build.ps1`：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\Timedis\build.ps1
powershell -ExecutionPolicy Bypass -File ".\source\Timedis-bate\build.ps1"
```

脚本会依次编译 net40 / net45 / net46 / net47 / net48 五个目标，产物按本目录的命名规则落在各自的 `dist\` 下。需要 Windows + .NET SDK（4.8 或更高），Linux 上也能交叉编译，但没验证过运行。

`release\timedis V1.0.4\` 与 `release\timedis-bate V1.1.0\` 下的 exe 均由本仓库最新源码用 .NET SDK 编译生成，已逐项核对产物与配套配置；本轮未在 Windows 真机或模拟器中运行复测。脚本重建的结果不会自动覆盖本目录。

---

## 轻刃PE v1.0.9

自制 WinPE 系统盘制作工具 + PE 桌面外壳，原生 Win32 C++17，不依赖 .NET / VC 运行库。

| 文件 | 作用 |
| --- | --- |
| `LightbladeMaker.exe` | 制作工具（图形向导 / 命令行），把 U 盘做成轻刃 PE 启动盘 |
| `LightbladeShell.exe` | PE 内桌面外壳与工具集，由制作工具注入 `boot.wim`，不要在 Windows 上单独双击 |
| `payload\` | 注入 PE 的脚本与说明文件，须与两个 exe 放在一起 |
| `README-使用说明.md`、`技术说明.md`、`8GB空盘测试清单.md`、`预览\` | 使用与实现文档 |

源码在 `source\轻刃PE\`（`source/` 源码、`tests/` 单测、`payload/` 注入文件），重建方法见 `source\轻刃PE\README.md`。
