using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// offline preview helper: build real window -> demo mode -> PrintWindow -> PNG -> exit
// args: <out.png> [asm] [tabIndex] [dtb|mem|mem2|var|step|rst] [ascii]
//   var  : build, seed sum5.bin, refresh variable grid (tab 1)
//   step : build, seed, single-step once (IP moves, yellow arrow follows)
//   rst  : build, seed, single-step then reset (arrow back to entry)
internal static class Shot
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out RECT r);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int L, T, R, B; }

    private static BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void WaitIdle(Form f, int maxMs)
    {
        int t = 0;
        while (t < maxMs)
        {
            Application.DoEvents();
            object busy = f.GetType().GetField("_busy", F).GetValue(f);
            if (!(busy is bool) || !(bool)busy) return;
            Thread.Sleep(50);
            t += 50;
        }
        Console.WriteLine("warn: busy timeout");
    }

    private static void Call(Form f, string name, params object[] a)
    {
        MethodInfo m = f.GetType().GetMethod(name, F);
        if (m != null) { m.Invoke(f, a); WaitIdle(f, 40000); }
    }

    private static void SeedMem(Form f, bool withText)
    {
        try
        {
            var mon = f.GetType().GetField("_mon", F).GetValue(f);
            if (mon == null) return;
            var mem = mon.GetType().GetField("_mem", F).GetValue(mon) as byte[];
            string bin = Path.Combine(Environment.CurrentDirectory, "samples", "sum5.bin");
            if (mem == null || !File.Exists(bin)) return;
            byte[] bb = File.ReadAllBytes(bin);
            Array.Copy(bb, 0, mem, 0x2000, bb.Length);
            if (withText)
            {
                byte[] st = System.Text.Encoding.ASCII.GetBytes("BL2000 8088 DEBUG MONITOR DEMO");
                Array.Copy(st, 0, mem, 0x2030, st.Length);
            }
            Console.WriteLine("mem seeded " + bb.Length + "B");
        }
        catch (Exception ex) { Console.WriteLine("seed: " + ex.Message); }
        Application.DoEvents();
    }

    // 给堆栈页造点内容: 模拟一次 CALL 之后栈上压着返回地址 2000
    private static void SeedStack(Form f)
    {
        try
        {
            object mon = f.GetType().GetField("_mon", F).GetValue(f);
            if (mon == null) return;
            byte[] mem = mon.GetType().GetField("_mem", F).GetValue(mon) as byte[];
            if (mem == null) return;
            byte[] stk =
            {
                0x00, 0x00, 0x02, 0x02, 0x34, 0x12, 0x00, 0x20,
                0x41, 0x42, 0x68, 0x69, 0x00, 0x00, 0x00, 0x00
            };
            Array.Copy(stk, 0, mem, 0x7FF0, stk.Length);
            mon.GetType().GetMethod("Execute").Invoke(mon, new object[] { "R SP 7FF0", 1000 });
            Console.WriteLine("stack seeded, SP=7FF0");
        }
        catch (Exception ex) { Console.WriteLine("seedstk: " + ex.Message); }
        Application.DoEvents();
    }

    // call_demo 停在 level3 入口的现场(数值由 tools\test_call_demo.py 用 unicorn 跑出来)
    //   SP=7FF8, 栈上依次压着 204A / 2045 / 201F 三个返回地址, IP 停在 level3 的 mov ax,0100h
    private static void SeedCallScene(Form f)
    {
        try
        {
            object mon = f.GetType().GetField("_mon", F).GetValue(f);
            if (mon == null) return;
            byte[] mem = mon.GetType().GetField("_mem", F).GetValue(mon) as byte[];
            if (mem != null)
            {
                byte[] stk = { 0x4A, 0x20, 0x45, 0x20, 0x1F, 0x20, 0x00, 0x00 };
                Array.Copy(stk, 0, mem, 0x7FF8, stk.Length);
            }
            MethodInfo ex = mon.GetType().GetMethod("Execute");
            ex.Invoke(mon, new object[] { "R SP 7FF8", 1000 });
            ex.Invoke(mon, new object[] { "R IP 204E", 1000 });
            string regs = (string)ex.Invoke(mon, new object[] { "R", 1000 });
            Call(f, "ApplyRegisters", regs, BdmIde.StopKind.None);   // 刷寄存器页 + 黄色箭头
            Console.WriteLine("call scene seeded: SP=7FF8 IP=204E");
        }
        catch (Exception ex) { Console.WriteLine("seedcall: " + ex.Message); }
        Application.DoEvents();
    }

    private static void Prepare(Form f)
    {
        object cfgObj = f.GetType().GetField("_cfg", F).GetValue(f);
        string nasm = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory,
            "..", "BL2000_Debug_Bootloader", "demo", "nasm.exe"));
        if (File.Exists(nasm) && cfgObj != null)
            cfgObj.GetType().GetField("NasmPath").SetValue(cfgObj, nasm);
        f.GetType().GetField("_dirty", F).SetValue(f, false);

        Call(f, "DoBuild");
        SeedMem(f, false);
    }

    [STAThread]
    private static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "ui_preview.png";
        string asmPath = args.Length > 1 ? args[1] : "";
        int tabIdx = args.Length > 2 ? int.Parse(args[2]) : -1;
        string mode = args.Length > 3 ? args[3] : "";
        bool buildDl = mode == "mem2";
        bool readMem = mode == "mem" || mode == "mem2";
        bool varMode = mode == "var";
        bool stepMode = mode == "step";
        bool rstMode = mode == "rst";
        bool stackMode = mode == "stack";
        bool callMode = mode == "call";
        bool menuMode = mode == "menu";
        bool codeMode = mode == "code";

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var f = new BdmIde.MainForm();
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(30, 30);
        f.Show();
        Application.DoEvents();

        try
        {
            if (asmPath.Length > 0) Call(f, "OpenFile", asmPath);

            var cbp = (ToolStripComboBox)f.GetType().GetField("_cbPort", F).GetValue(f);
            if (cbp != null) cbp.SelectedIndex = 0;
            Call(f, "DoConnect");
            Call(f, "DoReadRegs");

            if (varMode || stepMode || rstMode || stackMode || callMode || codeMode)
            {
                Prepare(f);
                if (varMode) Call(f, "DoRefreshVars");
                if (stepMode || rstMode || codeMode)
                {
                    Call(f, "DoStep", "T");
                    if (rstMode) Call(f, "DoReset");
                }
                if (stackMode) SeedStack(f);      // 切到堆栈页时会自动读一次
                if (callMode) SeedCallScene(f);
            }

            if (readMem)
            {
                if (buildDl) SeedMem(f, true);
                Call(f, "DoReadMem");
                if (args.Length > 4 && args[4] == "ascii")
                {
                    var cb = f.GetType().GetField("_cbAscii", F).GetValue(f) as CheckBox;
                    if (cb != null) { cb.Checked = true; Application.DoEvents(); }
                }
            }

            var tabs = (TabControl)f.GetType().GetField("_tabs", F).GetValue(f);
            if (tabIdx >= 0 && tabs != null && tabIdx < tabs.TabPages.Count)
                tabs.SelectedIndex = tabIdx;

            if (codeMode)
            {
                // 先让机器码页显示出来(ListView 句柄建立后, 选中与淡黄底才会画), 再标记 IP 所在条
                if (tabs != null) { tabs.SelectedIndex = 3; Application.DoEvents(); }
                Call(f, "FillCode");
                Call(f, "MarkIpCode");
                Console.WriteLine("code page shown");
            }

            if (menuMode)
            {
                // 展开"文件"菜单, 让它成为真实弹出的窗口
                var menu = f.GetType().GetField("_menu", F).GetValue(f) as MenuStrip;
                var fm = menu != null && menu.Items.Count > 0 ? menu.Items[0] as ToolStripMenuItem : null;
                if (fm != null) { fm.ShowDropDown(); Console.WriteLine("menu dropped"); }
            }
        }
        catch (Exception ex) { Console.WriteLine("prep: " + ex.Message); }

        for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(25); }
        Application.DoEvents();

        try
        {
            RECT r;
            GetWindowRect(f.Handle, out r);
            int w = r.R - r.L, h = r.B - r.T;
            bool dtb = mode == "dtb";
            var gut = (Control)f.GetType().GetField("_gutter", F).GetValue(f);
            var edt = (Control)f.GetType().GetField("_edit", F).GetValue(f);
            Console.WriteLine("gutter=" + (gut != null ? gut.Bounds.ToString() : "null")
                              + " | edit=" + (edt != null ? edt.Bounds.ToString() : "null"));

            using (var bmp = new Bitmap(w, h))
            {
                if (dtb)
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                }
                else
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        PrintWindow(f.Handle, hdc, 2);
                        g.ReleaseHdc(hdc);
                    }
                }

                // 菜单模式: 下拉窗口是独立顶层窗口, PrintWindow 主窗不含它, 单独抓再贴回原位
                if (menuMode)
                {
                    var menu = f.GetType().GetField("_menu", F).GetValue(f) as MenuStrip;
                    var fm = menu != null && menu.Items.Count > 0 ? menu.Items[0] as ToolStripMenuItem : null;
                    if (fm != null && fm.DropDown != null)
                    {
                        IntPtr hdd = (IntPtr)typeof(Control).GetProperty("Handle").GetValue(fm.DropDown, null);
                        RECT dr; GetWindowRect(hdd, out dr);
                        int dw = dr.R - dr.L, dh = dr.B - dr.T;
                        Console.WriteLine("dropdown " + dw + "x" + dh + " at " + (dr.L - r.L) + "," + (dr.T - r.T));
                        if (dw > 0 && dh > 0)
                        {
                            using (var db = new Bitmap(dw, dh))
                            {
                                using (Graphics g2 = Graphics.FromImage(db))
                                {
                                    IntPtr h2 = g2.GetHdc();
                                    PrintWindow(hdd, h2, 0);
                                    g2.ReleaseHdc(h2);
                                }
                                using (Graphics g3 = Graphics.FromImage(bmp))
                                    g3.DrawImage(db, dr.L - r.L, dr.T - r.T);
                            }
                        }
                    }
                }
                bmp.Save(outPath, ImageFormat.Png);
                Console.WriteLine("saved " + outPath + " " + w + "x" + h + " " + new FileInfo(outPath).Length + "B");
            }
        }
        catch (Exception ex) { Console.WriteLine("shot: " + ex.Message); }

        Environment.Exit(0);
    }
}
