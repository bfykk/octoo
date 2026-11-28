# 冷月硬件采集（octoo）

独立的本机硬件信息采集工具：打开就能读 CPU / 主板 / BIOS / 内存 / 显卡 / 硬盘 / 网卡 / 蓝牙，并可选一键导出 ACPI 表（含 DSDT），生成的硬件报告可直接导入 **冷月定制（LYEFI）** 生成 EFI，不必先打开主程序。

- 单文件 exe，C# WinForms，无需安装 .NET 运行时之外的任何依赖
- 界面为 Fluent（WinUI）风格，与冷月定制一致：自绘标题栏、深色/浅色主题（默认跟随系统）、圆角卡片
- ACPI 导出为普通权限直读，点一下直接导出，不弹 UAC 确认
- 输出文件夹按「机型-EFI-代数-CPU」命名，与冷月定制输出 EFI 的命名格式一致

## 下载

在 [Releases](https://github.com/bfykk/octoo/releases) 下载 `octoo-1.0.0-windows-x64.zip`，解压后双击 `冷月硬件采集.exe`。

## 使用

1. 选输出目录（默认 `桌面\冷月硬件报告`）
2. 点「开始检测硬件」，几秒完成
3. （可选）点「导出 ACPI 表」，用于冷月定制的「定制 SSDT」
4. 打开冷月定制 → 配置EFI → 导入硬件资料，硬件报告选 `输出目录\机型-EFI-代数-CPU\sysInfo.txt`，ACPI 目录选同文件夹下的 `ACPI`

输出结构：

```
冷月硬件报告\
  HONOR-BRN-GXXX-EFI-13代-i5-13500H\
    sysInfo.txt        硬件报告（UTF-8 JSON）
    ACPI\              40+ 个 .aml，其中正好 1 个 DSDT
```

同一台机器重复采集会覆盖同名文件夹；换机器自动另建。

### 命令行

```
冷月硬件采集.exe --detect <输出目录>    只采集硬件报告
冷月硬件采集.exe --acpi   <输出目录>    只导出 ACPI 表
```

## 构建

需要 Windows 自带的 .NET Framework 编译器，无其他依赖：

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /platform:x64 /optimize ^
  /out:冷月硬件采集.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  /r:System.Core.dll /r:mscorlib.dll src\Program.cs
```

编译产物需与 `tools\sysInfo.exe`、`tools\acpidump.exe` 保持相对位置（`tools` 目录与 exe 同级）。

## 仓库结构

```
src\Program.cs        主程序源码（Core + UI + CLI）
docs\使用说明.txt      给最终用户的使用说明
LICENSE               AGPL-3.0
```

## 依赖与许可

- 采集核心复用 [JeoJay127/RapidEFI-Tool](https://github.com/JeoJay127/RapidEFI-Tool)（AGPL-3.0）随附的 `sysInfo.exe`、`acpidump.exe`，Release 压缩包内已包含
- 本项目因其分发上述组件，整体按 **AGPL-3.0** 授权，见 LICENSE
- `acpidump` 出自 Intel ACPI Component Architecture（BSD 许可）

## 免责

仅供个人研究与本机硬件信息查看使用。修改固件、ACPI 表存在风险，请自行评估。
