using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// offline preview helper: build real window -> demo mode -> PrintWindow -> PNG -> exit
internal static class Shot
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out RECT r);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int L, T, R, B; }

    private static BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "ui_preview.png";
        string asmPath = args.Length > 1 ? args[1] : "";
        int tabIdx = args.Length > 2 ? int.Parse(args[2]) : -1;
        bool readMem = args.Length > 3 && args[3] == "mem";

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var f = new BdmIde.MainForm();
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(30, 30);
        f.Show();
        Application.DoEvents();

        try
        {
            if (asmPath.Length > 0)
            {
                MethodInfo m = f.GetType().GetMethod("OpenFile", F);
                if (m != null) m.Invoke(f, new object[] { asmPath });
                Application.DoEvents();
            }
            var cbp = (ToolStripComboBox)f.GetType().GetField("_cbPort", F).GetValue(f);
            if (cbp != null) cbp.SelectedIndex = 0;
            MethodInfo dc = f.GetType().GetMethod("DoConnect", F);
            if (dc != null) dc.Invoke(f, null);
            Application.DoEvents();
            MethodInfo dr = f.GetType().GetMethod("DoReadRegs", F);
            if (dr != null) dr.Invoke(f, null);
            Application.DoEvents();

            if (readMem)
            {
                MethodInfo dm = f.GetType().GetMethod("DoReadMem", F);
                if (dm != null) dm.Invoke(f, null);
                Application.DoEvents();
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
            bool dtb = args.Length > 3 && args[3] == "dtb";
            var gut = (Control)f.GetType().GetField("_gutter", F).GetValue(f);
            var edt = (Control)f.GetType().GetField("_edit", F).GetValue(f);
            Console.WriteLine("gutter=" + (gut != null ? gut.Bounds.ToString() : "null") + " vis=" + (gut != null && gut.Visible)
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
                Console.WriteLine("saved " + outPath + " " + w + "x" + h + " " + new System.IO.FileInfo(outPath).Length + "B");
            }
        }
        catch (Exception ex) { Console.WriteLine("shot: " + ex.Message); }

        Environment.Exit(0);
    }
}
