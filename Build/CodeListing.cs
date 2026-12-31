using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BdmIde
{
    /// <summary>清单里一条"有机器码"的记录: 段内偏移 + 机器码字节 + 源文件行号与文本</summary>
    public sealed class CodeLine
    {
        public int Offset;                 // 段内偏移(ORG 2000h 时为文件偏移)
        public int SrcLine;                // 源文件行号(1 起, 0 = 未知)
        public byte[] Bytes = new byte[0]; // 机器码(来自 .bin, 长度由下一条的偏移决定)
        public string Text = "";           // 源码行(去首尾空白)
    }

    /// <summary>
    /// 把 NASM 的 .lst + .bin + .asm 合成"地址 - 机器码 - 源行"清单。
    /// 地址与源行取自 .lst(那里有权威的偏移和行号), 机器码字节从 .bin 按区间切片,
    /// 这样不受 .lst 里字节列的排版(如 mov si,data 显示成 BE[2000])影响。
    /// </summary>
    public static class CodeListing
    {
        private static readonly Regex RxLst =
            new Regex(@"^\s*(\d+)\s+([0-9A-Fa-f]{8})\s+(.*)$", RegexOptions.Compiled);

        private static readonly Regex RxOnlyBytes =
            new Regex(@"^[\s0-9A-Fa-f-]*$", RegexOptions.Compiled);

        public static List<CodeLine> Build(string lstPath, string asmPath, byte[] bin)
        {
            var list = new List<CodeLine>();
            if (string.IsNullOrEmpty(lstPath) || !File.Exists(lstPath)) return list;
            if (string.IsNullOrEmpty(asmPath) || !File.Exists(asmPath)) return list;
            if (bin == null) bin = new byte[0];

            string[] src;
            string[] lst;
            try
            {
                src = File.ReadAllLines(asmPath, TextEnc.Auto(asmPath));
                lst = File.ReadAllLines(lstPath, TextEnc.Auto(lstPath));
            }
            catch { return list; }

            int seq = 0;      // lst 输出行序号
            int fold = 0;     // 数据折行续行的累计数
            foreach (string line in lst)
            {
                seq++;
                Match m = RxLst.Match(line);
                if (!m.Success) continue;
                if (RxOnlyBytes.IsMatch(m.Groups[3].Value)) { fold++; continue; }

                int ln = seq - fold;
                int off = int.Parse(m.Groups[2].Value, NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture);
                list.Add(new CodeLine { Offset = off, SrcLine = ln });
            }

            for (int i = 0; i < list.Count; i++)
            {
                CodeLine c = list[i];
                int from = c.Offset;
                int to = i + 1 < list.Count ? list[i + 1].Offset : bin.Length;
                if (to < from) to = from;
                if (from > bin.Length) from = bin.Length;
                if (to > bin.Length) to = bin.Length;
                var b = new byte[to - from];
                if (b.Length > 0) Array.Copy(bin, from, b, 0, b.Length);
                c.Bytes = b;
                c.Text = (c.SrcLine >= 1 && c.SrcLine <= src.Length)
                    ? src[c.SrcLine - 1].Trim() : "";
            }
            return list;
        }

        /// <summary>机器码转 HEX 串; 超过 maxShow 字节时尾部记 "+N"</summary>
        public static string BytesToHex(byte[] b, int maxShow)
        {
            if (b == null || b.Length == 0) return "";
            int n = Math.Min(b.Length, maxShow);
            var sb = new StringBuilder(n * 3);
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(b[i].ToString("X2"));
            }
            if (b.Length > n) sb.Append(" +").Append(b.Length - n);
            return sb.ToString();
        }

        /// <summary>找出覆盖该(段内)偏移的那一条: 起点不超过它的最后一条</summary>
        public static CodeLine FindAt(List<CodeLine> list, int offset)
        {
            if (list == null) return null;
            CodeLine hit = null;
            foreach (CodeLine c in list)
            {
                if (c.Offset <= offset && (hit == null || c.Offset >= hit.Offset)) hit = c;
            }
            return hit;
        }
    }
}
