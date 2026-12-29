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

            Console.WriteLine("[3b] 内存排版(每行 16 字节)");
            var half = MonitorText.ParseDump(
                "2000: 01 02 03 04 05 06 07 08\r\n" +
                "2008: 09 0A 0B 0C 0D 0E 0F 10\r\n");
            string fmt = MonitorText.FormatHexDump(half, 16);
            string[] fl = fmt.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            Check("板子按 8 字节回也排成一行 16 字节", fl.Length == 1, fl.Length.ToString());
            Check("行首是 2000:", fl.Length > 0 && fl[0].StartsWith("2000: ", StringComparison.Ordinal),
                  fl.Length > 0 ? fl[0] : "");
            Check("一行 54 字符(窄面板也放得下)", fl.Length > 0 && fl[0].Length == 54,
                  fl.Length > 0 ? fl[0].Length.ToString() : "");
            Check("默认不带 ASCII 列", fl.Length > 0 && fl[0].IndexOf('|') < 0, "");
            Check("勾上 ASCII 才出现竖线", MonitorText.FormatHexDump(half, 16, true).IndexOf('|') >= 0, "");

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

            Console.WriteLine("[8] 变量解析(源码 + lst 偏移)");
            // 8a: 真实样本 samples\sum5.asm, 地址从 lst 查(这里手工给同值)
            string sum5 = @"samples\sum5.asm";
            if (File.Exists(sum5))
            {
                var map2 = new SourceMap();
                map2.Add(25, 0x19);
                map2.Add(26, 0x1E);
                var v = AsmSymbols.Parse(sum5, map2, new UTF8Encoding(false));
                Check("sum5 解析出 2 个变量", v.Count == 2, v.Count.ToString());
                if (v.Count == 2)
                {
                    Check("data 在 0019", v[0].Name == "data" && v[0].Offset == 0x19, v[0].Name + "@" + v[0].Offset.ToString("X4"));
                    Check("data 占 5 字节", v[0].Size == 5, v[0].Size.ToString());
                    Check("data 来自第 25 行", v[0].SrcLine == 25, v[0].SrcLine.ToString());
                    Check("sum 在 001E", v[1].Name == "sum" && v[1].Offset == 0x1E,
                          v[1].Name + "@" + v[1].Offset.ToString("X4"));
                    Check("sum 是单/双字节标量(跟着 db/dw 走)", v[1].Size == 1 || v[1].Size == 2, v[1].Size.ToString());
                    Check("装到 2000 后 data 地址 2019", v[0].Addr(0x2000) == 0x2019, v[0].Addr(0x2000).ToString("X4"));
                }
            }
            else Check("samples\\sum5.asm 存在", false, sum5);

            // 8b: 各种伪指令 / times / equ 常量 / resb / 纯标号不算
            string tmp = Path.Combine(Path.GetTempPath(), "bdm_vars_selftest.asm");
            string[] src = new string[]
            {
                "org 2000h",            // 1
                "N equ 6",              // 2
                "",                     // 3
                "buf: times 4 dw 0",    // 4   -> 8 字节 @0000
                "txt: db 'ABC', 0",     // 5   -> 4 字节 @0008
                "tbl: resb 10",         // 6   -> 10 字节 @000C
                "ary: times N db 0",    // 7   -> 6 字节 @0016
                "here:",                // 8   纯标号, 不算变量
                "    mov ax, buf",      // 9
                "tail dw 1234h",        // 10  无冒号写法 -> 2 字节 @001E
            };
            File.WriteAllText(tmp, string.Join("\r\n", src) + "\r\n", new UTF8Encoding(false));
            var map3 = new SourceMap();
            map3.Add(4, 0x00);
            map3.Add(5, 0x08);
            map3.Add(6, 0x0C);
            map3.Add(7, 0x16);
            map3.Add(8, 0x1C);
            map3.Add(9, 0x1C);
            map3.Add(10, 0x1E);
            var v3 = AsmSymbols.Parse(tmp, map3, new UTF8Encoding(false));
            Check("纯标号不算变量, 得到 5 个", v3.Count == 5, v3.Count.ToString());
            if (v3.Count == 5)
            {
                Check("times 4 dw = 8 字节", v3[0].Size == 8, v3[0].Size.ToString());
                Check("字符串 'ABC',0 = 4 字节", v3[1].Size == 4, v3[1].Size.ToString());
                Check("resb 10 = 10 字节", v3[2].Size == 10, v3[2].Size.ToString());
                Check("times N(equ 6) = 6 字节", v3[3].Size == 6, v3[3].Size.ToString());
                Check("无冒号写法 tail 也认", v3[4].Name == "tail" && v3[4].Size == 2,
                      v3[4].Name + "/" + v3[4].Size);
            }
            try { File.Delete(tmp); } catch { }

            Console.WriteLine("[9] 复位序列(演示模式)");
            var mr = new MockMonitor();
            mr.Open("", 0);
            mr.Execute("T", 1000);                                   // 先跑一步, IP 离开起点
            string r1 = mr.Execute("R AX 1234", 1000);
            Check("R AX 1234 被接受", MonitorText.DetectError(r1) == null, r1.Trim());
            string rf = mr.Execute("R FL 0202", 1000);
            Check("R FL 0202 被接受(固件里标志字是两字母 FL)", MonitorText.DetectError(rf) == null, rf.Trim());
            var rg = new string[] { "AX", "BX", "CX", "DX", "SI", "DI", "BP", "DS", "ES", "SS" };
            foreach (string rgn in rg) mr.Execute("R " + rgn + " 0000", 1000);
            mr.Execute("R CS 0000", 1000);
            mr.Execute("R SP 7FFE", 1000);
            mr.Execute("R FL 0202", 1000);
            mr.Execute("R IP 2000", 1000);
            RegisterSet rsr = MonitorText.ParseRegisters(mr.Execute("R", 1000));
            Check("复位后 IP=2000", rsr != null && rsr["IP"] == 0x2000, rsr == null ? "null" : rsr["IP"].ToString("X4"));
            Check("复位后 AX 清零", rsr != null && rsr["AX"] == 0, rsr == null ? "null" : rsr["AX"].ToString("X4"));
            Check("复位后 SP=7FFE", rsr != null && rsr["SP"] == 0x7FFE, rsr == null ? "null" : rsr["SP"].ToString("X4"));
            Check("复位后 FLAGS=0202", rsr != null && rsr.FlagWord == 0x0202, rsr == null ? "null" : rsr.FlagWord.ToString("X4"));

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
