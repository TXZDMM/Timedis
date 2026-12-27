# 发行包

解压即用，不需要安装；首次运行会在 exe 同级创建配置目录：标准版 `data time\`，贝塔版 `data time-bate\` 与 `userdata\`（自定义音频放 `userdata\`）。

所有文件命名规则：`timedis V版本号_net最低要求.exe`（测试版在 timedis 后加 `-bate`），例如 `timedis V1.0.8_net4.0.exe`、`timedis-bate V1.1.4_net4.0.exe`。同名的 `.exe.config` 必须和 exe 放在一起。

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

## 提醒文字的长度上限

提醒面板是单行的：文字放不下时先自动缩小字号（下限为原字号的 25%），仍放不下就会裁掉末尾。
按 48 像素字号估算，一行大约能完整显示 150 字上下的通知；超过这个量级会被截断，同时日志里会写一条「提醒文字过长」的记录，不会静默丢字。

需要更长内容时用贝塔版：设置里的「自动换行」会把提醒改成多行并自动加高面板，单条规则也可以单独勾「滚动显示」让文字横向滚过。

两个产品相互独立，配置目录分开：`timedis`（V1.0.8，`data time\`）与 `timedis-bate`（V1.1.4，`data time-bate\`），可同机共存。同一目录下的五个框架变体视为同一产品，共用单实例互斥、命令行控制和一条开机自启项（`Timedis_autostart` / `Timedis-bate_autostart`）。

设置 → 关于 → 卸载程序会删除当前产品同目录下的各框架 exe/config、对应配置目录和开机自启项，不会删除另一版本的文件与配置；同目录还有贝塔版时，标准版卸载会保留 `data time\`，避免误删尚未迁移的旧共享配置。

## 从源码重建

源码在 `source/` 下，各自带一个 `build.ps1`：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\Timedis\build.ps1
powershell -ExecutionPolicy Bypass -File ".\source\Timedis-bate\build.ps1"
```

脚本会依次编译 net40 / net45 / net46 / net47 / net48 五个目标，产物按本目录的命名规则落在各自的 `dist\` 下。需要 Windows + .NET SDK（4.8 或更高），Linux 上也能交叉编译，但没验证过运行。

`release\timedis V1.0.8\` 与 `release\timedis-bate V1.1.4\` 下的 exe 均由本仓库最新源码用 .NET SDK 编译生成，已逐项核对产物与配套配置。

本版 V1.0.8 / V1.1.4 修复三处稳定性问题：标准版窗口关闭后主定时器、动效定时器、校时定时器与防烧屏定时器一并停止；配置文件损坏时的隔离文件名改为毫秒时间戳并在重名时追加序号；切换“显示秒数”时重置刷新基准，不再把这次正常切换记成“刷新延迟”。两版 10 个 exe 由同一份源码二次重建并逐字节比对一致，配置层离线回归 30 项通过，net4.8 变体已在 Windows 真机上完成启动存活、单实例保护、命令行开关送达、配置写入与退出测试；net4.0 / 4.5 / 4.6 / 4.7 变体本轮只核对编译产物与配置文件，未在真机逐项点开界面。

脚本重建的结果不会自动覆盖本目录。
