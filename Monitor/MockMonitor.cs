using System;
using System.Collections.Generic;
using System.Text;

namespace BdmIde
{
    /// <summary>
    /// 演示模式: 不接板子也能走通"编译→下载→单步→看内存"的界面流程。
    /// 应答文本与真实 BDM 完全一致(取自实板会话样本), 但指令执行是模拟的:
    /// 只让 IP 前进, 不做真正的 8088 译码。界面上会明确标注"演示"。
    /// </summary>
    public sealed class MockMonitor : IMonitor
    {
        private readonly byte[] _mem = new byte[0x10000];
        private readonly Dictionary<string, ushort> _reg = new Dictionary<string, ushort>();
        private readonly List<ushort> _breaks = new List<ushort>();
        private bool _open;

        public MockMonitor()
        {
            Reset();
        }

        private void Reset()
        {
            foreach (string n in RegisterSet.Names) _reg[n] = 0;
            _reg["SP"] = 0x7FFE;
            _reg["IP"] = 0x2000;
            _reg["FLAGS"] = 0x0202;
            _breaks.Clear();
        }

        public bool IsOpen { get { return _open; } }
        public string Name { get { return "演示模式"; } }

        public void Open(string portName, int baud) { _open = true; }
        public void Close() { _open = false; }
        public void Dispose() { }

        public void WriteRaw(string text) { }

        //--------------------------------------------------------------------
        public string Execute(string command, int timeoutMs)
        {
            string cmd = (command ?? "").Trim().ToUpperInvariant();
            var sb = new StringBuilder();
            sb.Append(cmd).Append("\r\n");

            if (cmd.Length == 0) return Finish(sb);

            char c = cmd[0];
            string rest = cmd.Length > 1 ? cmd.Substring(1).Trim() : "";

            switch (c)
            {
                case '?': Help(sb); break;
                case 'R': DoR(rest, sb); break;
                case 'D': DoD(rest, sb); break;
                case 'E': DoE(rest, sb); break;
                case 'G': DoG(rest, sb); break;
                case 'T': DoStep(sb, StopKind.Step); break;
                case 'P': DoStep(sb, StopKind.StepOver); break;
                case 'V': DoV(sb); break;
                case 'I': sb.Append("\r\nFF\r\n"); break;
                case 'O': break;
                case 'H': DoH(rest, sb); break;
                default:
                    sb.Append("\r\n命令无法识别, 输入 ? 查看命令表\r\n");
                    break;
            }
            return Finish(sb);
        }

        private static string Finish(StringBuilder sb)
        {
            sb.Append("\r\nBDM>");
            return sb.ToString();
        }

        //--------------------------------------------------------------------
        private void Help(StringBuilder sb)
        {
            sb.Append("\r\n---------------- BL2000 DEBUG MONITOR 命令表 ----------------\r\n");
            sb.Append(" ?                显示本表\r\n");
            sb.Append(" R                显示全部寄存器\r\n");
            sb.Append(" R 寄存器 [值]     查看/修改寄存器, 例: R AX 1234\r\n");
            sb.Append(" D [地址 [长度]]   显示内存, 默认 128 字节\r\n");
            sb.Append(" E 地址 [字节..]   修改内存\r\n");
            sb.Append(" G [=地址] [断点..] 运行, 最多4个断点\r\n");
            sb.Append(" T [=地址] [步数]  单步执行\r\n");
            sb.Append(" P [=地址]        单步越过 CALL/INT\r\n");
            sb.Append(" L                接收 Intel HEX 文件\r\n");
            sb.Append("-------------------------------------------------------------\r\n");
        }

        private void DoR(string rest, StringBuilder sb)
        {
            if (rest.Length == 0) { ShowRegs(sb); return; }
            string[] p = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            string name = p[0].ToUpperInvariant();
            if (name.Length == 1) name = name + (p.Length > 1 ? p[1].ToUpperInvariant() : "");
            if (name == "FL") name = "FLAGS";        // 固件里标志字用两字母 FL, 演示模式跟着认
            if (!_reg.ContainsKey(name)) { sb.Append("\r\n参数错误(地址须在 0000-FFFF 线性范围内)\r\n"); return; }

            ushort val;
            if (p.Length > 1 && p[1].Length == 4 && ushort.TryParse(p[1],
                    System.Globalization.NumberStyles.HexNumber, null, out val))
            {
                _reg[name] = val;
            }
            sb.Append(string.Format("\r\n{0}={1:X4}  ", name, _reg[name]));
            if (p.Length == 1) sb.Append(": ");
            sb.Append("\r\n");
        }

        private void ShowRegs(StringBuilder sb)
        {
            sb.Append("\r\n");
            sb.AppendFormat("AX={0:X4}  BX={1:X4}  CX={2:X4}  DX={3:X4}  SP={4:X4}  BP={5:X4}  \r\n",
                _reg["AX"], _reg["BX"], _reg["CX"], _reg["DX"], _reg["SP"], _reg["BP"]);
            sb.AppendFormat("SI={0:X4}  DI={1:X4}  DS={2:X4}  ES={3:X4}  SS={4:X4}  CS={5:X4}  \r\n",
                _reg["SI"], _reg["DI"], _reg["DS"], _reg["ES"], _reg["SS"], _reg["CS"]);
            sb.AppendFormat("IP={0:X4}  {1} \r\n", _reg["IP"], FlagsText());
        }

        private string FlagsText()
        {
            int f = _reg["FLAGS"];
            return string.Format("{0} {1} {2} {3} {4} {5} {6} {7}",
                (f & 0x0800) != 0 ? "OV" : "NV",
                (f & 0x0400) != 0 ? "DN" : "UP",
                (f & 0x0200) != 0 ? "EI" : "DI",
                (f & 0x0080) != 0 ? "NG" : "PL",
                (f & 0x0040) != 0 ? "ZR" : "NZ",
                (f & 0x0010) != 0 ? "AF" : "NA",
                (f & 0x0004) != 0 ? "PE" : "PO",
                (f & 0x0001) != 0 ? "CY" : "NC");
        }

        private void DoD(string rest, StringBuilder sb)
        {
            ushort addr = 0; int len = 128;
            string[] p = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length >= 1) addr = (ushort)ParseHex(p[0]);
            if (p.Length >= 2) len = ParseHex(p[1]);
            if (len <= 0) len = 128;

            sb.Append("\r\n");
            for (int off = 0; off < len; off += 16)
            {
                int a = (addr + off) & 0xFFFF;
                sb.AppendFormat("{0:X4}: ", a);
                var ascii = new StringBuilder();
                for (int i = 0; i < 16; i++)
                {
                    if (off + i >= len) { sb.Append("   "); continue; }
                    byte b = _mem[(a + i) & 0xFFFF];
                    sb.AppendFormat("{0:X2} ", b);
                    ascii.Append(b >= 0x20 && b < 0x7F ? (char)b : '.');
                    if (i == 7) sb.Append(' ');
                }
                sb.AppendFormat("|{0}|\r\n", ascii);
            }
        }

        private void DoE(string rest, StringBuilder sb)
        {
            string[] p = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 1) { sb.Append("\r\n参数错误(地址须在 0000-FFFF 线性范围内)\r\n"); return; }
            ushort addr = (ushort)ParseHex(p[0]);
            for (int i = 1; i < p.Length; i++)
            {
                int a = (addr + i - 1) & 0xFFFF;
                if (a < 0x8000) _mem[a] = (byte)ParseHex(p[i]);   // ROM 区写不进
            }
            sb.Append("\r\n");
        }

        private void DoG(string rest, StringBuilder sb)
        {
            _breaks.Clear();
            string[] p = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string t0 in p)
            {
                string t = t0.TrimStart('=');
                if (t.Length == 0) continue;
                ushort a = (ushort)ParseHex(t);
                if (t0.StartsWith("=")) _reg["IP"] = a;
                else if (_breaks.Count < 4) _breaks.Add(a);
            }

            // 模拟执行: 找断点或 0C3/0F4, 最多扫 512 字节
            ushort ip = _reg["IP"];
            StopKind kind = StopKind.Step;
            for (int i = 0; i < 512; i++)
            {
                ushort cur = (ushort)((ip + i) & 0xFFFF);
                if (_breaks.Contains(cur)) { _reg["IP"] = cur; kind = StopKind.Break; break; }
                if (_mem[cur] == 0xC3 || _mem[cur] == 0xF4) { _reg["IP"] = (ushort)((cur + 1) & 0xFFFF); break; }
                if (i == 511) _reg["IP"] = (ushort)((ip + 512) & 0xFFFF);
            }
            Halt(sb, kind);
        }

        private void DoStep(StringBuilder sb, StopKind kind)
        {
            _reg["IP"] = (ushort)((_reg["IP"] + 1) & 0xFFFF);
            Halt(sb, kind);
        }

        private void Halt(StringBuilder sb, StopKind kind)
        {
            sb.Append("\r\n\r\n** 停机 ** ").Append(MonitorText.StopText(kind)).Append("\r\n");
            sb.Append("\r\n");
            ShowRegs(sb);
        }

        private void DoV(StringBuilder sb)
        {
            sb.Append("\r\n硬件自检: LED 流水灯(D0-D7) + 8255 数码管显示  8088\r\n");
            sb.Append("\r\nOK\r\n");
        }

        private void DoH(string rest, StringBuilder sb)
        {
            string[] p = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) { sb.Append("\r\n参数错误(地址须在 0000-FFFF 线性范围内)\r\n"); return; }
            int a = ParseHex(p[0]), b = ParseHex(p[1]);
            sb.AppendFormat("\r\n{0:X4} {1:X4}\r\n", (a + b) & 0xFFFF, (a - b) & 0xFFFF);
        }

        //--------------------------------------------------------------------
        public string LoadHex(string[] hexLines, int lineDelayMs, Action<int, int> progress)
        {
            var sb = new StringBuilder();
            sb.Append("L\r\n");
            sb.Append("\r\n请发送 Intel HEX 文件内容(ESC 中止)...\r\n");
            int start = 0xFFFF, end = 0, seg = 0;
            for (int i = 0; i < hexLines.Length; i++)
            {
                sb.Append(hexLines[i]).Append("\r\n");
                ParseHexLine(hexLines[i], ref start, ref end, ref seg);
                if (progress != null) progress(i + 1, hexLines.Length);
            }
            sb.Append(":00000001FF\r\n");
            if (start == 0xFFFF)
                sb.Append("\r\n装载完成, 地址范围 0000-0000\r\n");
            else
                sb.AppendFormat("\r\n装载完成, 地址范围 {0:X4}-{1:X4}\r\n", start, end);
            sb.Append("\r\nBDM>");
            return sb.ToString();
        }

        private void ParseHexLine(string line, ref int start, ref int end, ref int seg)
        {
            if (line.Length < 11 || line[0] != ':') return;
            int len = ParseHex(line.Substring(1, 2));
            int addr = ParseHex(line.Substring(3, 4));
            int type = ParseHex(line.Substring(7, 2));
            if (type == 2) { seg = ParseHex(line.Substring(9, 4)) << 4; return; }
            if (type != 0) return;
            for (int i = 0; i < len; i++)
            {
                int a = (addr + seg + i) & 0xFFFF;
                if (!(a < 0x8000)) continue;
                _mem[a] = (byte)ParseHex(line.Substring(9 + i * 2, 2));
                if (a < start) start = a;
                if (a > end) end = a;
            }
        }

        //--------------------------------------------------------------------
        public string MemoryDump() { return ""; }

        private static int ParseHex(string s)
        {
            int v;
            if (int.TryParse(s, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out v))
                return v;
            return 0;
        }

        //--------------------------------------------------------------------
        /// <summary>供界面显示: 当前内存快照(演示模式)</summary>
        public byte[] Snapshot() { return (byte[])_mem.Clone(); }
    }
}
