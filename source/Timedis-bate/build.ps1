# timedis-bate 构建：一次产出 net40 / net45 / net46 / net47 / net48 五个目标框架
# 用法： powershell -ExecutionPolicy Bypass -File .\build.ps1 [-OutDir <目录>]
# 产物默认落在本目录 dist\ 下，文件名与 release\ 的发行命名一致，便于逐字节比对。
param(
    [string]$OutDir = ""
)

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src  = Join-Path $root "td"
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $root "dist" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$version = "1.1.0"
$targets = [ordered]@{
    "net40" = ".NET4.0"
    "net45" = ".NET4.5"
    "net46" = ".NET4.6"
    "net47" = ".NET4.7"
    "net48" = ".NET4.8"
}

$failed = @()
foreach ($tf in $targets.Keys) {
    $stage = Join-Path $OutDir $tf
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    Write-Host ("[build] " + $tf) -ForegroundColor Cyan
    dotnet publish $src -c Release -f $tf -o $stage -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { $failed += $tf; continue }

    Get-ChildItem $stage -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

    $v = $tf -replace '^net', ''
    $netVer = $v.Substring(0, 1) + "." + $v.Substring(1)
    $name = "timedis-bate V${version}_net" + $netVer
    Copy-Item (Join-Path $stage "timedis2.exe") (Join-Path $OutDir ($name + ".exe")) -Force
    $cfg = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup>
    <supportedRuntime version="v4.0" sku=".NETFramework,Version=v$netVer" />
  </startup>
</configuration>
"@
    # 固定 ASCII，避免 Windows PowerShell 5 的 UTF8 编码写入 BOM
    Set-Content -Path (Join-Path $OutDir ($name + ".exe.config")) -Value $cfg -Encoding ASCII
}

if ($failed.Count -gt 0) {
    Write-Host ("构建失败：" + ($failed -join ", ")) -ForegroundColor Red
    exit 1
}
Write-Host ("OK -> " + $OutDir) -ForegroundColor Green
