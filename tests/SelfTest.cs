// 自测: 用真实板子(仿真)抓下来的会话样本验证协议解析 + HEX 生成 + 演示模式
// 编译: csc /codepage:65001 /out:tests\selftest.exe tests\SelfTest.cs ^
//         Monitor\MonitorText.cs Monitor\IMonitor.cs Monitor\MockMonitor.cs Build\IntelHex.cs Build\NasmBuilder.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BdmIde
{
    internal static class SelfTest
    {
        private static int _pass, _fail;

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { _pass++; Console.WriteLine("  PASS  " + name); }
            else { _fail++; Console.WriteLine("  FAIL  " + name + "   << " + detail); }
        }

        private static string Sample(string name)
        {
            // session.txt 里以 "===== note" 分段
            string path = @"..\BL2000_Debug_Bootloader\tools\_scratch\session.txt";
            string all = File.ReadAllText(path, Encoding.UTF8);
            int i = all.IndexOf("===== " + name, StringComparison.Ordinal);
            if (i < 0) return "";
            int s = all.IndexOf('\n', i) + 1;
            int e = all.IndexOf("===== ", s, StringComparison.Ordinal);
            return e < 0 ? all.Substring(s) : all.Substring(s, e - s);
        }

        private static void Main()
        {
            Console.OutputEncoding = Encoding.GetEncoding(936);
            Console.WriteLine("=== BL2000 IDE 自测 ===");

            Console.WriteLine("[1] SHOW_REGS 解析");
            string r = Sample("b'R\\r'");
            if (r.Length == 0) r = File.ReadAllText(@"..\BL2000_Debug_Bootloader\tools\_scratch\session.txt", Encoding.UTF8);
            RegisterSet rs = MonitorText.ParseRegisters(r);
            Check("解析到 13 个寄存器", rs != null && Count(rs) == 13, rs == null ? "null" : Count(rs).ToString());
            if (rs != null)
            {
                Check("SP=7FFE", rs["SP"] == 0x7FFE, rs["SP"].ToString("X4"));
                Check("IP=2000", rs["IP"] == 0x2000, rs["IP"].ToString("X4"));
                Check("FLAGS=0202", rs.FlagWord == 0x0202, rs.FlagWord.ToString("X4"));
                Check("标志串 NV UP EI PL NZ NA PO NC",
                      rs.FlagText == "NV UP EI PL NZ NA PO NC", rs.FlagText);
            }

            Console.WriteLine("[2] 停机原因");
            Check("单步", MonitorText.ParseStop("** 停机 ** 单步\r\n") == StopKind.Step, "");
            Check("断点", MonitorText.ParseStop("** 停机 ** 断点\r\n") == StopKind.Break, "");
            Check("NMI", MonitorText.ParseStop("** 停机 ** NMI 按键\r\n") == StopKind.Nmi, "");
            Check("越过", MonitorText.ParseStop("** 停机 ** 单步(越过 CALL/INT)\r\n") == StopKind.StepOver, "");
            Check("无停机", MonitorText.ParseStop("AX=0000") == StopKind.None, "");

            Console.WriteLine("[3] D 内存行");
            var dump = MonitorText.ParseDump(
                "2000: 90 00 00 00 00 00 00 00  00 00 00 00 00 00 00 00 |................|\r\n" +
                "2010: 11 22 33 44 55 66 77 88  99 AA BB CC DD EE FF 00 |.\\\"3DUfw.......|");
            Check("2 行", dump.Count == 2, dump.Count.ToString());
            Check("首行 2000 且 16 字节", dump.Count > 0 && dump[0].Key == 0x2000 && dump[0].Value.Length == 16, "");
            Check("次行首字节 11", dump.Count > 1 && dump[1].Value[0] == 0x11, "");

            Console.WriteLine("[4] 装载结果 / 错误");
            Check("地址范围",
                MonitorText.ParseLoadedRange("装载完成, 地址范围 0000-0002\r\n") == "0000-0002", "");
            Check("参数错误", MonitorText.DetectError("参数错误(地址须在 0000-FFFF 线性范围内)") != null, "");
            Check("无法识别", MonitorText.DetectError("命令无法识别, 输入 ? 查看命令表") != null, "");
            Check("正常无错", MonitorText.DetectError("装载完成, 地址范围 0000-0002") == null, "");

            Console.WriteLine("[5] Intel HEX 生成与回读");
            byte[] data = new byte[] { 0x01, 0x02, 0x03 };
            string[] lines = IntelHex.ToLines(data, 0x0000, 16);
            Check("1 行", lines.Length == 1, lines.Length.ToString());
            Check("内容 :03000000010203F7", lines[0] == ":03000000010203F7", lines[0]);
            var back = IntelHex.ParseText(lines[0] + "\r\n" + IntelHex.EofRecord);
            Check("回读 3 字节", back.Count == 1 && back[0].Value.Length == 3, "");
            Check("回读值正确", back[0].Value[0] == 1 && back[0].Value[2] == 3, "");

            byte[] big = new byte[40];
            for (int i = 0; i < big.Length; i++) big[i] = (byte)i;
            string[] l2 = IntelHex.ToLines(big, 0x2000, 16);
            Check("40 字节 -> 3 行", l2.Length == 3, l2.Length.ToString());
            Check("首行地址 2000", l2[0].Substring(3, 4) == "2000", l2[0]);
            Check("第三行 8 字节", l2[2].Substring(1, 2) == "08", l2[2].Substring(1, 2));
            Check("每行 <= 60 字符(BDM 行缓冲上限)", l2[0].Length <= 60, l2[0].Length.ToString());

            Console.WriteLine("[6] 演示模式全流程");
            var m = new MockMonitor();
            m.Open("", 0);
            string rr = m.Execute("R", 1000);
            Check("R 应答以 BDM> 结尾", rr.EndsWith("BDM>"), rr.Substring(Math.Max(0, rr.Length - 8)));
            Check("R 可解析", MonitorText.ParseRegisters(rr) != null, "");
            string t1 = m.Execute("T", 1000);
            Check("T 停机为单步", MonitorText.ParseStop(t1) == StopKind.Step, "");
            Check("T 后 IP=2001", MonitorText.ParseRegisters(t1)["IP"] == 0x2001, "");
            string dd = m.Execute("D 2000 10", 1000);
            Check("D 有内容", MonitorText.ParseDump(dd).Count >= 1, "");
            string lr = m.LoadHex(lines, 0, null);
            Check("L 装载成功", MonitorText.ParseLoadedRange(lr) == "0000-0002",
                  MonitorText.ParseLoadedRange(lr) ?? "null");
            string bad = m.Execute("Z", 1000);
            Check("非法命令报错", MonitorText.DetectError(bad) != null, "");

            Console.WriteLine("[7] lst 地址映射");
            string lst = @"..\BL2000_Debug_Bootloader\bdm.lst";
            if (File.Exists(lst))
            {
                SourceMap map = NasmBuilder.ParseLst(lst);
                Check("解析到地址条目", map.Count > 100, map.Count.ToString());
                int off;
                Check("CMD_R 行有地址", map.TryOffsetOfLine(1681, out off) && off == 0x0716,
                      off.ToString("X4"));
                Check("偏移 0716 反查回 1681 行", map.LineOfOffset(0x0716) == 1681,
                      map.LineOfOffset(0x0716).ToString());
            }
            else Check("bdm.lst 存在", false, lst);

            Console.WriteLine();
            Console.WriteLine("结果: {0} 通过, {1} 失败", _pass, _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static int Count(RegisterSet rs)
        {
            int n = 0;
            foreach (var kv in rs.Items) n++;
            return n;
        }
    }
}
