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

            if (varMode || stepMode || rstMode)
            {
                Prepare(f);
                if (varMode) Call(f, "DoRefreshVars");
                if (stepMode || rstMode)
                {
                    Call(f, "DoStep", "T");
                    if (rstMode) Call(f, "DoReset");
                }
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
                bmp.Save(outPath, ImageFormat.Png);
                Console.WriteLine("saved " + outPath + " " + w + "x" + h + " " + new FileInfo(outPath).Length + "B");
            }
        }
        catch (Exception ex) { Console.WriteLine("shot: " + ex.Message); }

        Environment.Exit(0);
    }
}
