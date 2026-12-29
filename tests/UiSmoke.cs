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
            Check("页签数 = 5", tabs != null && tabs.TabPages.Count == 5,
                  tabs == null ? "null" : tabs.TabPages.Count.ToString());
            Check("页签里有变量页",
                  tabs != null && tabs.TabPages[1].Text == "变量",
                  tabs == null ? "null" : tabs.TabPages[1].Text);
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
                Check("data 地址 2019", (gridVars.Rows[0].Cells[1].Value as string) == "2019",
                      gridVars.Rows[0].Cells[1].Value as string);
                Check("data 占 5 字节", (gridVars.Rows[0].Cells[2].Value as string) == "5",
                      gridVars.Rows[0].Cells[2].Value as string);
                Check("sum 地址 201E", (gridVars.Rows[1].Cells[1].Value as string) == "201E",
                      gridVars.Rows[1].Cells[1].Value as string);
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
                Check("data 值为 11 22 33 44 55", v0 == "11 22 33 44 55", v0);
                Check("sum 值为全 0(初值 0, 随 db/dw 宽度)", v1 == "00" || v1 == "00 00", v1);
            }

            f.GetType().GetField("_dirty", Priv).SetValue(f, false);   // 别让 Close 弹保存询问
            f.Close();
            Application.DoEvents();

            Console.WriteLine();
            Console.WriteLine("结果: {0} 通过, {1} 失败", _pass, _fail);
            Environment.Exit(_fail == 0 ? 0 : 1);
        }
    }
}
