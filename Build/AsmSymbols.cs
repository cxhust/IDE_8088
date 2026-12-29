using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BdmIde
{
    /// <summary>源码里的一个数据变量: 名字 + 段内偏移 + 字节数</summary>
    public sealed class AsmSymbol
    {
        public string Name = "";
        public int Offset;          // 段内偏移(lst 给出的值)
        public int Size = 1;        // 字节数
        public int SrcLine;         // 源码行号(1 起)
        public string Decl = "";    // db / dw / dd / resb ...

        public int Addr(ushort loadBase) { return (loadBase + Offset) & 0xFFFF; }
    }

    /// <summary>
    /// 从源码 + lst 地址表里扒出数据变量: 只认 "名字: db/dw/dd/times/resb ..." 这种定义,
    /// 地址取 lst 里该源行的偏移, 尺寸按伪指令与操作数个数算.
    /// </summary>
    public static class AsmSymbols
    {
        private static readonly Regex RxLabelColon = new Regex(
            @"^([A-Za-z_.$?@#][\w.$?@#]*)\s*:\s*", RegexOptions.Compiled);

        private static readonly Regex RxLabelBare = new Regex(
            @"^([A-Za-z_.$?@#][\w.$?@#]*)\s+(?=(?:times\s+|db\b|dw\b|dd\b|dq\b|dt\b|resb\b|resw\b|resd\b|resq\b))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RxEqu = new Regex(
            @"^\s*([A-Za-z_.$?@#][\w.$?@#]*)\s+equ\s+([^\s,;]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RxTimes = new Regex(
            @"^times\s+([^\s]+)\s+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RxDir = new Regex(
            @"^(db|dw|dd|dq|dt|resb|resw|resd|resq)\b\s*(.*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        /// <summary>解析变量表; map 来自 lst, enc 是源文件编码</summary>
        public static List<AsmSymbol> Parse(string asmPath, SourceMap map, Encoding enc)
        {
            var list = new List<AsmSymbol>();
            if (string.IsNullOrEmpty(asmPath) || !File.Exists(asmPath)) return list;

            string[] lines;
            try { lines = File.ReadAllLines(asmPath, enc ?? Encoding.GetEncoding(936)); }
            catch { return list; }

            // 先收集 equ 常量, 好算 times / resb 的计数
            var consts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                Match me = RxEqu.Match(StripComment(lines[i]));
                if (!me.Success) continue;
                int v;
                if (TryNum(me.Groups[2].Value, consts, out v)) consts[me.Groups[1].Value] = v;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNo = i + 1;
                string s = StripComment(lines[i]).Trim();
                if (s.Length == 0) continue;
                if (s.StartsWith("%", StringComparison.Ordinal)) continue;
                if (s.StartsWith(";", StringComparison.Ordinal)) continue;

                string name = null;
                Match ml = RxLabelColon.Match(s);
                if (ml.Success)
                {
                    name = ml.Groups[1].Value;
                    s = s.Substring(ml.Length).Trim();
                    if (s.Length == 0) continue;                 // 纯标号, 不是变量
                }
                else
                {
                    Match mn = RxLabelBare.Match(s);
                    if (mn.Success)
                    {
                        name = mn.Groups[1].Value;
                        s = s.Substring(mn.Length).Trim();
                    }
                }
                if (string.IsNullOrEmpty(name)) continue;        // 普通指令行

                int count = 1;
                Match mt = RxTimes.Match(s);
                if (mt.Success)
                {
                    int c;
                    if (!TryNum(mt.Groups[1].Value, consts, out c) || c <= 0) continue;
                    count = c;
                    s = s.Substring(mt.Length).Trim();
                }

                Match md = RxDir.Match(s);
                if (!md.Success) continue;                       // label 后面不是数据伪指令
                string dir = md.Groups[1].Value.ToLowerInvariant();
                string args = md.Groups[2].Value.Trim();

                int width = Width(dir);
                int unit;
                if (dir.StartsWith("res", StringComparison.Ordinal))
                {
                    int c2;
                    if (!TryNum(args, consts, out c2) || c2 <= 0) c2 = 1;
                    unit = c2 * width;
                }
                else
                {
                    unit = InitBytes(args, width);
                }
                int size = unit * count;
                if (size <= 0) size = width;

                int off;
                if (!map.TryOffsetOfLine(lineNo, out off)) continue;   // 该行没生成字节, 无地址

                var sym = new AsmSymbol();
                sym.Name = name;
                sym.Offset = off;
                sym.Size = size;
                sym.SrcLine = lineNo;
                sym.Decl = dir;
                list.Add(sym);
            }
            return list;
        }

        private static int Width(string dir)
        {
            switch (dir)
            {
                case "dw": case "resw": return 2;
                case "dd": case "resd": return 4;
                case "dq": case "resq": return 8;
                case "dt": return 10;
                default: return 1;          // db / resb
            }
        }

        /// <summary>初值列表占几个字节: 字符串按字符数, 其它操作数按单元宽度</summary>
        private static int InitBytes(string args, int width)
        {
            if (args.Length == 0) return width;
            int bytes = 0;
            int i = 0;
            while (i < args.Length)
            {
                char c = args[i];
                if (c == '\'' || c == '"' || c == '`')
                {
                    char q = c;
                    i++;
                    int len = 0;
                    while (i < args.Length && args[i] != q)
                    {
                        if (args[i] == '\\' && q != '`' && i + 1 < args.Length) i++;
                        len++;
                        i++;
                    }
                    if (i < args.Length) i++;
                    bytes += len;
                    continue;
                }
                if (c == ',' || c == ' ' || c == '\t') { i++; continue; }

                // 一个非字符串操作数: 吃到顶层逗号为止(括号里的逗号不算)
                int depth = 0;
                int j = i;
                while (j < args.Length)
                {
                    char d = args[j];
                    if (d == '(' || d == '[') depth++;
                    else if (d == ')' || d == ']') depth--;
                    else if ((d == ',' || d == ' ' || d == '\t') && depth <= 0) break;
                    j++;
                }
                if (j > i) bytes += width;
                i = j;
            }
            return bytes > 0 ? bytes : width;
        }

        /// <summary>数字字面量或已定义的 equ 常量</summary>
        private static bool TryNum(string t, Dictionary<string, int> consts, out int v)
        {
            v = 0;
            if (string.IsNullOrEmpty(t)) return false;
            t = t.Trim();
            if (consts != null && consts.TryGetValue(t, out v)) return true;

            string s = t.Replace("_", "").Replace(" ", "");
            bool neg = false;
            if (s.StartsWith("-", StringComparison.Ordinal)) { neg = true; s = s.Substring(1); }
            if (s.StartsWith("+", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length == 0) return false;

            try
            {
                if (s.EndsWith("h", StringComparison.OrdinalIgnoreCase) && s.Length > 1)
                    v = Convert.ToInt32(s.Substring(0, s.Length - 1), 16);
                else if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    v = Convert.ToInt32(s.Substring(2), 16);
                else if (s.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
                    v = Convert.ToInt32(s.Substring(2), 2);
                else if (s.EndsWith("b", StringComparison.OrdinalIgnoreCase) && s.Length > 1
                         && IsDigits(s.Substring(0, s.Length - 1), 2))
                    v = Convert.ToInt32(s.Substring(0, s.Length - 1), 2);
                else if (IsDigits(s, 10))
                    v = int.Parse(s, CultureInfo.InvariantCulture);
                else
                    return false;
            }
            catch { return false; }

            if (neg) v = -v;
            return true;
        }

        private static bool IsDigits(string s, int b)
        {
            if (s.Length == 0) return false;
            foreach (char c in s)
            {
                if (b == 2) { if (c != '0' && c != '1') return false; }
                else { if (c < '0' || c > '9') return false; }
            }
            return true;
        }

        /// <summary>去掉行尾注释; 引号里的 ; 不算注释</summary>
        public static string StripComment(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            bool inQ = false;
            char q = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inQ)
                {
                    if (c == q) inQ = false;
                }
                else if (c == '\'' || c == '"' || c == '`')
                {
                    inQ = true;
                    q = c;
                }
                else if (c == ';')
                {
                    return s.Substring(0, i);
                }
            }
            return s;
        }
    }
}
