using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BdmIde
{
    /// <summary>编辑器左侧的行号栏: 行号 + 断点红点 + 程序停留处的黄色箭头, 点击行号切换断点</summary>
    internal sealed class LineGutter : Control
    {
        private RichTextBox _rt;
        private readonly List<int> _breaks = new List<int>();
        private int _pc = -1;                       // 程序停留(当前 IP)所在行, 1 起, -1 不画

        public event Action<int> BreakToggle;

        public LineGutter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = 54;
            BackColor = Skin.BluePale;
            Font = new Font("Consolas", 9.75F);
        }

        public void Attach(RichTextBox rt)
        {
            _rt = rt;
            if (rt != null) Font = new Font(rt.Font.FontFamily, rt.Font.Size);   // 必须与编辑区同字号, 行高才对齐
            rt.VScroll += (s, e) => Invalidate();
            rt.TextChanged += (s, e) => Invalidate();
            rt.Resize += (s, e) => Invalidate();
            Invalidate();
        }

        public void SetBreaks(IEnumerable<int> lines)
        {
            _breaks.Clear();
            if (lines != null) _breaks.AddRange(lines);
            Invalidate();
        }

        /// <summary>设置程序停留行(黄色箭头所指), 传 -1 清除</summary>
        public void SetPc(int line)
        {
            if (line == _pc) return;
            _pc = line;
            Invalidate();
        }

        public int PcLine { get { return _pc; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var bg = new SolidBrush(BackColor)) e.Graphics.FillRectangle(bg, ClientRectangle);
            using (var pen = new Pen(Skin.BlueEdge))
                e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);

            if (_rt == null) return;

            int first = _rt.GetLineFromCharIndex(_rt.GetCharIndexFromPosition(new Point(1, 1)));
            int lines = _rt.Lines.Length;
            int caretLine = _rt.GetLineFromCharIndex(_rt.SelectionStart);
            for (int i = first; i < lines; i++)
            {
                int idx = _rt.GetFirstCharIndexFromLine(i);
                if (idx < 0) break;
                Point p = _rt.GetPositionFromCharIndex(idx);
                if (p.Y > ClientSize.Height) break;

                int no = i + 1;
                bool isPc = (no == _pc);

                // 停留行: 淡黄底条 (盖住光标行的浅蓝, 让"跑到哪了"一眼看见)
                if (isPc)
                {
                    using (var hl = new SolidBrush(Skin.PcRow))
                        e.Graphics.FillRectangle(hl, 0, p.Y, Width - 1, Font.Height + 2);
                }
                else if (i == caretLine)
                {
                    using (var hl = new SolidBrush(Skin.BlueLight))
                        e.Graphics.FillRectangle(hl, 0, p.Y, Width - 1, Font.Height + 2);
                }

                // 黄色三角箭头 ▶ 指向当前指令
                if (isPc)
                {
                    var tri = new Point[]
                    {
                        new Point(3, p.Y + 3),
                        new Point(3, p.Y + Font.Height - 1),
                        new Point(12, p.Y + (Font.Height + 2) / 2 - 1)
                    };
                    using (var br = new SolidBrush(Skin.PcArrow)) e.Graphics.FillPolygon(br, tri);
                    using (var pe = new Pen(Color.FromArgb(190, 120, 0)))
                        e.Graphics.DrawPolygon(pe, tri);
                }

                if (_breaks.Contains(no))
                {
                    using (var br = new SolidBrush(Skin.BreakDot))
                        e.Graphics.FillEllipse(br, 15, p.Y + 4, 8, 8);
                }

                TextRenderer.DrawText(e.Graphics, no.ToString(), Font,
                    new Rectangle(24, p.Y, Width - 28, 18),
                    isPc ? Color.FromArgb(150, 96, 0) : Skin.TextDim,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_rt == null || e.Button != MouseButtons.Left) return;
            int ch = _rt.GetCharIndexFromPosition(new Point(1, e.Y));
            int line = _rt.GetLineFromCharIndex(ch) + 1;
            if (BreakToggle != null) BreakToggle(line);
        }
    }
}
