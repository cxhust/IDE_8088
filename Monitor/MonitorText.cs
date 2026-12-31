using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace BdmIde
{
    /// <summary>一次 SHOW_REGS 的解析结果</summary>
    public sealed class RegisterSet
    {
        public static readonly string[] Names =
        {
            "AX", "BX", "CX", "DX", "SP", "BP",
            "SI", "DI", "DS", "ES", "SS", "CS", "IP"
        };

        private readonly Dictionary<string, ushort> _v = new Dictionary<string, ushort>();

        public string FlagText = "";
        public int FlagWord = 0;

        public ushort this[string name]
        {
            get
            {
                ushort r;
                return _v.TryGetValue(name, out r) ? r : (ushort)0;
            }
            set { _v[name] = value; }
        }

        public bool Has(string name) { return _v.ContainsKey(name); }

        public IEnumerable<KeyValuePair<string, ushort>> Items
        {
            get
            {
                foreach (string n in Names)
                    if (_v.ContainsKey(n))
                        yield return new KeyValuePair<string, ushort>(n, _v[n]);
            }
        }

        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in Items)
                sb.AppendFormat("{0}={1:X4}  ", kv.Key, kv.Value);
            sb.Append(FlagText);
            return sb.ToString();
        }
    }

    /// <summary>停机原因</summary>
    public enum StopKind
    {
        None = 0,
        Step = 1,          // T 单步
        Break = 2,         // 0CCh 断点
        Nmi = 3,           // 面板 NMI
        StepOver = 4       // P 越过 CALL/INT
    }

    /// <summary>把监控程序的文本应答翻译成结构化数据</summary>
    public static class MonitorText
    {
        public const string Prompt = "BDM>";

        private static readonly Regex RxReg =
            new Regex(@"\b(AX|BX|CX|DX|SP|BP|SI|DI|DS|ES|SS|CS|IP)=([0-9A-Fa-f]{4})",
                RegexOptions.Compiled);

        private static readonly Regex RxFlagWord =
            new Regex(@"\b(NV|OV|UP|DN|DI|EI|PL|NG|NZ|ZR|NA|AF|PO|PE|NC|CY)\b",
                RegexOptions.Compiled);

        private static readonly Regex RxDump =
            new Regex(@"^([0-9A-Fa-f]{4}):[ \t]+([0-9A-Fa-f]{2}(?:[ \t]+[0-9A-Fa-f]{2}){0,15})",
                RegexOptions.Compiled | RegexOptions.Multiline);

        /// <summary>解析寄存器三行。找不到任何字段返回 null</summary>
        public static RegisterSet ParseRegisters(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var m = RxReg.Matches(text);
            if (m.Count < 13) return null;

            var rs = new RegisterSet();
            foreach (Match x in m)
                rs[x.Groups[1].Value.ToUpperInvariant()] =
                    Convert.ToUInt16(x.Groups[2].Value, 16);

            // 标志词只从最后一行（含 IP= 的那行）取，避免误抓其它文本
            string flagLine = "";
            foreach (string line in text.Replace("\r", "").Split('\n'))
                if (line.IndexOf("IP=", StringComparison.Ordinal) >= 0)
                    flagLine = line;

            var fw = RxFlagWord.Matches(flagLine);
            if (fw.Count >= 8)
            {
                var parts = new List<string>();
                int start = fw.Count - 8;
                for (int i = start; i < fw.Count; i++) parts.Add(fw[i].Value);
                rs.FlagText = string.Join(" ", parts.ToArray());
                rs.FlagWord = FlagToWord(parts);
            }
            return rs;
        }

        private static int FlagToWord(List<string> f)
        {
            int w = 0x0002;                       // bit1 保留位, 8086 恒为 1
            foreach (string s in f)
            {
                switch (s)
                {
                    case "OV": w |= 0x0800; break;
                    case "DN": w |= 0x0400; break;
                    case "EI": w |= 0x0200; break;
                    case "NG": w |= 0x0080; break;
                    case "ZR": w |= 0x0040; break;
                    case "AF": w |= 0x0010; break;
                    case "PE": w |= 0x0004; break;
                    case "CY": w |= 0x0001; break;
                }
            }
            return w;
        }

        /// <summary>解析停机原因</summary>
        public static StopKind ParseStop(string text)
        {
            if (string.IsNullOrEmpty(text)) return StopKind.None;
            int i = text.IndexOf("** 停机 **", StringComparison.Ordinal);
            if (i < 0) return StopKind.None;
            string tail = text.Substring(i);
            if (tail.IndexOf("越过 CALL", StringComparison.Ordinal) >= 0) return StopKind.StepOver;
            if (tail.IndexOf("NMI", StringComparison.Ordinal) >= 0) return StopKind.Nmi;
            if (tail.IndexOf("断点", StringComparison.Ordinal) >= 0) return StopKind.Break;
            if (tail.IndexOf("单步", StringComparison.Ordinal) >= 0) return StopKind.Step;
            return StopKind.None;
        }

        public static string StopText(StopKind k)
        {
            switch (k)
            {
                case StopKind.Step: return "单步";
                case StopKind.Break: return "断点";
                case StopKind.Nmi: return "NMI 按键";
                case StopKind.StepOver: return "单步(越过 CALL/INT)";
                default: return "";
            }
        }

        /// <summary>解析 D 命令的内存行: 地址 → 字节</summary>
        public static List<KeyValuePair<ushort, byte[]>> ParseDump(string text)
        {
            var list = new List<KeyValuePair<ushort, byte[]>>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (Match m in RxDump.Matches(text))
            {
                ushort addr = Convert.ToUInt16(m.Groups[1].Value, 16);
                string[] tok = m.Groups[2].Value.Split(
                    new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                var bytes = new byte[tok.Length];
                for (int i = 0; i < tok.Length; i++)
                    bytes[i] = Convert.ToByte(tok[i], 16);
                list.Add(new KeyValuePair<ushort, byte[]>(addr, bytes));
            }
            return list;
        }

        /// <summary>每行 perLine 字节的 hexdump, 默认只出十六进制(窄面板放得下)</summary>
        public static string FormatHexDump(List<KeyValuePair<ushort, byte[]>> dump, int perLine)
        {
            return FormatHexDump(dump, perLine, false);
        }

        /// <summary>把字节按固定宽度重排成 hexdump; withAscii=true 时行尾再加一列可打印字符</summary>
        public static string FormatHexDump(List<KeyValuePair<ushort, byte[]>> dump, int perLine, bool withAscii)
        {
            if (dump == null || dump.Count == 0) return "";
            if (perLine < 1) perLine = 16;

            // 先把地址连续的若干条合成一整段, 再按 perLine 切行; 板子若按 8 字节一行回也照样排成 16
            var seg = new List<KeyValuePair<ushort, byte[]>>();
            int startAddr = 0;
            var buf = new List<byte>();
            bool has = false;
            foreach (var kv in dump)
            {
                if (has && kv.Key == (ushort)(startAddr + buf.Count))
                {
                    buf.AddRange(kv.Value);
                }
                else
                {
                    if (has) seg.Add(new KeyValuePair<ushort, byte[]>(buf.Count > 0 ? (ushort)startAddr : kv.Key, buf.ToArray()));
                    startAddr = kv.Key;
                    buf = new List<byte>(kv.Value);
                    has = true;
                }
            }
            if (has) seg.Add(new KeyValuePair<ushort, byte[]>(buf.Count > 0 ? (ushort)startAddr : (ushort)0, buf.ToArray()));

            var sb = new System.Text.StringBuilder();
            foreach (var kv in seg)
            {
                byte[] b = kv.Value;
                for (int i = 0; i < b.Length; i += perLine)
                {
                    int n = Math.Min(perLine, b.Length - i);
                    sb.AppendFormat("{0:X4}: ", (ushort)(kv.Key + i));
                    for (int j = 0; j < perLine; j++)
                    {
                        if (j < n) sb.AppendFormat("{0:X2} ", b[i + j]);
                        else sb.Append("   ");
                    }
                    if (withAscii)
                    {
                        sb.Append('|');
                        for (int j = 0; j < n; j++)
                        {
                            byte c = b[i + j];
                            sb.Append(c >= 0x20 && c <= 0x7E ? (char)c : '.');
                        }
                        for (int j = n; j < perLine; j++) sb.Append(' ');
                        sb.Append('|');
                    }
                    sb.Append("\r\n");
                }
            }
            return sb.ToString();
        }

        //====================================================================
        // 堆栈视图
        //====================================================================
        /// <summary>
        /// 把从 (SS*16+SP) 起读到的一段内存排成"堆栈视图"。
        /// buf 从栈顶开始, 按 8088 小端取字; 每行 4 字(8 字节), 第一行前缀 '>' 标栈顶。
        /// 行格式: ">7FF0 0202 0000 0000 0000 |........|"
        /// </summary>
        public static string FormatStack(ushort ss, ushort sp, byte[] buf, int words)
        {
            if (words < 1) words = 1;
            if (buf == null) buf = new byte[0];
            if (words * 2 > buf.Length) words = buf.Length / 2;

            var sb = new System.Text.StringBuilder();
            sb.Append("偏移    +0   +2   +4   +6   |ASCII  |\r\n");
            for (int w = 0; w < words; w += 4)
            {
                int lineWords = Math.Min(4, words - w);
                ushort off = (ushort)((sp + w * 2) & 0xFFFF);
                sb.Append(w == 0 ? '>' : ' ');
                sb.AppendFormat("{0:X4} ", off);
                var ascii = new System.Text.StringBuilder();
                for (int j = 0; j < 4; j++)
                {
                    if (j < lineWords)
                    {
                        int i = (w + j) * 2;
                        int v = buf[i] | (buf[i + 1] << 8);
                        sb.AppendFormat("{0:X4} ", v);
                        ascii.Append(buf[i] >= 0x20 && buf[i] <= 0x7E ? (char)buf[i] : '.');
                        ascii.Append(buf[i + 1] >= 0x20 && buf[i + 1] <= 0x7E ? (char)buf[i + 1] : '.');
                    }
                    else
                    {
                        sb.Append("     ");
                        ascii.Append("  ");
                    }
                }
                sb.Append('|').Append(ascii).Append("|\r\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 在堆栈区里找"疑似返回地址": 字值落在可执行代码段 [codeLo, codeHi) 内。
        /// 只做提示, 8088 没有帧指针, 无法可靠回溯。返回相对 SP 的偏移(4 位 hex)。
        /// </summary>
        public static List<ushort> SuspectReturns(ushort sp, byte[] buf, int words, int codeLo, int codeHi)
        {
            var list = new List<ushort>();
            if (buf == null || codeHi <= codeLo) return list;
            if (words * 2 > buf.Length) words = buf.Length / 2;
            for (int w = 0; w < words; w++)
            {
                int i = w * 2;
                int v = buf[i] | (buf[i + 1] << 8);
                if (v >= codeLo && v < codeHi) list.Add((ushort)((sp + i) & 0xFFFF));
            }
            return list;
        }

        /// <summary>解析 L 命令的结束提示, 返回 null 表示没找到</summary>
        public static string ParseLoadedRange(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            const string key = "装载完成, 地址范围 ";
            int i = text.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return null;
            string s = text.Substring(i + key.Length).Trim();
            int nl = s.IndexOfAny(new[] { '\r', '\n' });
            return nl >= 0 ? s.Substring(0, nl) : s;
        }

        /// <summary>识别监控程序报的错</summary>
        public static string DetectError(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (text.IndexOf("参数错误", StringComparison.Ordinal) >= 0)
                return "参数错误(地址须在 0000-FFFF 线性范围内)";
            if (text.IndexOf("命令无法识别", StringComparison.Ordinal) >= 0)
                return "命令无法识别";
            if (text.IndexOf("HEX 记录错误", StringComparison.Ordinal) >= 0)
                return "HEX 记录错误";
            if (text.IndexOf("断点设置失败", StringComparison.Ordinal) >= 0)
                return "断点设置失败: 该地址不可写";
            if (text.IndexOf("已中止", StringComparison.Ordinal) >= 0)
                return "已中止";
            return null;
        }

        /// <summary>去掉命令回显的头部（第一行），日志里更干净</summary>
        public static string StripEcho(string reply, string command)
        {
            if (string.IsNullOrEmpty(reply)) return reply;
            string s = reply.Replace("\r\n", "\n");
            string head = command.Replace("\r\n", "\n");
            if (s.StartsWith(head, StringComparison.Ordinal))
                s = s.Substring(head.Length);
            return s.TrimStart('\n');
        }
    }
}
