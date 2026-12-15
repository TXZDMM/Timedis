# Timedis 正式版

Timedis 课堂时钟正式版，当前版本 **1.0.4**。完整功能说明、命令行参数与配置项见 `td/README.md`。

## 目录

```
build.ps1      多框架构建脚本（net40 / net45 / net46 / net47 / net48）
td/            工程目录（源码、app.manifest、README）
td/README.md   完整功能说明与命令行手册
```

## 构建

需要 .NET SDK（4.8 或更高）：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

脚本依次编译五个目标框架，产物按 `release\` 的命名规则落在本目录 `dist\` 下；单目标调试可直接 `dotnet build td -c Release -f net48`。

## 说明

- 仓库只提交源码与文档，不含任何运行时配置、日志或构建产物。
- 运行时数据（`data time\`、`bin`/`obj`、`dist\`）已在 `.gitignore` 中排除。
