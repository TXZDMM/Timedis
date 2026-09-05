# Timedis 课堂时钟

教学场景轻量级桌面时钟：单文件 `timedis.exe`（仅 **56 KB**），全程无音频、纯时间显示，支持命令行控制、全维度外观自定义、四角快捷定位与本地配置持久化。

## 一、仓库结构

| 路径 | 说明 |
|---|---|
| `*.cs` | C# 源码（.NET Framework 4.8 + WinForms） |
| `timedis.csproj` | 项目文件（TargetFramework=net48） |
| `app.manifest` | 应用清单（DpiAware 等） |
| `README.md` | 本文档 |
| `%LOCALAPPDATA%\timedis\config.json` | 运行时配置（首次运行自动生成，不入库） |

**发行版**：执行 `dotnet publish -c Release` 后生成于 `bin\Release\net48\publish\timedis.exe`（单文件约 56 KB，Windows 10/11 自带运行库，U 盘即拷即用）。

## 二、快速使用

```
timedis                  启动时钟（首次默认：右上角、粗体白字黑描边、鼠标不穿透、置顶、不显示秒）
timedis -exit / -e       退出正在运行的时钟（唯一合法退出方式之一）
timedis -help / -h       查看命令行帮助
```

> 说明：程序**首次运行（无配置文件时）默认不穿透**，可直接用鼠标左键拖动时钟、右键呼出菜单与设置。
> 若在设置中开启「鼠标穿透（左右键均穿透）」，时钟悬浮在课件角落完全不影响鼠标操作；
> 穿透状态下鼠标无法操作时钟，请用命令行控制：
> `timedis -settings` 打开设置面板、`timedis -pierce off` 临时关闭穿透。

## 三、命令行控制一览

| 命令 | 作用 |
|---|---|
| `-exit` / `-e` | 退出时钟 |
| `-settings` / `-s` | 打开设置面板 |
| `-pierce [on\|off]` | 鼠标穿透（缺省=切换） |
| `-top [on\|off]` | 始终置顶（缺省=切换） |
| `-sec [on\|off]` | 显示秒数（缺省=切换） |
| `-hour [on\|off]` | 24 小时制（缺省=切换） |
| `-autostart [on\|off]` | 开机自启（缺省=切换） |
| `-pos 左上\|右上\|左下\|右下` | 四角定位 |
| `-opacity 10~100` | 窗口透明度 |
| `-fontsize 12~288` | 字体大小（像素） |

带参数启动不会新建窗口，指令直接作用于运行中的实例；参数不区分大小写。

## 四、鼠标交互（穿透关闭时）

- **左键拖动**：移动窗口，靠近屏幕边缘自动吸附（20px），松手后坐标自动保存
- **右键菜单**：设置 / 显示秒数 / 鼠标穿透 / 始终置顶 / 开机自启 / 退出程序

## 五、设置面板

右键菜单或 `timedis -settings` 打开，所有修改**实时生效并自动保存**，关闭无需确认。

- **外观**：字体、字号、字重、文字颜色、描边宽度、描边颜色、背景填充色+不透明度、窗口透明度、窗口缩放、自定义宽高
- **位置**：多屏选择、四角一键定位、坐标微调
- **功能**：始终置顶、显示秒数、鼠标穿透、开机自启、12/24 小时制

## 六、退出与自保护

严格遵守「仅用户主动操作可退出」，仅两条合法退出路径：

1. 右键菜单 →「退出程序」（穿透关闭时）
2. 命令行 `timedis -exit` / `-e`

以下方式全部被拦截：Alt+F4、任务栏右键关闭、系统 `WM_CLOSE`、`WM_SYSCOMMAND(SC_CLOSE)`。

> 已知边界：Windows 任务管理器的「结束任务」属于系统级强制终止（TerminateProcess），
> 任何用户态程序都无法拦截，这是唯一无法防御的途径（其余关闭方式均已被消息层拦截）。

## 七、开机自启

- 用户级注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，无需管理员权限
- 启动时自动校验注册表与配置一致性（配置开启但缺失则补写）
- 注册表被组策略限制时自动降级为启动文件夹快捷方式

## 八、技术要点

- 无边框、无任务栏图标、不占 Alt+Tab（工具窗口）
- 分层窗口 `UpdateLayeredWindow` 自绘渲染：GDI+ 双缓冲位图（预乘 alpha），透明背景 + 文字描边 + 整体透明度
- 100ms 定时器刷新，与系统时间同步；文本未变化不重绘，零资源浪费
- 全局互斥量 `Global\timedis_mutex` 单实例保护
- 跨进程通信：`RegisterWindowMessage` + 按固定标题 `TimedisClock` 定位主窗口 + `SendMessage`
- 配置实时写盘（临时文件 + 原子替换），损坏/缺失自动回退默认值
- 右键菜单使用**单例复用**（不在 Closed 事件中 Dispose），避免点击菜单项触发 `ObjectDisposedException`；菜单弹出后强制 `SetForegroundWindow` 激活，确保分层窗口下菜单点击正常
- 配置 JSON 采用内置轻量序列化（`Json.cs`），无第三方依赖，兼容 .NET Framework

## 九、兼容性

- Windows 7 SP1 ~ Windows 11（.NET Framework 4.8：Windows 10/11 系统自带；Win7 需系统已安装 .NET Framework 4.8）
- 单 EXE 仅 56 KB，无需安装任何运行库，适配机房还原系统
- 无管理员权限需求

## 十、重新构建

```bash
dotnet publish -c Release -o <输出目录>
```

构建产物：`timedis.exe`（单文件，约 56 KB）。

## 十一、AI 使用报告

本程序源码由作者（TXZDMM）编写，代码完成后使用 AI 进行整理；README 等其余文档由 AI 编写。因编码过程中错误较多，AI 执行了代码重排序与修正。
