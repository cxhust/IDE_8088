// 界面冒烟测试: 真的把 MainForm 建起来, 用「演示模式」走一遍 编译→下载→单步→读内存
// 编译: csc /codepage:65001 /target:exe /r:System.dll /r:System.Windows.Forms.dll ^
//        /r:System.Drawing.dll /out:tests\uismoke.exe tests\UiSmoke.cs Monitor\*.cs Build\*.cs UI\*.cs
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BdmIde
{
    internal static class UiSmoke
    {
        private static int _pass, _fail;
        private const BindingFlags Priv =
            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        private static void Trace(string s)
        {
            System.IO.File.AppendAllText("_uismoke.trace.txt",
                DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n");
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { _pass++; Console.WriteLine("  PASS  " + name); }
            else { _fail++; Console.WriteLine("  FAIL  " + name + "  << " + detail); }
        }

        private static object Field(object o, string name)
        {
            FieldInfo fi = o.GetType().GetField(name, Priv);
            return fi == null ? null : fi.GetValue(o);
        }

        private static void Call(object o, string name, params object[] args)
        {
            MethodInfo mi = o.GetType().GetMethod(name, Priv);
            if (mi == null) throw new MissingMethodException(name);
            mi.Invoke(o, args);
        }

        private static int AddrOf(string hex)
        {
            int v;
            return int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out v) ? v : -1;
        }

        private static bool IsAddrIn(string hex, int lo, int hi)
        {
            int a = AddrOf(hex);
            return a >= lo && a < hi;
        }

        private static void WaitIdle(Form f, int ms)
        {
            var sw = Stopwatch.StartNew();
            while ((bool)Field(f, "_busy") && sw.ElapsedMilliseconds < ms)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
            Application.DoEvents();
            if ((bool)Field(f, "_busy")) throw new TimeoutException("界面一直忙 (超过 " + ms + " ms)");
        }

        [STAThread]
        private static void Main()
        {
            Console.OutputEncoding = Encoding.GetEncoding(936);
            Console.WriteLine("=== BL2000 IDE 界面冒烟测试 ===");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var f = new MainForm();
            f.Show();
            Application.DoEvents();

            Check("窗口已创建并显示", f.Visible, "");
            Check("标题包含 BL2000", f.Text.IndexOf("BL2000", StringComparison.Ordinal) >= 0, f.Text);

            var edit = Field(f, "_edit") as RichTextBox;
            var grid = Field(f, "_grid") as DataGridView;
            var tabs = Field(f, "_tabs") as TabControl;
            var log = Field(f, "_tbLog") as TextBox;
            Check("编辑器控件存在", edit != null, "");
            Check("寄存器表 13 行", grid != null && grid.Rows.Count == 13,
                  grid == null ? "null" : grid.Rows.Count.ToString());
            Check("页签数 = 7", tabs != null && tabs.TabPages.Count == 7,
                  tabs == null ? "null" : tabs.TabPages.Count.ToString());
            Check("页签第 2 个是堆栈页",
                  tabs != null && tabs.TabPages[1].Text == "堆栈",
                  tabs == null ? "null" : tabs.TabPages[1].Text);
            Check("页签里有变量页",
                  tabs != null && tabs.TabPages[2].Text == "变量",
                  tabs == null ? "null" : tabs.TabPages[2].Text);
            Check("页签里有机器码页",
                  tabs != null && tabs.TabPages[3].Text == "机器码",
                  tabs == null ? "null" : tabs.TabPages[3].Text);
            Check("日志控件存在", log != null, "");

            // ---- 蓝色主题是否真的生效 ----
            var tool = Field(f, "_tool") as ToolStrip;
            var gutter = Field(f, "_gutter") as Control;
            Check("工具栏是深蓝底", tool != null && tool.BackColor.ToArgb() == Skin.Navy.ToArgb(),
                  tool == null ? "null" : tool.BackColor.ToString());
            Check("寄存器表头是深蓝底",
                  grid != null && grid.EnableHeadersVisualStyles == false
                  && grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb() == Skin.Navy.ToArgb(),
                  grid == null ? "null" : grid.ColumnHeadersDefaultCellStyle.BackColor.ToString());
            Check("日志窗是深色终端底",
                  log != null && log.BackColor.ToArgb() == Skin.Terminal.ToArgb(),
                  log == null ? "null" : log.BackColor.ToString());
            Check("状态栏是深蓝底",
                  ((StatusStrip)Field(f, "_status")).BackColor.ToArgb() == Skin.NavyDeep.ToArgb(), "");
            Check("行号栏有高度(Dock=Left 修好)", gutter != null && gutter.Height > 100 && gutter.Width >= 40,
                  gutter == null ? "null" : gutter.Bounds.ToString());

            // ---- 演示模式 ----
            var cbPort = Field(f, "_cbPort") as ToolStripComboBox;
            Check("端口列表含演示模式", cbPort != null && cbPort.Items.Contains("(演示模式)"), "");
            if (cbPort != null) cbPort.SelectedItem = "(演示模式)";
            Call(f, "DoConnect");
            Application.DoEvents();
            var lblState = Field(f, "_lblState") as ToolStripStatusLabel;
            Check("已进入演示模式", lblState != null && lblState.Text.IndexOf("演示", StringComparison.Ordinal) >= 0,
                  lblState == null ? "null" : lblState.Text);

            // ---- 编译真实 .asm(演示模式也可编译, 编译是本地动作) ----
            var cfg = Field(f, "_cfg");
            string root = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string nasm = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(root, "..", "BL2000_Debug_Bootloader", "demo", "nasm.exe"));
            string asm = System.IO.Path.Combine(root, "samples", "sum5.asm");
            if (!System.IO.File.Exists(nasm) || !System.IO.File.Exists(asm))
            {
                Check("示例与 nasm.exe 存在(否则跳过编译/下载)", false, nasm + " | " + asm);
                f.Close();
                Environment.ExitCode = 1;
                return;
            }
            cfg.GetType().GetField("NasmPath").SetValue(cfg, nasm);
            Trace("open " + asm);
            Call(f, "OpenFile", asm);
            f.GetType().GetField("_dirty", Priv).SetValue(f, false);   // 防止 DoBuild 回写示例文件
            Check("打开后无乱码(UTF-8 无 BOM 被正确识别)",
                  edit.Lines.Length >= 20 && edit.Text.IndexOf('?') < 0,
                  "lines=" + edit.Lines.Length);

            // ---- 文件菜单: 打开文件路径 / 复制文件路径 ----
            var menu = Field(f, "_menu") as MenuStrip;
            var fileMenu = menu != null && menu.Items.Count > 0 ? menu.Items[0] as ToolStripMenuItem : null;
            ToolStripItem itReveal = null, itCopy = null;
            if (fileMenu != null)
            {
                foreach (ToolStripItem it in fileMenu.DropDownItems)
                {
                    if (it.Text != null && it.Text.IndexOf("打开文件路径", StringComparison.Ordinal) >= 0) itReveal = it;
                    if (it.Text != null && it.Text.IndexOf("复制文件路径", StringComparison.Ordinal) >= 0) itCopy = it;
                }
            }
            Check("文件菜单有「打开文件路径」", itReveal != null,
                  fileMenu == null ? "无文件菜单" : "项数 " + fileMenu.DropDownItems.Count);
            Check("文件菜单有「复制文件路径」", itCopy != null, "");
            Check("两项都在「另存为」之后、分隔线分组",
                  itReveal != null && itCopy != null
                  && fileMenu.DropDownItems.IndexOf(itCopy) - fileMenu.DropDownItems.IndexOf(itReveal) == 1,
                  "");

            Call(f, "CopyFilePath");
            string clip = "";
            try { clip = Clipboard.GetText(); } catch (Exception ex) { clip = "(剪贴板不可用: " + ex.Message + ")"; }
            if (clip.Length == 0 || clip.StartsWith("(剪贴板不可用", StringComparison.Ordinal))
            {
                // 剪贴板偶尔被别的程序短暂占住, 再试一次(第二次仍空才算失败)
                try { Clipboard.Clear(); } catch { }
                Call(f, "CopyFilePath");
                try { clip = Clipboard.GetText(); } catch (Exception ex) { clip = "(剪贴板不可用: " + ex.Message + ")"; }
            }
            string cur = (string)Field(f, "_path");
            Check("「复制文件路径」把当前路径放进剪贴板", clip == cur, clip + " vs " + cur);

            Trace("build");
            Call(f, "DoBuild");
            WaitIdle(f, 40000);
            Trace("build done");

            var build = Field(f, "_build");
            bool okBuild = build != null && (bool)Field(build, "Ok");
            object bin = Field(build, "Binary");
            int binLen = bin is byte[] ? ((byte[])bin).Length : 0;
            object map = Field(build, "Map");
            int mapCount = map == null ? 0 : (int)map.GetType().GetProperty("Count").GetValue(map, null);
            Check("NASM 编译成功", okBuild, build == null ? "null" : (string)Field(build, "Message"));
            Check("生成 .bin 非空", binLen > 0, binLen.ToString());
            Check("lst 映射到源行", mapCount >= 10, mapCount.ToString());

            // ---- 变量表: 编译后应列出 sum5.asm 里的 data / sum ----
            var gridVars = Field(f, "_gridVars") as DataGridView;
            Check("变量表列数 = 5", gridVars != null && gridVars.Columns.Count == 5,
                  gridVars == null ? "null" : gridVars.Columns.Count.ToString());
            Check("变量表列出 2 个变量", gridVars != null && gridVars.Rows.Count == 2,
                  gridVars == null ? "null" : gridVars.Rows.Count.ToString());
            if (gridVars != null && gridVars.Rows.Count >= 2)
            {
                Check("第一行是 data", (gridVars.Rows[0].Cells[0].Value as string) == "data",
                      gridVars.Rows[0].Cells[0].Value as string);
                Check("data 地址落在 2000-20FF", IsAddrIn((string)gridVars.Rows[0].Cells[1].Value, 0x2000, 0x2100),
                      gridVars.Rows[0].Cells[1].Value as string);
                Check("data 字节数 = 5 个 dw = 10", (gridVars.Rows[0].Cells[2].Value as string) == "10",
                      gridVars.Rows[0].Cells[2].Value as string);
                Check("sum 紧跟在 data 之后(相差 data 的字节数)",
                      AddrOf((string)gridVars.Rows[1].Cells[1].Value)
                      == AddrOf((string)gridVars.Rows[0].Cells[1].Value)
                         + int.Parse((string)gridVars.Rows[0].Cells[2].Value),
                      gridVars.Rows[1].Cells[1].Value as string);
            }

            // ---- 机器码页: 编译后应列出 地址 / 机器码 / 行 / 指令 ----
            var gridCode = Field(f, "_gridCode") as DataGridView;
            var lblCodeInfo = Field(f, "_lblCodeInfo") as Label;
            Check("机器码表列数 = 4", gridCode != null && gridCode.Columns.Count == 4,
                  gridCode == null ? "null" : gridCode.Columns.Count.ToString());
            Check("机器码表已填充", gridCode != null && gridCode.Rows.Count >= 8,
                  gridCode == null ? "null" : gridCode.Rows.Count.ToString());
            if (gridCode != null && gridCode.Rows.Count > 0)
            {
                Check("首条地址 = 2000", (gridCode.Rows[0].Cells[0].Value as string) == "2000",
                      gridCode.Rows[0].Cells[0].Value as string);
                Check("首条机器码以 BE 开头",
                      (gridCode.Rows[0].Cells[1].Value as string).StartsWith("BE", StringComparison.Ordinal),
                      gridCode.Rows[0].Cells[1].Value as string);
                Check("首条给了源行号", gridCode.Rows[0].Cells[2].Value != null
                      && (int)gridCode.Rows[0].Cells[2].Value > 0,
                      gridCode.Rows[0].Cells[2].Value as string);
                Check("首条指令文本非空", ((string)gridCode.Rows[0].Cells[3].Value).Length > 0,
                      gridCode.Rows[0].Cells[3].Value as string);
                bool allHex = true;
                foreach (DataGridViewRow gr in gridCode.Rows)
                    if (((gr.Cells[1].Value as string) ?? "").Length == 0) allHex = false;
                Check("每一行都有机器码", allHex, "rows=" + gridCode.Rows.Count);
                Check("顶部信息写了装载地址与条数",
                      lblCodeInfo != null && lblCodeInfo.Text.IndexOf("2000", StringComparison.Ordinal) >= 0
                      && lblCodeInfo.Text.IndexOf("条", StringComparison.Ordinal) >= 0,
                      lblCodeInfo == null ? "null" : lblCodeInfo.Text);
            }

            if (!okBuild || binLen == 0)
            {
                Console.WriteLine("  SKIP  编译未通过, 跳过下载/单步 (避免弹窗阻塞)");
                f.Close();
                Console.WriteLine();
                Console.WriteLine("结果: {0} 通过, {1} 失败", _pass, _fail);
                Environment.ExitCode = 1;
                return;
            }

            // ---- 下载(演示模式: HEX 解析写进模拟内存) ----
            Trace("download");
            Call(f, "DoDownload");
            WaitIdle(f, 30000);
            Trace("download done");
            var lblInfo = Field(f, "_lblInfo") as ToolStripStatusLabel;
            Check("下载完成", lblInfo != null && lblInfo.Text.IndexOf("下载完成", StringComparison.Ordinal) >= 0,
                  lblInfo == null ? "null" : lblInfo.Text);

            // ---- 单步 ----
            Call(f, "DoStep", "T");
            WaitIdle(f, 20000);
            string ip = grid.Rows[12].Cells[1].Value as string;
            Check("单步后 IP=2001", ip == "2001", ip);
            Check("寄存器已填满(SP=7FFE)",
                  (grid.Rows[4].Cells[1].Value as string) == "7FFE", grid.Rows[4].Cells[1].Value as string);

            // 机器码页的淡黄高亮条应跟着 IP 走到 IP 所在的那一条:
            // 装载基址 2000 的首条是 3 字节的 mov si,imm16, 单步后 IP=2001 仍落在首条内
            if (tabs != null) { tabs.SelectedIndex = 3; Application.DoEvents(); }
            Call(f, "FillCode");
            Call(f, "MarkIpCode");
            Check("机器码页高亮条落在 IP 所在条(IP=2001 → 第 1 条)",
                  gridCode != null && gridCode.Rows.Count > 0
                  && (int)Field(f, "_codeIpIndex") == 0
                  && !gridCode.Rows[0].DefaultCellStyle.BackColor.IsEmpty,
                  gridCode == null ? "null" : (Field(f, "_codeIpIndex") ?? "null").ToString());

            // ---- 复位: 回到起点, 行号栏出现黄色箭头 ----
            Call(f, "DoReset");
            WaitIdle(f, 30000);
            string ipReset = grid.Rows[12].Cells[1].Value as string;
            Check("复位后 IP=2000", ipReset == "2000", ipReset);
            Check("复位后 AX=0000", (grid.Rows[0].Cells[1].Value as string) == "0000",
                  grid.Rows[0].Cells[1].Value as string);
            var pcProp = gutter.GetType().GetProperty("PcLine", Priv);
            object pcVal = pcProp == null ? null : pcProp.GetValue(gutter, null);
            Check("黄色箭头指向起点(第 11 行)", pcVal is int && (int)pcVal == 11,
                  pcVal == null ? "null" : pcVal.ToString());
            Check("状态栏提示已复位", lblInfo != null && lblInfo.Text.IndexOf("已复位", StringComparison.Ordinal) >= 0,
                  lblInfo == null ? "null" : lblInfo.Text);

            // ---- 读内存 ----
            Call(f, "DoReadMem");
            WaitIdle(f, 20000);
            var tbMem = Field(f, "_tbMem") as TextBox;
            Check("内存视图有 dump 行",
                  tbMem != null && tbMem.Text.IndexOf("2000:", StringComparison.Ordinal) >= 0,
                  tbMem == null ? "null" : tbMem.Text.Substring(0, Math.Min(40, tbMem.Text.Length)));

            // ---- 断点 ----
            Call(f, "ToggleBreak", 10);
            var lst = Field(f, "_lstBreak") as ListBox;
            Check("断点被记录", lst != null && lst.Items.Count == 1,
                  lst == null ? "null" : lst.Items.Count.ToString());

            // ---- 刷新变量值(演示模式: 内存里是刚下载的 sum5 数据) ----
            Call(f, "DoRefreshVars");
            WaitIdle(f, 20000);
            if (gridVars != null && gridVars.Rows.Count >= 2)
            {
                string v0 = gridVars.Rows[0].Cells[4].Value as string;
                string v1 = gridVars.Rows[1].Cells[4].Value as string;
                Check("data 值首字节 = 11h", v0 != null && v0.StartsWith("11", StringComparison.Ordinal), v0);
                Check("sum 值为全 0(初值 0, 随 db/dw 宽度)", v1 == "00" || v1 == "00 00", v1);
            }

            // ---- 堆栈页: 切过去应自动读一次(复位后 SS=0000, SP=7FFE) ----
            var tabStack = Field(f, "_tabStack") as TabPage;
            var tbStack = Field(f, "_tbStack") as TextBox;
            var lblStk = Field(f, "_lblStackInfo") as Label;
            if (tabStack != null) tabs.SelectedTab = tabStack;
            WaitIdle(f, 20000);
            string stk = tbStack == null ? "" : tbStack.Text;
            Check("堆栈页有内容", stk.Length > 0, stk.Substring(0, Math.Min(40, stk.Length)));
            Check("首行是列头(偏移 +0..+6)", stk.StartsWith("偏移", StringComparison.Ordinal),
                  stk.Length > 0 ? stk.Substring(0, 8) : "空");
            Check("栈顶偏移 = SP(7FFE)", stk.IndexOf(">7FFE", StringComparison.Ordinal) >= 0,
                  stk.Length > 0 ? stk.Split('\r')[0] : "空");
            Check("状态行给出 SS:SP 与线性地址",
                  lblStk != null && lblStk.Text.IndexOf("SS:SP=0000:7FFE", StringComparison.Ordinal) >= 0
                  && lblStk.Text.IndexOf("线性 7FFE", StringComparison.Ordinal) >= 0,
                  lblStk == null ? "null" : lblStk.Text);
            Check("默认 32 字 = 8 行(每行 4 字)",
                  stk.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length == 9,
                  stk.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length.ToString());

            f.GetType().GetField("_dirty", Priv).SetValue(f, false);   // 别让 Close 弹保存询问
            f.Close();
            Application.DoEvents();

            Console.WriteLine();
            Console.WriteLine("结果: {0} 通过, {1} 失败", _pass, _fail);
            Environment.Exit(_fail == 0 ? 0 : 1);
        }
    }
}
