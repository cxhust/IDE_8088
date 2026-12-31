using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BdmIde
{
    public sealed class SourceLine
    {
        public int Line;          // 源文件行号(1 起)
        public int Offset;        // 段内偏移(ORG 0 时为文件偏移)
    }

    /// <summary>lst 文件给出的 源行 ↔ 偏移 对应表</summary>
    public sealed class SourceMap
    {
        private readonly List<SourceLine> _byAddr = new List<SourceLine>();
        private readonly Dictionary<int, int> _byLine = new Dictionary<int, int>();

        public static SourceMap Empty { get { return new SourceMap(); } }

        public void Add(int line, int offset)
        {
            _byAddr.Add(new SourceLine { Line = line, Offset = offset });
            if (!_byLine.ContainsKey(line)) _byLine[line] = offset;
        }

        public void Sort()
        {
            _byAddr.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        }

        public bool TryOffsetOfLine(int line, out int offset)
        {
            return _byLine.TryGetValue(line, out offset);
        }

        /// <summary>偏移落在哪条源指令上(取起点不超过 offset 的最后一条)</summary>
        public int LineOfOffset(int offset)
        {
            int line = -1, best = -1;
            foreach (SourceLine s in _byAddr)
            {
                if (s.Offset <= offset && s.Offset >= best)
                {
                    best = s.Offset;
                    line = s.Line;
                }
            }
            return line;
        }

        public int Count { get { return _byAddr.Count; } }
    }

    public sealed class BuildResult
    {
        public bool Ok;
        public string Message = "";
        public string CommandLine = "";
        public byte[] Binary = new byte[0];
        public SourceMap Map = SourceMap.Empty;
        public List<CodeLine> Code = new List<CodeLine>();   // 地址/机器码/源行 清单
        public string BinPath = "";
        public string LstPath = "";
        public int FirstErrorLine;      // 0 表示没有定位到行
        public long ElapsedMs;
    }

    /// <summary>调用 NASM 编译, 并解析 .lst 生成地址映射</summary>
    public static class NasmBuilder
    {
        private static readonly Regex RxLst =
            new Regex(@"^\s*(\d+)\s+([0-9A-Fa-f]{8})\s+(.*)$", RegexOptions.Compiled);

        /// <summary>整行只有字节流(没有源码文本) → 这是数据折行的续行, 不能当源行地址</summary>
        private static readonly Regex RxOnlyBytes =
            new Regex(@"^[\s0-9A-Fa-f-]*$", RegexOptions.Compiled);

        private static readonly Regex RxErr =
            new Regex(@"^(.+?):(\d+):\s*(error|warning|fatal)\s*:\s*(.*)$",
                RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>在当前目录/PATH/源目录里找 nasm.exe</summary>
        public static string FindNasm(string hintPath, string sourceDir)
        {
            if (!string.IsNullOrEmpty(hintPath) && File.Exists(hintPath)) return hintPath;

            var cand = new List<string>();
            if (!string.IsNullOrEmpty(sourceDir))
                cand.Add(Path.Combine(sourceDir, "nasm.exe"));
            cand.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nasm.exe"));

            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string p in path.Split(';'))
            {
                if (p.Trim().Length == 0) continue;
                try { cand.Add(Path.Combine(p.Trim(), "nasm.exe")); } catch { }
            }

            foreach (string c in cand)
                if (File.Exists(c)) return c;
            return null;
        }

        public static BuildResult Build(string nasmPath, string asmPath, ushort loadBase)
        {
            var r = new BuildResult();
            var sw = Stopwatch.StartNew();

            if (string.IsNullOrEmpty(asmPath) || !File.Exists(asmPath))
            {
                r.Message = "源文件不存在: " + asmPath;
                return r;
            }
            if (string.IsNullOrEmpty(nasmPath) || !File.Exists(nasmPath))
            {
                r.Message = "找不到 nasm.exe。请在「设置」里指定 NASM 路径，\r\n" +
                            "或把 nasm.exe 放到源文件同目录。";
                return r;
            }

            string dir = Path.GetDirectoryName(asmPath);
            string stem = Path.GetFileNameWithoutExtension(asmPath);
            string bin = Path.Combine(dir, stem + ".bin");
            string lst = Path.Combine(dir, stem + ".lst");

            if (File.Exists(bin)) try { File.Delete(bin); } catch { }
            if (File.Exists(lst)) try { File.Delete(lst); } catch { }

            var psi = new ProcessStartInfo(nasmPath)
            {
                WorkingDirectory = dir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.GetEncoding(936),
                StandardErrorEncoding = Encoding.GetEncoding(936)
            };
            psi.Arguments = string.Format("-f bin -o \"{0}\" -l \"{1}\" \"{2}\"",
                Path.GetFileName(bin), Path.GetFileName(lst), Path.GetFileName(asmPath));
            r.CommandLine = "nasm " + psi.Arguments;

            var sb = new StringBuilder();
            try
            {
                using (var p = new Process { StartInfo = psi })
                {
                    p.Start();
                    sb.Append(p.StandardOutput.ReadToEnd());
                    sb.Append(p.StandardError.ReadToEnd());
                    if (!p.WaitForExit(30000))
                    {
                        try { p.Kill(); } catch { }
                        r.Message = "NASM 超时(30 秒)";
                        return r;
                    }
                    r.Ok = p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                r.Message = "启动 NASM 失败: " + ex.Message;
                return r;
            }

            r.Message = sb.ToString();
            foreach (Match m in RxErr.Matches(r.Message))
            {
                if (m.Groups[3].Value.Equals("error", StringComparison.OrdinalIgnoreCase) ||
                    m.Groups[3].Value.Equals("fatal", StringComparison.OrdinalIgnoreCase))
                {
                    r.FirstErrorLine = int.Parse(m.Groups[2].Value);
                    break;
                }
            }

            if (!r.Ok)
            {
                if (r.Message.Trim().Length == 0) r.Message = "NASM 返回非零退出码";
                r.ElapsedMs = sw.ElapsedMilliseconds;
                return r;
            }

            r.BinPath = bin;
            r.LstPath = lst;
            try
            {
                r.Binary = File.ReadAllBytes(bin);
            }
            catch (Exception ex)
            {
                r.Ok = false;
                r.Message = "读取 " + bin + " 失败: " + ex.Message;
                return r;
            }

            if (File.Exists(lst))
            {
                try { r.Map = ParseLst(lst); }
                catch { r.Map = SourceMap.Empty; }
            }

            if (loadBase + r.Binary.Length > 0x10000)
            {
                r.Ok = false;
                r.Message = string.Format(
                    "镜像长 {0} 字节, 从 {1:X4} 装载会越过 64KB 边界。请调低装载地址。",
                    r.Binary.Length, loadBase);
                return r;
            }
            if (loadBase + r.Binary.Length > 0x8000)
            {
                r.Message += string.Format("\r\n[警告] {0:X4}-{1:X4} 超出板载 RAM(0000-7FFF), 写入会被丢弃。",
                    loadBase, loadBase + r.Binary.Length - 1);
            }

            // 机器码清单(地址 + 字节 + 源行), 供"机器码"页显示
            try { r.Code = CodeListing.Build(lst, asmPath, r.Binary); }
            catch { r.Code = new List<CodeLine>(); }

            r.ElapsedMs = sw.ElapsedMilliseconds;
            return r;
        }

        public static SourceMap ParseLst(string lstPath)
        {
            var map = new SourceMap();
            string text = File.ReadAllText(lstPath, Encoding.GetEncoding(936));
            int seq = 0;      // lst 输出行序号
            int fold = 0;     // 到这里为止的数据折行数
            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            {
                seq++;
                Match m = RxLst.Match(line);
                if (!m.Success) continue;

                // 数据一次排不下时 NASM 会折行续写, 续行只有字节流、没有源码文本。
                // 折行会让后面的"lst 行序号"比"源行号"多 1, 用 fold 补偿回来;
                // 续行本身不记地址, 否则会顶掉紧随其后的真源行(变量地址少 1 字节)。
                if (RxOnlyBytes.IsMatch(m.Groups[3].Value)) { fold++; continue; }

                int ln = seq - fold;
                int off = int.Parse(m.Groups[2].Value, NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture);
                map.Add(ln, off);
            }
            map.Sort();
            return map;
        }
    }
}
