using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

internal static class Probe
{
    private static BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        var f = new BdmIde.MainForm();
        f.Show();
        Application.DoEvents();

        object g = f.GetType().GetField("_gridCode", F).GetValue(f);
        var grid = g as DataGridView;
        if (grid == null) { Console.WriteLine("_gridCode = null"); return; }

        Console.WriteLine("type        = " + grid.GetType().FullName);
        Console.WriteLine("header back = " + grid.ColumnHeadersDefaultCellStyle.BackColor
                          + " fore = " + grid.ColumnHeadersDefaultCellStyle.ForeColor);
        Console.WriteLine("visualstyle = " + grid.EnableHeadersVisualStyles);
        Console.WriteLine("mode        = " + grid.AutoSizeColumnsMode);
        for (int i = 0; i < grid.Columns.Count; i++)
            Console.WriteLine(string.Format("col{0} '{1}' w={2} fill={3}", i,
                grid.Columns[i].HeaderText, grid.Columns[i].Width, grid.Columns[i].FillWeight));
        Console.WriteLine("rows        = " + grid.Rows.Count);
        Console.WriteLine("bounds      = " + grid.Bounds);
        Console.WriteLine("tab visible = " + ((TabControl)f.GetType().GetField("_tabs", F).GetValue(f)).SelectedTab.Text);
        f.Close();
    }
}
