// 冷月硬件采集 —— 独立硬件信息采集工具
// 与 冷月定制(LYEFI) 共用同一套采集工具(sysInfo.exe / acpidump.exe)，
// 导出的目录结构与 LYEFI 自身「导出硬件报告」完全一致，可直接被 LYEFI 导入。
//
// 用法：
//   1) 图形界面：直接双击运行
//   2) 命令行：冷月硬件采集.exe --detect <输出目录>   只采集硬件报告
//              冷月硬件采集.exe --acpi   <输出目录>   只导出 ACPI 表

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LenYueHardware
{
    internal class ReportResult
    {
        public string Dir = "";
        public string Model = "";
        public string FilePath = "";
        public Dictionary<string, object> Data;
        public string Summary = "";
    }

    internal static class Core
    {
        public const string ReportFolderName = "LYEFI-HardwareReport";
        public const string AcpiFolderName = "ACPI";

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        public static void CliWrite(string text)
        {
            try
            {
                AttachConsole(-1);
                TextWriter w = Console.Out;
                if (w != null)
                {
                    w.WriteLine(text);
                    w.Flush();
                }
            }
            catch { }
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "lenyue_hw.log"), text + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        public static string ToolDir()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string candidate = Path.Combine(exeDir, "tools");
            if (Directory.Exists(candidate)) return candidate;
            return exeDir;
        }

        public static string SysInfoExe()
        {
            return Path.Combine(ToolDir(), "sysInfo.exe");
        }

        public static string AcpiDumpExe()
        {
            return Path.Combine(ToolDir(), "acpidump.exe");
        }

        public static string ReportDir(string outputRoot, string model)
        {
            return Path.Combine(outputRoot, SanitizeName(model));
        }

        /// <summary>根目录下已有的报告文件夹（含 sysInfo.txt 的那一个）。</summary>
        public static string ExistingReportDir(string outputRoot)
        {
            try
            {
                if (!Directory.Exists(outputRoot)) return null;
                foreach (string d in Directory.GetDirectories(outputRoot))
                {
                    if (File.Exists(Path.Combine(d, "sysInfo.txt"))) return d;
                }
            }
            catch { }
            return null;
        }

        /// <summary>从硬件报告里取机型名（厂商 + 机型）。</summary>
        public static string ModelOf(Dictionary<string, object> report)
        {
            string model = "";
            Dictionary<string, object> sys = FirstDict(report, "System");
            if (sys != null)
            {
                model = Str(sys, "Model");
                if (model.Length == 0) model = Str(sys, "Product");
            }
            Dictionary<string, object> board = FirstDict(report, "Motherboard");
            string vendor = Str(board, "Manufacturer");
            if (model.Length == 0) model = Str(board, "Model");
            if (model.Length == 0) model = Str(board, "Product");
            if (model.Length == 0) return "未知机型";
            if (vendor.Length > 0 && model.ToUpper().IndexOf(vendor.ToUpper()) < 0)
                model = vendor + " " + model;
            return model;
        }

        /// <summary>CPU 简称，如 i5-13500H / Ryzen 5 5600X。</summary>
        public static string CpuShort(string cpuName)
        {
            if (string.IsNullOrEmpty(cpuName)) return "";
            string s = cpuName.Trim();
            s = s.Replace("Intel(R)", "").Replace("Core(TM)", "").Replace("CPU ", "").Replace("Processor", "").Replace("AMD", "");
            int g = s.IndexOf(" Gen ");
            if (g >= 0) s = s.Substring(g + 5);
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Trim();
        }

        /// <summary>CPU 代数，如 13代；AMD 统一记 Ryzen。</summary>
        public static string CpuGeneration(string cpuName)
        {
            if (string.IsNullOrEmpty(cpuName)) return "";
            string s = cpuName;
            if (s.ToUpper().IndexOf("RYZEN") >= 0 || s.ToUpper().IndexOf("THREADRIPPER") >= 0) return "Ryzen";

            // 形如 "13th Gen Intel..." / "12th Gen"
            int genIdx = s.IndexOf("th Gen");
            if (genIdx < 0) genIdx = s.IndexOf("nd Gen");
            if (genIdx < 0) genIdx = s.IndexOf("rd Gen");
            if (genIdx < 0) genIdx = s.IndexOf("st Gen");
            if (genIdx > 0)
            {
                int end = genIdx;
                int start = end;
                while (start > 0 && char.IsDigit(s[start - 1])) start--;
                if (start < end)
                    return s.Substring(start, end - start) + "代";
            }

            // 形如 i5-13500H / i7-9750H
            for (int i = 0; i < s.Length - 2; i++)
            {
                if ((s[i] == 'i' || s[i] == 'I') && "3579".IndexOf(s[i + 1]) >= 0 && s[i + 2] == '-')
                {
                    int p = i + 3;
                    string digits = "";
                    while (p < s.Length && char.IsDigit(s[p]) && digits.Length < 5)
                    {
                        digits += s[p];
                        p++;
                    }
                    if (digits.Length >= 4)
                    {
                        int two = int.Parse(digits.Substring(0, 2));
                        if (two >= 10 && two <= 19) return two + "代";
                        return digits.Substring(0, 1) + "代";
                    }
                    if (digits.Length == 3) return digits.Substring(0, 1) + "代";
                }
            }
            return "";
        }

        /// <summary>输出文件夹名：机型-EFI-代数-CPU（与冷月定制输出 EFI 的命名格式一致）。</summary>
        public static string FolderName(string model, string cpuName)
        {
            string gen = CpuGeneration(cpuName);
            string cpu = CpuShort(cpuName);
            StringBuilder sb = new StringBuilder();
            sb.Append(model);
            sb.Append("-EFI");
            if (gen.Length > 0) sb.Append("-" + gen);
            if (cpu.Length > 0) sb.Append("-" + cpu);
            return SanitizeName(sb.ToString());
        }

        /// <summary>把机型名转成合法的文件夹名（空格转 -，去掉非法字符）。</summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "未知机型";
            StringBuilder sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in raw.Trim())
            {
                if (c == ' ' || Array.IndexOf(bad, c) >= 0) sb.Append('-');
                else sb.Append(c);
            }
            string s = sb.ToString();
            while (s.Contains("--")) s = s.Replace("--", "-");
            s = s.Trim('-', '.');
            if (s.Length == 0) s = "未知机型";
            if (s.Length > 64) s = s.Substring(0, 64).Trim('-', '.');
            return s;
        }

        /// <summary>运行 sysInfo.exe -all，返回原始输出字节（UTF-8 JSON）。</summary>
        public static byte[] RunSysInfo()
        {
            string exe = SysInfoExe();
            if (!File.Exists(exe))
                throw new FileNotFoundException("缺少采集程序 tools 目录下的 sysInfo.exe");

            ProcessStartInfo psi = new ProcessStartInfo(exe, "-all");
            psi.WorkingDirectory = ToolDir();
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            byte[] stdoutBytes;
            string stderrText;

            using (Process p = Process.Start(psi))
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    p.StandardOutput.BaseStream.CopyTo(ms);
                    stdoutBytes = ms.ToArray();
                }
                stderrText = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new Exception("sysInfo.exe 退出码 " + p.ExitCode + "：" + stderrText.Trim());
            }

            if (stdoutBytes.Length == 0)
                throw new Exception("sysInfo.exe 没有返回任何硬件信息");
            return stdoutBytes;
        }

        /// <summary>校验 JSON 结构并返回解析后的对象。</summary>
        public static Dictionary<string, object> ParseReport(byte[] bytes)
        {
            string text = Encoding.UTF8.GetString(bytes).Trim();
            if (text.Length == 0) throw new Exception("硬件报告内容为空");
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 64 * 1024 * 1024;
            object parsed = serializer.DeserializeObject(text);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict == null) throw new Exception("硬件报告不是 JSON 对象");
            return dict;
        }

        public static ReportResult Detect(string outputRoot)
        {
            byte[] bytes = RunSysInfo();
            Dictionary<string, object> report = ParseReport(bytes);

            string model = ModelOf(report);
            string cpuName = "";
            Dictionary<string, object> cpu0 = FirstDict(report, "CPU");
            if (cpu0 != null) cpuName = Str(cpu0, "Name");
            string dir = Path.Combine(outputRoot, FolderName(model, cpuName));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "sysInfo.txt");
            File.WriteAllBytes(file, bytes); // 原样写入（无 BOM），LYEFI 导入时按 UTF-8 解码

            ReportResult result = new ReportResult();
            result.Dir = dir;
            result.Model = model;
            result.FilePath = file;
            result.Data = report;
            result.Summary = Summarize(report);
            return result;
        }

        /// <summary>导出 ACPI 表（普通权限直接导出，不弹 UAC；仅在确实无权限时才尝试提权）。</summary>
        public static string DumpAcpi(string outputRoot)
        {
            string exe = AcpiDumpExe();
            if (!File.Exists(exe))
                throw new FileNotFoundException("缺少 ACPI 导出程序 tools 目录下的 acpidump.exe");

            string reportDir = ExistingReportDir(outputRoot);
            if (reportDir == null)
            {
                string model = "未知机型";
                string cpuName = "";
                try
                {
                    Dictionary<string, object> report = ParseReport(RunSysInfo());
                    model = ModelOf(report);
                    Dictionary<string, object> cpu0 = FirstDict(report, "CPU");
                    if (cpu0 != null) cpuName = Str(cpu0, "Name");
                }
                catch { }
                reportDir = Path.Combine(outputRoot, FolderName(model, cpuName));
                Directory.CreateDirectory(reportDir);
            }

            string dir = Path.Combine(reportDir, AcpiFolderName);
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            Directory.CreateDirectory(dir);

            RunTool(exe, "-b", dir, false);
            NormalizeAcpi(dir);

            if (!HasDsdt(dir))
            {
                RunTool(exe, "-b -n DSDT", dir, false);
                NormalizeAcpi(dir);
            }

            // 少数系统以普通权限读不到 ACPI 表，这时才尝试提权（会弹一次 UAC）
            if (!HasDsdt(dir))
            {
                RunTool(exe, "-b", dir, true);
                NormalizeAcpi(dir);
            }

            if (!HasDsdt(dir))
                throw new Exception("未导出到 DSDT 表，当前系统可能不允许读取 ACPI 表");

            return dir;
        }

        private static void RunTool(string exe, string args, string workDir, bool elevate)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args;
            psi.WorkingDirectory = workDir;

            if (elevate)
            {
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                try
                {
                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit();
                        if (p.ExitCode != 0)
                            throw new Exception("acpidump 退出码 " + p.ExitCode);
                    }
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    throw new Exception("未获得管理员授权：" + e.Message);
                }
                return;
            }

            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new Exception("acpidump 执行失败（退出码 " + p.ExitCode + "）："
                        + (stderr.Trim().Length > 0 ? stderr.Trim() : stdout.Trim()));
            }
        }

        private static void NormalizeAcpi(string dir)
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f).ToUpper();
                string newName = name.Replace(".DAT", ".aml").Replace(".AML", ".aml");
                if (newName != Path.GetFileName(f))
                {
                    try
                    {
                        string target = Path.Combine(dir, newName);
                        if (File.Exists(target)) File.Delete(target);
                        File.Move(f, target);
                    }
                    catch { }
                }
            }
        }

        private static bool HasDsdt(string dir)
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                if (Path.GetFileName(f).ToLower().Contains("dsdt.")) return true;
            }
            return false;
        }

        public static string Summarize(Dictionary<string, object> report)
        {
            StringBuilder sb = new StringBuilder();

            Dictionary<string, object> cpu = FirstDict(report, "CPU");
            if (cpu != null)
            {
                string name = Str(cpu, "Name");
                string cores = Str(cpu, "NumberOfCores");
                string threads = Str(cpu, "NumberOfLogicalProcessors");
                if (cores.Length == 0) cores = Str(cpu, "ThreadCount");
                sb.AppendLine("CPU      " + name + (threads.Length > 0 ? "（" + cores + " 核 / " + threads + " 线程）" : ""));
            }

            Dictionary<string, object> board = FirstDict(report, "Motherboard");
            if (board != null)
            {
                string vendor = Str(board, "Manufacturer");
                string model = Str(board, "Model");
                string platform = Str(board, "Platform");
                if (model.Length == 0) model = Str(board, "Product");
                sb.AppendLine("主板     " + vendor + " " + model + (platform.Length > 0 ? "（" + platform + "）" : ""));
            }

            Dictionary<string, object> bios = FirstDict(report, "BIOS");
            if (bios != null)
            {
                string ver = Str(bios, "SMBIOSBIOSVersion");
                if (ver.Length == 0) ver = Str(bios, "Version");
                string date = Str(bios, "ReleaseDate");
                sb.AppendLine("BIOS     " + ver + (date.Length > 0 ? "（" + date + "）" : ""));
            }

            double totalMem = 0;
            int memSticks = 0;
            foreach (object o in Items(report.ContainsKey("Memory") ? report["Memory"] : null))
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                memSticks++;
                totalMem += ToDouble(d.ContainsKey("Capacity") ? d["Capacity"] : null);
            }
            if (memSticks > 0)
                sb.AppendLine("内存     " + memSticks + " 条，共 " + FormatSize(totalMem));

            StringBuilder gpu = new StringBuilder();
            Dictionary<string, object> gpuDict = AsDict(report.ContainsKey("GPU") ? report["GPU"] : null);
            if (gpuDict != null)
            {
                foreach (KeyValuePair<string, object> kv in gpuDict)
                {
                    Dictionary<string, object> d = AsDict(kv.Value);
                    if (d == null) continue;
                    if (Str(d, "Bus Type") != "PCI") continue;
                    if (gpu.Length > 0) gpu.Append(" / ");
                    gpu.Append(kv.Key);
                }
            }
            if (gpu.Length > 0) sb.AppendLine("显卡     " + gpu.ToString());

            StringBuilder disk = new StringBuilder();
            foreach (object o in Items(report.ContainsKey("Disk") ? report["Disk"] : null))
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                if (disk.Length > 0) disk.Append(" / ");
                disk.Append(Str(d, "Model"));
                string bus = Str(d, "BusType");
                if (bus.Length > 0) disk.Append("[" + bus + "]");
                if (d.ContainsKey("Size")) disk.Append(" " + FormatSize(ToDouble(d["Size"])));
            }
            if (disk.Length > 0) sb.AppendLine("硬盘     " + disk.ToString());

            StringBuilder net = new StringBuilder();
            Dictionary<string, object> netDict = AsDict(report.ContainsKey("Network") ? report["Network"] : null);
            if (netDict != null)
            {
                foreach (KeyValuePair<string, object> kv in netDict)
                {
                    Dictionary<string, object> d = AsDict(kv.Value);
                    if (d == null) continue;
                    if (Str(d, "Bus Type") != "PCI") continue;
                    if (net.Length > 0) net.Append(" / ");
                    net.Append(kv.Key);
                }
            }
            if (net.Length > 0) sb.AppendLine("网卡     " + net.ToString());

            Dictionary<string, object> btDict = AsDict(report.ContainsKey("Bluetooth") ? report["Bluetooth"] : null);
            if (btDict != null && btDict.Count > 0)
            {
                StringBuilder bt = new StringBuilder();
                foreach (KeyValuePair<string, object> kv in btDict)
                {
                    if (bt.Length > 0) bt.Append(" / ");
                    bt.Append(kv.Key);
                }
                sb.AppendLine("蓝牙     " + bt.ToString());
            }

            return sb.ToString().TrimEnd();
        }

        private static string FormatSize(double bytes)
        {
            if (bytes <= 0) return "";
            double gb = bytes / 1024.0 / 1024.0 / 1024.0;
            if (gb >= 1) return Math.Round(gb) + " GB";
            double mb = bytes / 1024.0 / 1024.0;
            return Math.Round(mb) + " MB";
        }

        private static double ToDouble(object o)
        {
            if (o == null) return 0;
            double v;
            if (double.TryParse(Convert.ToString(o), out v)) return v;
            return 0;
        }

        private static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        private static IEnumerable<object> Items(object o)
        {
            if (o == null) yield break;
            if (o is string) yield break;
            if (o is System.Collections.IEnumerable)
            {
                foreach (object item in (System.Collections.IEnumerable)o)
                    yield return item;
            }
        }

        private static Dictionary<string, object> FirstDict(Dictionary<string, object> report, string key)
        {
            if (!report.ContainsKey(key)) return null;
            foreach (object o in Items(report[key]))
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d != null) return d;
            }
            return AsDict(report[key]);
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null) return "";
            if (!d.ContainsKey(key)) return "";
            object v = d[key];
            if (v == null) return "";
            return Convert.ToString(v);
        }
    }

    // ──────────────────────────────────────────────────────────
    //  主题（对标 冷月定制 / Fluent 风格）
    // ──────────────────────────────────────────────────────────
    internal class Palette
    {
        public Color Page, Card, Border, TextMain, TextSub, Field, FieldBorder;
        public Color Accent, AccentHover, AccentDown, Ghost, GhostHover;
        public Color CaptionHover, CaptionText, LogBg, SwitchOff, Divider;

        public static Palette Light()
        {
            Palette p = new Palette();
            p.Page = Color.FromArgb(243, 243, 243);
            p.Card = Color.White;
            p.Border = Color.FromArgb(225, 225, 225);
            p.TextMain = Color.FromArgb(26, 26, 26);
            p.TextSub = Color.FromArgb(107, 107, 107);
            p.Field = Color.White;
            p.FieldBorder = Color.FromArgb(210, 210, 210);
            p.Accent = Color.FromArgb(15, 108, 189);
            p.AccentHover = Color.FromArgb(30, 127, 212);
            p.AccentDown = Color.FromArgb(12, 90, 156);
            p.Ghost = Color.FromArgb(15, 108, 189);
            p.GhostHover = Color.FromArgb(235, 243, 252);
            p.CaptionHover = Color.FromArgb(232, 232, 232);
            p.CaptionText = Color.FromArgb(60, 60, 60);
            p.LogBg = Color.FromArgb(250, 250, 250);
            p.SwitchOff = Color.FromArgb(200, 200, 200);
            p.Divider = Color.FromArgb(235, 235, 235);
            return p;
        }

        public static Palette Dark()
        {
            Palette p = new Palette();
            p.Page = Color.FromArgb(32, 32, 32);
            p.Card = Color.FromArgb(43, 43, 43);
            p.Border = Color.FromArgb(61, 61, 61);
            p.TextMain = Color.FromArgb(240, 240, 240);
            p.TextSub = Color.FromArgb(168, 168, 168);
            p.Field = Color.FromArgb(50, 50, 50);
            p.FieldBorder = Color.FromArgb(80, 80, 80);
            p.Accent = Color.FromArgb(28, 132, 217);
            p.AccentHover = Color.FromArgb(42, 150, 234);
            p.AccentDown = Color.FromArgb(21, 104, 171);
            p.Ghost = Color.FromArgb(76, 194, 255);
            p.GhostHover = Color.FromArgb(50, 58, 66);
            p.CaptionHover = Color.FromArgb(51, 51, 51);
            p.CaptionText = Color.FromArgb(200, 200, 200);
            p.LogBg = Color.FromArgb(38, 38, 38);
            p.SwitchOff = Color.FromArgb(90, 90, 90);
            p.Divider = Color.FromArgb(58, 58, 58);
            return p;
        }
    }

    internal static class Ui
    {
        private static Palette cur = Palette.Light();
        public static Palette P { get { return cur; } }
        public static event Action ThemeChanged;

        public static void SetDark(bool dark)
        {
            cur = dark ? Palette.Dark() : Palette.Light();
            if (ThemeChanged != null) ThemeChanged();
        }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal class CardPanel : Panel
    {
        public int Radius = 8;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Ui.ThemeChanged += Invalidate;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(p.Page);

            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 4);
            using (GraphicsPath gp = Ui.Rounded(r, Radius))
            using (SolidBrush b = new SolidBrush(p.Card))
                e.Graphics.FillPath(b, gp);
            using (GraphicsPath gp = Ui.Rounded(r, Radius))
            using (Pen pen = new Pen(p.Border, 1))
                e.Graphics.DrawPath(pen, gp);
        }
    }

    internal enum BtnKind { Primary, Secondary, Ghost }

    internal class RoundButton : Control
    {
        public BtnKind Kind = BtnKind.Primary;
        public int Radius = 4;
        private bool hover;
        private bool down;

        public RoundButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point, 134);
            Cursor = Cursors.Hand;
            Ui.ThemeChanged += Invalidate;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(p.Card);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

            Color fill;
            Color border = Color.Empty;
            Color text;

            if (!Enabled)
            {
                fill = p.Card;
                border = p.Divider;
                text = Color.FromArgb(150, p.TextSub);
            }
            else if (Kind == BtnKind.Primary)
            {
                fill = down ? p.AccentDown : (hover ? p.AccentHover : p.Accent);
                text = Color.White;
            }
            else if (Kind == BtnKind.Secondary)
            {
                fill = hover ? (p.Card == Color.White ? Color.FromArgb(246, 246, 246) : Color.FromArgb(56, 56, 56)) : p.Card;
                border = p.FieldBorder;
                text = p.TextMain;
            }
            else
            {
                fill = hover ? p.GhostHover : p.Card;
                text = p.Ghost;
            }

            if (fill != p.Card)
            {
                using (GraphicsPath gp = Ui.Rounded(r, Radius))
                using (SolidBrush b = new SolidBrush(fill))
                    e.Graphics.FillPath(b, gp);
            }
            if (border != Color.Empty)
            {
                using (GraphicsPath gp = Ui.Rounded(r, Radius))
                using (Pen pen = new Pen(border, 1))
                    e.Graphics.DrawPath(pen, gp);
            }

            TextRenderer.DrawText(e.Graphics, Text, Font, r, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal class ThinProgress : Control
    {
        private readonly Timer timer = new Timer();
        private int pos;

        public ThinProgress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            timer.Interval = 20;
            timer.Tick += OnTick;
            Ui.ThemeChanged += Invalidate;
        }

        public void Start()
        {
            if (timer.Enabled) return;
            pos = -Width / 2;
            timer.Start();
            Invalidate();
        }

        public void Stop()
        {
            timer.Stop();
            Invalidate();
        }

        private void OnTick(object sender, EventArgs e)
        {
            pos += Math.Max(6, Width / 40);
            if (pos > Width) pos = -Width / 3;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(p.Card);

            Rectangle track = new Rectangle(0, (Height - 4) / 2, Width - 1, 4);
            using (GraphicsPath gp = Ui.Rounded(track, 2))
            using (SolidBrush b = new SolidBrush(p.Divider))
                e.Graphics.FillPath(b, gp);

            if (!timer.Enabled) return;

            int seg = Math.Max(60, Width / 3);
            int x = pos;
            Rectangle part = new Rectangle(Math.Max(0, x), track.Y, Math.Min(seg, Width - Math.Max(0, x)), 4);
            if (part.Width <= 3) return;
            using (GraphicsPath gp = Ui.Rounded(part, 2))
            using (SolidBrush b = new SolidBrush(p.Accent))
                e.Graphics.FillPath(b, gp);
        }
    }

    internal class InputField : Control
    {
        public readonly TextBox Box = new TextBox();

        public InputField()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None;
            Box.Font = new Font("微软雅黑", 9F, FontStyle.Regular, GraphicsUnit.Point, 134);
            Controls.Add(Box);
            Box.LostFocus += (s, e) => Invalidate();
            Box.GotFocus += (s, e) => Invalidate();
            Ui.ThemeChanged += OnThemeChanged;
            ApplyTheme();
        }

        private void OnThemeChanged()
        {
            ApplyTheme();
            Invalidate();
        }

        private void ApplyTheme()
        {
            Palette p = Ui.P;
            Box.BackColor = p.Field;
            Box.ForeColor = p.TextMain;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Box.SetBounds(10, (Height - Box.Height) / 2 + 1, Width - 20, Box.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(p.Card);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath gp = Ui.Rounded(r, 4))
            using (SolidBrush b = new SolidBrush(p.Field))
                e.Graphics.FillPath(b, gp);
            using (GraphicsPath gp = Ui.Rounded(r, 4))
            using (Pen pen = new Pen(Box.Focused ? p.Accent : p.FieldBorder, 1))
                e.Graphics.DrawPath(pen, gp);
        }
    }

    /// <summary>Fluent 风格开关（对标冷月定制的「深色模式」开关）</summary>
    internal class ToggleSwitch : Control
    {
        private bool on;
        private bool hover;

        public event EventHandler Changed;

        public bool Checked
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); } }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = new Size(40, 18);
            Ui.ThemeChanged += Invalidate;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            on = !on;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Parent != null ? Ui.P.Card : p.Card);

            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            int rad = Height / 2;
            using (GraphicsPath gp = Ui.Rounded(track, rad))
            {
                if (on)
                {
                    using (SolidBrush b = new SolidBrush(hover ? p.AccentHover : p.Accent))
                        e.Graphics.FillPath(b, gp);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(hover ? p.Field : p.Card))
                        e.Graphics.FillPath(b, gp);
                    using (Pen pen = new Pen(p.FieldBorder, 1))
                        e.Graphics.DrawPath(pen, gp);
                }
            }

            int knob = Height - 6;
            int x = on ? Width - knob - 3 : 3;
            using (SolidBrush b = new SolidBrush(on ? Color.White : p.TextSub))
                e.Graphics.FillEllipse(b, x, 3, knob, knob);
        }
    }

    internal enum CaptionKind { Minimize, Close }

    internal class CaptionButton : Control
    {
        public CaptionKind Kind = CaptionKind.Close;
        private bool hover;

        public CaptionButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Ui.ThemeChanged += Invalidate;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.Clear(p.Card);
            bool closeHover = hover && Kind == CaptionKind.Close;
            if (hover)
            {
                using (SolidBrush b = new SolidBrush(closeHover ? Color.FromArgb(196, 43, 28) : p.CaptionHover))
                    e.Graphics.FillRectangle(b, ClientRectangle);
            }
            Color glyph = closeHover ? Color.White : p.CaptionText;
            using (Pen pen = new Pen(glyph, 1))
            {
                if (Kind == CaptionKind.Close)
                {
                    int cx = Width / 2, cy = Height / 2, s = 5;
                    e.Graphics.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                    e.Graphics.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
                }
                else
                {
                    int cx = Width / 2, cy = Height / 2, s = 5;
                    e.Graphics.DrawLine(pen, cx - s, cy + 2, cx + s, cy + 2);
                }
            }
        }
    }

    // ──────────────────────────────────────────────────────────
    //  主窗体
    // ──────────────────────────────────────────────────────────
    internal class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private double scale = 1.0;
        private InputField input;
        private RoundButton btnPick;
        private RoundButton btnDetect;
        private RoundButton btnAcpi;
        private RoundButton btnOpen;
        private RoundButton btnCopy;
        private RichTextBox rtbLog;
        private Label lblStatus;
        private Label lblOut;
        private Label lblHint1;
        private Label lblHint2;
        private Label lblRes;
        private Label lblDark;
        private ThinProgress progress;
        private ToggleSwitch swDark;
        private bool busy;

        public MainForm()
        {
            using (Graphics g = CreateGraphics())
            {
                scale = g.DpiX / 96.0;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            double maxScale = Math.Min((wa.Width - 40) / 700.0, (wa.Height - 40) / 640.0);
            if (scale > maxScale && maxScale > 0.8) scale = maxScale;
            if (scale < 1.0) scale = 1.0;

            Text = "冷月硬件采集";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(700), S(628));
            BackColor = Ui.P.Page;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Font = F(9F, false);
            Icon = BuildIcon();

            // ── 标题栏 ──────────────────────────────────
            CaptionButton btnMin = new CaptionButton();
            btnMin.Kind = CaptionKind.Minimize;
            btnMin.Bounds = new Rectangle(ClientSize.Width - S(92), 0, S(46), S(40));
            btnMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            Controls.Add(btnMin);

            CaptionButton btnClose = new CaptionButton();
            btnClose.Kind = CaptionKind.Close;
            btnClose.Bounds = new Rectangle(ClientSize.Width - S(46), 0, S(46), S(40));
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);

            swDark = new ToggleSwitch();
            swDark.Bounds = new Rectangle(ClientSize.Width - S(196), S(11), S(40), S(18));
            swDark.Checked = IsSystemDark();
            swDark.Changed += delegate
            {
                Ui.SetDark(swDark.Checked);
                ApplyTheme();
                Invalidate(true);
            };
            Controls.Add(swDark);

            lblDark = MakeLabel("深色模式", F(8.5F, false), Ui.P.TextSub, Ui.P.Page);
            lblDark.Bounds = new Rectangle(ClientSize.Width - S(148), S(10), S(80), S(20));
            lblDark.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(lblDark);

            Ui.SetDark(IsSystemDark());

            // ── 输出目录卡片 ──────────────────────────
            CardPanel card1 = new CardPanel();
            card1.Bounds = new Rectangle(S(24), S(56), S(652), S(94));
            Controls.Add(card1);

            lblOut = MakeLabel("输出目录", F(9F, false), Ui.P.TextSub, Ui.P.Card);
            lblOut.Bounds = new Rectangle(S(18), S(12), S(200), S(18));
            card1.Controls.Add(lblOut);

            input = new InputField();
            input.Bounds = new Rectangle(S(16), S(34), S(516), S(33));
            input.Box.Text = DefaultOutputRoot();
            card1.Controls.Add(input);

            btnPick = new RoundButton();
            btnPick.Kind = BtnKind.Secondary;
            btnPick.Text = "浏览";
            btnPick.Font = F(9F, false);
            btnPick.Bounds = new Rectangle(S(546), S(34), S(88), S(33));
            btnPick.Click += BtnPick_Click;
            card1.Controls.Add(btnPick);

            lblHint1 = MakeLabel("按「机型-EFI-代数-CPU」自动建文件夹（如 HONOR-BRN-GXXX-EFI-13代-i5-13500H）",
                F(8.2F, false), Ui.P.TextSub, Ui.P.Card);
            lblHint1.Bounds = new Rectangle(S(18), S(70), S(610), S(18));
            card1.Controls.Add(lblHint1);

            // ── 操作卡片 ──────────────────────────────
            CardPanel card2 = new CardPanel();
            card2.Bounds = new Rectangle(S(24), S(162), S(652), S(118));
            Controls.Add(card2);

            btnDetect = new RoundButton();
            btnDetect.Kind = BtnKind.Primary;
            btnDetect.Text = "开始检测硬件";
            btnDetect.Font = F(10F, true);
            btnDetect.Bounds = new Rectangle(S(16), S(16), S(208), S(40));
            btnDetect.Click += BtnDetect_Click;
            card2.Controls.Add(btnDetect);

            btnAcpi = new RoundButton();
            btnAcpi.Kind = BtnKind.Secondary;
            btnAcpi.Text = "导出 ACPI 表";
            btnAcpi.Font = F(10F, false);
            btnAcpi.Bounds = new Rectangle(S(236), S(16), S(208), S(40));
            btnAcpi.Click += BtnAcpi_Click;
            card2.Controls.Add(btnAcpi);

            lblStatus = MakeLabel("等待操作", F(9F, false), Ui.P.TextSub, Ui.P.Card);
            lblStatus.Bounds = new Rectangle(S(452), S(16), S(184), S(40));
            lblStatus.TextAlign = ContentAlignment.MiddleRight;
            card2.Controls.Add(lblStatus);

            progress = new ThinProgress();
            progress.Bounds = new Rectangle(S(16), S(70), S(620), S(8));
            card2.Controls.Add(progress);

            lblHint2 = MakeLabel("ACPI 表用于「定制 SSDT」，点击即直接导出，无需额外确认",
                F(8.2F, false), Ui.P.TextSub, Ui.P.Card);
            lblHint2.Bounds = new Rectangle(S(16), S(86), S(610), S(18));
            card2.Controls.Add(lblHint2);

            // ── 结果卡片 ──────────────────────────────
            CardPanel card3 = new CardPanel();
            card3.Bounds = new Rectangle(S(24), S(292), S(652), S(300));
            Controls.Add(card3);

            lblRes = MakeLabel("采集结果", F(10F, true), Ui.P.TextMain, Ui.P.Card);
            lblRes.Bounds = new Rectangle(S(18), S(12), S(200), S(22));
            card3.Controls.Add(lblRes);

            btnOpen = new RoundButton();
            btnOpen.Kind = BtnKind.Ghost;
            btnOpen.Text = "打开目录";
            btnOpen.Font = F(8.5F, false);
            btnOpen.Enabled = false;
            btnOpen.Bounds = new Rectangle(S(432), S(10), S(96), S(26));
            btnOpen.Click += BtnOpen_Click;
            card3.Controls.Add(btnOpen);

            btnCopy = new RoundButton();
            btnCopy.Kind = BtnKind.Ghost;
            btnCopy.Text = "复制结果";
            btnCopy.Font = F(8.5F, false);
            btnCopy.Bounds = new Rectangle(S(536), S(10), S(96), S(26));
            btnCopy.Click += BtnCopy_Click;
            card3.Controls.Add(btnCopy);

            rtbLog = new RichTextBox();
            rtbLog.Bounds = new Rectangle(S(16), S(42), S(620), S(242));
            rtbLog.BorderStyle = BorderStyle.None;
            rtbLog.ReadOnly = true;
            rtbLog.Font = new Font("Consolas", 9.5F * (float)scale, FontStyle.Regular, GraphicsUnit.Point, 134);
            rtbLog.Text = "点击「开始检测硬件」，几秒钟即可完成。\r\n";
            card3.Controls.Add(rtbLog);

            ApplyTheme();
        }

        private bool IsSystemDark()
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1);
                if (v is int) return (int)v == 0;
            }
            catch { }
            return false;
        }

        private Palette Ui_Cur { get { return Ui.P; } }

        private void ApplyTheme()
        {
            Palette p = Ui.P;
            BackColor = p.Page;
            if (lblDark != null) { lblDark.ForeColor = p.TextSub; lblDark.BackColor = p.Page; }
            SetLabelTheme(lblOut, p.TextSub, p.Card);
            SetLabelTheme(lblHint1, p.TextSub, p.Card);
            SetLabelTheme(lblHint2, p.TextSub, p.Card);
            SetLabelTheme(lblRes, p.TextMain, p.Card);
            if (lblStatus != null) lblStatus.BackColor = p.Card;
            if (rtbLog != null)
            {
                rtbLog.BackColor = p.LogBg;
                rtbLog.ForeColor = p.TextMain;
            }
            Invalidate(true);
        }

        private void SetLabelTheme(Label l, Color fore, Color back)
        {
            if (l == null) return;
            l.ForeColor = fore;
            l.BackColor = back;
        }

        private Icon BuildIcon()
        {
            int n = 32;
            Bitmap bmp = new Bitmap(n, n);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath gp = Ui.Rounded(new Rectangle(0, 0, n - 1, n - 1), 5))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(15, 108, 189)))
                    g.FillPath(b, gp);
                TextRenderer.DrawText(g, "冷", new Font("微软雅黑", 15F, FontStyle.Bold, GraphicsUnit.Pixel),
                    new Rectangle(0, 0, n, n), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            IntPtr h = bmp.GetHicon();
            Icon icon = Icon.FromHandle(h);
            return icon;
        }

        private int S(int v)
        {
            return (int)Math.Round(v * scale);
        }

        private Font F(float size, bool bold)
        {
            return new Font("微软雅黑", size * (float)scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point, 134);
        }

        private Label MakeLabel(string text, Font font, Color color, Color back)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.BackColor = back;
            l.AutoSize = false;
            return l;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Ui.P;
            e.Graphics.Clear(p.Page);

            // 标题栏
            Rectangle bar = new Rectangle(0, 0, Width, S(40));
            using (SolidBrush b = new SolidBrush(p.Card))
                e.Graphics.FillRectangle(b, bar);
            using (Pen pen = new Pen(p.Border, 1))
                e.Graphics.DrawLine(pen, 0, bar.Bottom - 1, Width, bar.Bottom - 1);

            LoadAssetsStyleIcon(e.Graphics, S(16), S(11));

            TextRenderer.DrawText(e.Graphics, "冷月硬件采集 1.0.0",
                F(9.5F, false), new Rectangle(S(46), S(0), S(320), S(40)),
                p.TextMain, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // 底部说明
            TextRenderer.DrawText(e.Graphics, "采集核心与「冷月定制」共用，报告结构一致，可直接导入",
                F(8.2F, false), new Rectangle(S(26), S(602), S(500), S(20)),
                p.TextSub, TextFormatFlags.NoPrefix | TextFormatFlags.Left);

            // 窗口外框
            using (Pen pen = new Pen(p.Border, 1))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        private void LoadAssetsStyleIcon(Graphics g, int x, int y)
        {
            int n = S(22);
            using (GraphicsPath gp = Ui.Rounded(new Rectangle(x, y, n, n), S(4)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(15, 108, 189)))
                g.FillPath(b, gp);
            TextRenderer.DrawText(g, "冷", F(7.5F, true), new Rectangle(x, y, n, n), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private string DefaultOutputRoot()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return Path.Combine(desktop, "冷月硬件报告");
        }

        // 拖动标题栏移动窗口
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0xA1) { }
        }

        private void DragWindow()
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }

        private void BtnPick_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择硬件报告输出目录";
                dlg.SelectedPath = input.Box.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK) input.Box.Text = dlg.SelectedPath;
            }
        }

        private async void BtnDetect_Click(object sender, EventArgs e)
        {
            if (busy) return;
            string root;
            try { root = ValidateRoot(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            SetBusy(true, "正在检测本机硬件…", Ui.P.TextSub);
            ClearLog();
            AppendLog("· 开始检测硬件信息 …");
            try
            {
                ReportResult result = await System.Threading.Tasks.Task.Run(() => Core.Detect(root));
                AppendLog("· 机型：" + result.Model);
                AppendLog("· 输出文件夹：" + result.Dir);
                AppendLog("");
                AppendLog(result.Summary);
                AppendLog("");
                AppendLog("· 下一步：冷月定制 → 配置EFI → 导入硬件资料 → 选择：" + result.FilePath);
                string acpi = Path.Combine(result.Dir, Core.AcpiFolderName);
                if (Directory.Exists(acpi))
                    AppendLog("· ACPI 目录：" + acpi);
                else
                    AppendLog("· 如需定制 SSDT，请再点「导出 ACPI 表」");
                SetStatus("检测完成", Color.FromArgb(22, 163, 74));
                btnOpen.Enabled = true;
            }
            catch (Exception ex)
            {
                AppendLog("× 检测失败：" + ex.Message);
                SetStatus("检测失败", Color.FromArgb(220, 38, 38));
            }
            finally
            {
                SetBusy(false, null, Color.Empty);
            }
        }

        private async void BtnAcpi_Click(object sender, EventArgs e)
        {
            if (busy) return;
            string root;
            try { root = ValidateRoot(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            SetBusy(true, "正在导出 ACPI 表…", Ui.P.TextSub);
            AppendLog("· 正在导出 ACPI 表…");
            try
            {
                string dir = await System.Threading.Tasks.Task.Run(() => Core.DumpAcpi(root));
                AppendLog("· ACPI 表已导出：" + dir);
                AppendLog("· 共 " + Directory.GetFiles(dir, "*.aml").Length + " 个表文件（.aml），含 1 个 DSDT");
                SetStatus("ACPI 导出完成", Color.FromArgb(22, 163, 74));
                btnOpen.Enabled = true;
            }
            catch (Exception ex)
            {
                AppendLog("× ACPI 导出失败：" + ex.Message);
                SetStatus("ACPI 导出失败", Color.FromArgb(220, 38, 38));
            }
            finally
            {
                SetBusy(false, null, Color.Empty);
            }
        }

        private void BtnOpen_Click(object sender, EventArgs e)
        {
            string root = input.Box.Text.Trim();
            if (!Directory.Exists(root)) return;
            Process.Start("explorer.exe", "\"" + root + "\"");
        }

        private void BtnCopy_Click(object sender, EventArgs e)
        {
            if (rtbLog.Text.Trim().Length == 0) return;
            try
            {
                Clipboard.SetText(rtbLog.Text);
                SetStatus("结果已复制", Color.FromArgb(22, 163, 74));
            }
            catch { }
        }

        private string ValidateRoot()
        {
            string root = input.Box.Text.Trim().Trim('"');
            if (root.Length == 0) throw new Exception("请先选择输出目录");
            Directory.CreateDirectory(root);
            return root;
        }

        private void SetBusy(bool value, string status, Color statusColor)
        {
            busy = value;
            btnDetect.Enabled = !value;
            btnAcpi.Enabled = !value;
            btnPick.Enabled = !value;
            btnCopy.Enabled = !value;
            if (value) progress.Start(); else progress.Stop();
            if (status != null) SetStatus(status, statusColor);
        }

        private void SetStatus(string text, Color color)
        {
            if (lblStatus.InvokeRequired)
            {
                lblStatus.Invoke(new Action<string, Color>(SetStatus), text, color);
                return;
            }
            lblStatus.Text = text;
            lblStatus.ForeColor = color;
        }

        private void ClearLog()
        {
            if (rtbLog.InvokeRequired) { rtbLog.Invoke(new Action(ClearLog)); return; }
            rtbLog.Clear();
        }

        private void AppendLog(string text)
        {
            if (rtbLog.InvokeRequired) { rtbLog.Invoke(new Action<string>(AppendLog), text); return; }
            rtbLog.AppendText(text + "\r\n");
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.ScrollToCaret();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Y < S(40) && e.X < ClientSize.Width - S(200)) DragWindow();
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length >= 2 && (args[0] == "--detect" || args[0] == "--acpi"))
            {
                try
                {
                    string root = Path.GetFullPath(args[1]);
                    Directory.CreateDirectory(root);
                    if (args[0] == "--detect")
                    {
                        ReportResult r = Core.Detect(root);
                        Core.CliWrite("[完成] 机型: " + r.Model);
                        Core.CliWrite("[完成] 输出文件夹: " + r.Dir);
                        Core.CliWrite(r.Summary);
                    }
                    else
                    {
                        string dir = Core.DumpAcpi(root);
                        Core.CliWrite("[完成] ACPI 目录: " + dir);
                    }
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    Core.CliWrite("[失败] " + ex.Message);
                    Environment.Exit(1);
                }
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
