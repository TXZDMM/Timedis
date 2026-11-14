# Timedis

课堂用轻量级桌面时钟（Windows / C# WinForms / .NET Framework 4.8）。

无边框、无任务栏图标、自绘无闪烁，支持命令行控制、定时提醒、鼠标躲避与开机自启，适合投影或讲台电脑常驻显示。

## 特性

- 时钟文字：字体、字号、字重、颜色、描边、背景与不透明度、窗口透明度与缩放
- 位置：多屏选择、四角一键定位、坐标微调、时钟文字与年月日文字各自独立对齐
- 提醒：按天 / 工作日 / 指定日期定时弹出，面板按文字长度自适应、带缓动拉出，默认不移动时钟
- 防打扰：鼠标躲避（缩成小方块）、鼠标穿透、定时置顶
- 守护：单实例、防误关、崩溃日志、可选 HTTP 时间校准
- 命令行：`timedis exit` / `timedis setting` / `timedis -pierce` / `timedis testclock` 等

## 目录

```
td/            工程目录（源码、app.manifest、README）
td/README.md   完整功能说明与命令行手册
```

## 构建

需要 .NET SDK（目标框架 net48，无第三方依赖）：

```powershell
cd td
dotnet build -c Release
dotnet publish -c Release -o ..\dist -p:DebugType=None -p:DebugSymbols=false
```

发布目录即绿色版：`timedis.exe` 与 `timedis.exe.config`，首次运行会在 exe 同级创建 `data time\` 保存配置。

运行时数据（`data time\`、`clock.json`、日志、`bin`/`obj`）已在 `.gitignore` 中排除，仓库只含源码。

## 说明

- 仓库只提交源码与文档，不含任何运行时配置、日志或构建产物。
- 完整功能说明、命令行参数、配置项与构建细节见 `td/README.md`。
