# 发行包

解压即用，不需要安装，不写注册表以外的任何个人数据；首次运行会在 exe 同级创建 `data time\` 保存本机配置。

所有文件命名规则：`产品名 版本号_.NET 最低要求_最低系统_架构.exe`

| 文件 | 适用系统 |
| --- | --- |
| `*_.NET4.0_*.exe` | 装了 .NET Framework 4.0 及以上的电脑（兼容面最广，Win7 老机器优先选这个） |
| `*_.NET4.5_*.exe` | 装了 4.5 / 4.5.1 / 4.5.2 及以上 |
| `*_.NET4.6_*.exe` | 装了 4.6 / 4.6.1 / 4.6.2 及以上 |
| `*_.NET4.7_*.exe` | 装了 4.7 / 4.7.1 / 4.7.2 及以上 |
| `*_.NET4.8_*.exe` | 装了 4.8（Win10 1809 以后与 Win11 默认自带） |

同一个版本号下这五个 exe 功能完全一致，只是编译时引用的框架不同：**低版本可以在高版本框架上运行，反之不行**。
不确定装了什么框架时，直接选数字最小的那个；如果双击提示缺少 .NET Framework，就换数字更大的再试。

两版相互独立，配置不通用：`Timedis` 为正式版，`Timedis BATE` 为试验版。

## 从源码重建

两版源码在 `source/` 下，各自带一个 `build.ps1`：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\Timedis\build.ps1
powershell -ExecutionPolicy Bypass -File ".\source\TIMEDIS BATE 版\build.ps1"
```

脚本会依次编译 net40 / net45 / net46 / net47 / net48 五个目标，产物按本目录的命名规则落在各自的 `dist\` 下。需要 Windows + .NET SDK（4.8 或更高），Linux 上也能交叉编译，但没验证过运行。

`release\` 里现有的 exe 是在 Windows 上编译并人工验证过的正式产物；脚本重建的结果用于核对源码是否与发行物一致，不会自动覆盖本目录。
