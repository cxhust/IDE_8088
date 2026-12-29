using System;
using System.Drawing;
using System.Windows.Forms;

namespace BdmIde
{
    /// <summary>蓝色调皮肤色板. 全部颜色集中在这里, 想换主题只改这一个文件</summary>
    internal static class Skin
    {
        // ---- 深蓝系 (菜单栏 / 工具栏 / 表头 / 状态栏) ----
        public static readonly Color Navy      = Color.FromArgb(23, 58, 102);    // #173A66 主深蓝
        public static readonly Color NavyDeep  = Color.FromArgb(14, 38, 70);    // #0E2646 更深蓝
        public static readonly Color Blue      = Color.FromArgb(0, 120, 212);   // #0078D4 强调蓝 (选中/按钮)

        // ---- 浅蓝系 (窗口 / 面板 / 淡底) ----
        public static readonly Color BluePale  = Color.FromArgb(240, 246, 253); // #F0F6FD 面板底
        public static readonly Color BlueLight = Color.FromArgb(214, 232, 248); // #D6E8F8 页签未选中
        public static readonly Color BlueMid   = Color.FromArgb(178, 209, 239); // #B2D1EF 分割线/网格线
        public static readonly Color BlueEdge  = Color.FromArgb(205, 225, 242); // #CDE1F2 细边框

        // ---- 文字 ----
        public static readonly Color Text       = Color.FromArgb(21, 46, 78);    // 深蓝墨色正文
        public static readonly Color TextOnDark = Color.FromArgb(236, 245, 255); // 深底上的浅蓝白字
        public static readonly Color TextDim    = Color.FromArgb(92, 122, 160); // 行号/次要文字

        // ---- 编辑区与终端 ----
        public static readonly Color Code       = Color.FromArgb(250, 252, 255); // 代码底: 极淡蓝白
        public static readonly Color LineHl     = Color.FromArgb(205, 229, 250); // 当前行高亮 (淡蓝)
        public static readonly Color Terminal   = Color.FromArgb(12, 32, 58);    // 日志底: 深蓝黑
        public static readonly Color TerminalTx = Color.FromArgb(168, 214, 245); // 日志字: 浅蓝

        // ---- 语义色 ----
        public static readonly Color BreakDot   = Color.FromArgb(214, 62, 62);   // 断点红点 (蓝底上仍醒目)
        public static readonly Color PcArrow    = Color.FromArgb(240, 160, 0);  // 程序停留处黄色箭头
        public static readonly Color PcRow      = Color.FromArgb(255, 246, 214); // 停留行淡黄底
        public static readonly Color Ok         = Color.FromArgb(96, 175, 255);  // 成功
        public static readonly Color Warn       = Color.FromArgb(255, 199, 87);  // 警告
        public static readonly Color Err        = Color.FromArgb(255, 130, 130); // 错误

        /// <summary>把一个 Button 涂成蓝色扁平按钮</summary>
        public static void Button(Button b)
        {
            if (b == null) return;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Navy;
            b.FlatAppearance.MouseOverBackColor = Blue;
            b.FlatAppearance.MouseDownBackColor = NavyDeep;
            b.BackColor = Color.FromArgb(38, 86, 144);
            b.ForeColor = Color.White;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
        }

        /// <summary>递归：把面板类容器涂成淡蓝底，Button 涂成蓝色，Label 用深蓝字</summary>
        public static void Paint(Control root)
        {
            if (root == null) return;
            foreach (Control c in root.Controls)
            {
                if (c is Button) { Button((Button)c); }
                else if (c is Label) { c.ForeColor = Text; }
                else if (c is Panel || c is FlowLayoutPanel || c is TableLayoutPanel || c is TabPage)
                {
                    c.BackColor = BluePale;
                    c.ForeColor = Text;
                }
                else if (c is SplitContainer)
                {
                    c.BackColor = BlueMid;
                }
                else if (c is GroupBox)
                {
                    c.BackColor = BluePale;
                    c.ForeColor = Navy;
                }
                else if (c is CheckBox || c is RadioButton)
                {
                    c.BackColor = BluePale;
                    c.ForeColor = Text;
                }
                Paint(c);
            }
        }
    }

    /// <summary>让 ToolStripProfessionalRenderer 交出蓝色: 重写配色表</summary>
    internal sealed class BlueColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin { get { return Skin.Navy; } }
        public override Color MenuStripGradientEnd { get { return Skin.NavyDeep; } }
        public override Color ToolStripGradientBegin { get { return Skin.Navy; } }
        public override Color ToolStripGradientMiddle { get { return Skin.Navy; } }
        public override Color ToolStripGradientEnd { get { return Skin.NavyDeep; } }
        public override Color StatusStripGradientBegin { get { return Skin.NavyDeep; } }
        public override Color StatusStripGradientEnd { get { return Skin.NavyDeep; } }

        public override Color MenuItemSelected { get { return Skin.Blue; } }
        public override Color MenuItemSelectedGradientBegin { get { return Skin.Blue; } }
        public override Color MenuItemSelectedGradientEnd { get { return Skin.Blue; } }
        public override Color MenuItemPressedGradientBegin { get { return Skin.NavyDeep; } }
        public override Color MenuItemPressedGradientEnd { get { return Skin.Navy; } }
        public override Color MenuItemBorder { get { return Skin.Blue; } }

        public override Color ButtonSelectedHighlight { get { return Skin.Blue; } }
        public override Color ButtonSelectedGradientBegin { get { return Skin.Blue; } }
        public override Color ButtonSelectedGradientEnd { get { return Skin.Blue; } }
        public override Color ButtonPressedHighlight { get { return Skin.NavyDeep; } }
        public override Color ButtonPressedGradientBegin { get { return Skin.NavyDeep; } }
        public override Color ButtonPressedGradientEnd { get { return Skin.NavyDeep; } }
        public override Color ButtonCheckedHighlight { get { return Skin.Blue; } }
        public override Color ButtonCheckedGradientBegin { get { return Skin.Blue; } }
        public override Color ButtonCheckedGradientEnd { get { return Skin.Blue; } }

        public override Color ToolStripBorder { get { return Skin.NavyDeep; } }
        public override Color MenuBorder { get { return Skin.NavyDeep; } }
        public override Color SeparatorDark { get { return Skin.BlueMid; } }
        public override Color SeparatorLight { get { return Skin.Navy; } }

        public override Color ToolStripDropDownBackground { get { return Color.FromArgb(247, 251, 255); } }
        public override Color ImageMarginGradientBegin { get { return Color.FromArgb(228, 240, 252); } }
        public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(228, 240, 252); } }
        public override Color ImageMarginGradientEnd { get { return Color.FromArgb(228, 240, 252); } }

        public override Color OverflowButtonGradientBegin { get { return Skin.Navy; } }
        public override Color OverflowButtonGradientEnd { get { return Skin.NavyDeep; } }
        public override Color GripDark { get { return Skin.BlueMid; } }
        public override Color GripLight { get { return Skin.Navy; } }
    }
}
