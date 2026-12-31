using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BdmIde
{
    internal sealed class AppSettings
    {
        public string NasmPath = "";
        public string LastFile = "";
        public string Port = "";
        public int Baud = 9600;
        public int LoadBase = 0x2000;
        public int BytesPerLine = 16;

        private static string IniPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BdmIde");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(IniPath)) return s;
                foreach (string line in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    int k = line.IndexOf('=');
                    if (k <= 0) continue;
                    string key = line.Substring(0, k).Trim();
                    string val = line.Substring(k + 1).Trim();
                    switch (key)
                    {
                        case "NasmPath": s.NasmPath = val; break;
                        case "LastFile": s.LastFile = val; break;
                        case "Port": s.Port = val; break;
                        case "Baud": int.TryParse(val, out s.Baud); break;
                        case "LoadBase": s.LoadBase = ParseHex(val, 0x2000); break;
                        case "BytesPerLine": int.TryParse(val, out s.BytesPerLine); break;
                    }
                }
            }
            catch { }
            if (s.Baud <= 0) s.Baud = 9600;
            if (s.BytesPerLine < 1 || s.BytesPerLine > 32) s.BytesPerLine = 16;
            return s;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("NasmPath=" + NasmPath);
                sb.AppendLine("LastFile=" + LastFile);
                sb.AppendLine("Port=" + Port);
                sb.AppendLine("Baud=" + Baud);
                sb.AppendLine("LoadBase=" + LoadBase.ToString("X4"));
                sb.AppendLine("BytesPerLine=" + BytesPerLine);
                File.WriteAllText(IniPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static int ParseHex(string s, int def)
        {
            int v;
            if (int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v;
            return def;
        }
    }

    public sealed class MainForm : Form
    {
        //--------------------------------------------------------------------
        private readonly AppSettings _cfg;
        private IMonitor _mon;
        private BuildResult _build;
        private string _path = "";
        private bool _dirty;
        private Encoding _enc = Encoding.GetEncoding(936);   // 当前文件编码, 保存时沿用
        private bool _busy;
        private ushort _base;
        private readonly List<int> _breakLines = new List<int>();
        private int _hlLine = -1;
        private Color _hlTint = Skin.LineHl;

        // 控件
        private RichTextBox _edit;
        private LineGutter _gutter;
        private MenuStrip _menu;
        private ToolStrip _tool;
        private ToolStripComboBox _cbPort;
        private ToolStripComboBox _cbBaud;
        private ToolStripTextBox _tbBase;
        private ToolStripButton _btnConnect, _btnBuild, _btnLoad, _btnReset, _btnStep, _btnRun;
        private TabControl _tabs;
        private DataGridView _grid;
        private Label _lblFlags;
        private ComboBox _cbReg;
        private TextBox _tbRegVal;
        private TextBox _tbMemAddr, _tbMemLen, _tbMem;
        private CheckBox _cbAscii;
        private System.Collections.Generic.List<KeyValuePair<ushort, byte[]>> _lastDump;
        private TextBox _tbLog;
        private ListBox _lstBreak;
        private DataGridView _gridVars;
        private Label _lblVarInfo;
        private List<AsmSymbol> _syms;              // 最近一次编译解析出的变量表
        private TabPage _tabStack;                  // 堆栈页 (刷新时要判断它是否可见)
        private TextBox _tbStack, _tbStackWords;    // 堆栈视图文本 / 显示字数
        private Label _lblStackInfo;                // SS:SP 与疑似返回地址
        private RegisterSet _lastRegs;              // 最近一次停机/复位的寄存器快照
        private TabPage _tabCode;                   // 机器码页 (地址 + 机器码 + 源行)
        private DataGridView _gridCode;             // 机器码清单
        private Label _lblCodeInfo;                 // 装载地址 / 条数 / 当前 IP
        private int _codeIpIndex = -1;              // 当前 IP 落在清单的第几行
        private StatusStrip _status;
        private ToolStripStatusLabel _lblState, _lblInfo;
        private SplitContainer _split;

        //--------------------------------------------------------------------
        public MainForm()
        {
            _cfg = AppSettings.Load();
            _base = (ushort)_cfg.LoadBase;

            Text = "BL2000 8088 IDE 调试工作台  v1.7   (NASM + 串口 + BDM 单步/断点 + 堆栈/机器码)";
            Font = new Font("Microsoft YaHei UI", 9F);
            Size = new Size(1200, 780);
            MinimumSize = new Size(940, 620);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildUi();
            LoadCfgToUi();

            Log("BL2000 8088 IDE 已启动。");
            Log("流程: 打开 .asm → 编译(F7) → 连接串口 → 下载(F8) → 单步(F10) / 运行(F5) / 复位(F4)。");
            Log("提示: 未接板子时可在端口里选「(演示模式)」走一遍界面流程。");

            if (_cfg.LastFile.Length > 0 && File.Exists(_cfg.LastFile)) OpenFile(_cfg.LastFile);
        }

        //====================================================================
        // 界面
        //====================================================================
        private void BuildUi()
        {
            _menu = BuildMenu();
            _tool = BuildToolbar();
            _status = BuildStatus();

            _edit = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 11.25F),
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                AcceptsTab = true,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(253, 253, 253)
            };
            _edit.TextChanged += (s, e) => { _dirty = true; _gutter.Invalidate(); UpdateTitle(); };
            _edit.VScroll += (s, e) => _gutter.Invalidate();
            _edit.Resize += (s, e) => _gutter.Invalidate();
            _edit.KeyDown += EditKeyDown;

            _gutter = new LineGutter();
            _gutter.Attach(_edit);
            _gutter.BreakToggle += line => ToggleBreak(line);

            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0), BackColor = Skin.BluePale };
            _gutter.Dock = DockStyle.Left;          // 行号栏贴左侧, 高度自动填满
            _gutter.Width = 54;
            left.Controls.Add(_edit);                // 先加 Dock=Fill 的, 再加 Dock=Left 的, 否则 Fill 会吃掉整块
            left.Controls.Add(_gutter);

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 6,
                BackColor = Skin.Navy
            };
            _split.Panel1.Controls.Add(left);
            _split.Panel2.Controls.Add(BuildTabs());
            _split.SizeChanged += (s, e) =>
            {
                try
                {
                    if (_split.Width > 500)
                        _split.SplitterDistance = Math.Max(380, _split.Width - 460);
                }
                catch { }
            };

            Controls.Add(_split);
            Controls.Add(_tool);
            Controls.Add(_menu);
            Controls.Add(_status);
            MainMenuStrip = _menu;

            ApplySkin();
        }

        private MenuStrip BuildMenu()
        {
            var m = new MenuStrip { Dock = DockStyle.Top };

            var file = new ToolStripMenuItem("文件(&F)");
            file.DropDownItems.Add(Item("新建(&N)", Keys.Control | Keys.N, (s, e) => NewFile()));
            file.DropDownItems.Add(Item("打开(&O)...", Keys.Control | Keys.O, (s, e) => DoOpen()));
            file.DropDownItems.Add(Item("保存(&S)", Keys.Control | Keys.S, (s, e) => SaveFile(false)));
            file.DropDownItems.Add(Item("另存为(&A)...", Keys.None, (s, e) => SaveFile(true)));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item("打开文件路径", Keys.Control | Keys.Shift | Keys.E, (s, e) => RevealFilePath()));
            file.DropDownItems.Add(Item("复制文件路径", Keys.Control | Keys.Shift | Keys.C, (s, e) => CopyFilePath()));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item("退出(&X)", Keys.None, (s, e) => Close()));

            var build = new ToolStripMenuItem("编译(&B)");
            build.DropDownItems.Add(Item("编译 NASM(&C)    F7", Keys.None, (s, e) => DoBuild()));
            build.DropDownItems.Add(Item("串口下载(&D)     F8", Keys.None, (s, e) => DoDownload()));
            build.DropDownItems.Add(new ToolStripSeparator());
            build.DropDownItems.Add(Item("选择 nasm.exe...", Keys.None, (s, e) => PickNasm()));
            build.DropDownItems.Add(Item("设置装载地址...", Keys.None, (s, e) => PickBase()));
            build.DropDownItems.Add(Item("每行数据字节数...", Keys.None, (s, e) => PickLineWidth()));

            var dbg = new ToolStripMenuItem("调试(&D)");
            dbg.DropDownItems.Add(Item("复位到起点    F4", Keys.None, (s, e) => DoReset()));
            dbg.DropDownItems.Add(Item("连接 / 断开", Keys.None, (s, e) => DoConnect()));
            dbg.DropDownItems.Add(Item("读全部寄存器    F2", Keys.None, (s, e) => DoReadRegs()));
            dbg.DropDownItems.Add(Item("刷新变量值      F6", Keys.None, (s, e) => DoRefreshVars()));
            dbg.DropDownItems.Add(Item("堆栈观察        F3", Keys.None, (s, e) => { _tabs.SelectedTab = _tabStack; DoReadStack(); }));
            dbg.DropDownItems.Add(Item("机器码窗口      F11", Keys.None, (s, e) => { _tabs.SelectedTab = _tabCode; FillCode(); MarkIpCode(); }));
            dbg.DropDownItems.Add(new ToolStripSeparator());
            dbg.DropDownItems.Add(Item("单步 T          F10", Keys.None, (s, e) => DoStep("T")));
            dbg.DropDownItems.Add(Item("越过 CALL/INT P", Keys.None, (s, e) => DoStep("P")));
            dbg.DropDownItems.Add(Item("运行 G          F5", Keys.None, (s, e) => DoRun()));
            dbg.DropDownItems.Add(new ToolStripSeparator());
            dbg.DropDownItems.Add(Item("切换断点        F9", Keys.None, (s, e) => ToggleBreakCur()));
            dbg.DropDownItems.Add(Item("清空全部断点", Keys.None, (s, e) => ClearBreaks()));
            dbg.DropDownItems.Add(Item("如何停止运行?", Keys.None, (s, e) => ShowStopHelp()));

            var help = new ToolStripMenuItem("帮助(&H)");
            help.DropDownItems.Add(Item("BDM 命令速查", Keys.None, (s, e) => ShowCommands()));
            help.DropDownItems.Add(Item("关于", Keys.None, (s, e) => ShowAbout()));

            m.Items.Add(file);
            m.Items.Add(build);
            m.Items.Add(dbg);
            m.Items.Add(help);
            return m;
        }

        private static ToolStripMenuItem Item(string text, Keys keys, EventHandler h)
        {
            var it = new ToolStripMenuItem(text);
            if (keys != Keys.None) it.ShortcutKeys = keys;
            it.Click += h;
            return it;
        }

        private ToolStrip BuildToolbar()
        {
            var t = new ToolStrip
            {
                Dock = DockStyle.Top,
                GripStyle = ToolStripGripStyle.Hidden,
                ImageScalingSize = new Size(16, 16),
                Padding = new Padding(4, 2, 4, 2)
            };

            t.Items.Add(new ToolStripLabel("端口"));
            _cbPort = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            t.Items.Add(_cbPort);

            var refresh = new ToolStripButton("↻") { ToolTipText = "刷新串口列表" };
            refresh.Click += (s, e) => RefreshPorts();
            t.Items.Add(refresh);

            _btnConnect = new ToolStripButton("连接") { ToolTipText = "连接/断开监控程序串口" };
            _btnConnect.Click += (s, e) => DoConnect();
            t.Items.Add(_btnConnect);

            t.Items.Add(new ToolStripLabel("波特"));
            _cbBaud = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 70, Text = "9600" };
            _cbBaud.Items.AddRange(new object[] { "9600", "19200", "38400" });
            t.Items.Add(_cbBaud);

            t.Items.Add(new ToolStripLabel("装载@"));
            _tbBase = new ToolStripTextBox { Width = 60, Text = "2000" };
            t.Items.Add(_tbBase);

            t.Items.Add(new ToolStripSeparator());

            _btnBuild = new ToolStripButton("编译 F7") { ToolTipText = "调用 NASM 汇编当前文件" };
            _btnBuild.Click += (s, e) => DoBuild();
            t.Items.Add(_btnBuild);

            _btnLoad = new ToolStripButton("下载 F8") { ToolTipText = "用 L 命令把 .bin 以 Intel HEX 送进板子" };
            _btnLoad.Click += (s, e) => DoDownload();
            t.Items.Add(_btnLoad);

            t.Items.Add(new ToolStripSeparator());

            _btnReset = new ToolStripButton("复位 F4")
            { ToolTipText = "CS:IP 及全部寄存器恢复上电缺省, 程序回到起点(不重新下载)" };
            _btnReset.Click += (s, e) => DoReset();
            t.Items.Add(_btnReset);

            _btnStep = new ToolStripButton("单步 F10") { ToolTipText = "发 T 命令, 执行一条指令" };
            _btnStep.Click += (s, e) => DoStep("T");
            t.Items.Add(_btnStep);

            _btnRun = new ToolStripButton("运行 F5") { ToolTipText = "发 G 命令, 带上当前断点" };
            _btnRun.Click += (s, e) => DoRun();
            t.Items.Add(_btnRun);

            return t;
        }

        private StatusStrip BuildStatus()
        {
            _lblState = new ToolStripStatusLabel("未连接") { BorderSides = ToolStripStatusLabelBorderSides.Right };
            _lblInfo = new ToolStripStatusLabel("就绪") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            var s = new StatusStrip { Dock = DockStyle.Bottom };
            s.Items.Add(_lblState);
            s.Items.Add(_lblInfo);
            return s;
        }

        private Control BuildTabs()
        {
            _tabs = new TabControl { Dock = DockStyle.Fill };

            // --- 寄存器 ---
            var tabReg = new TabPage("寄存器");
            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 10.5F),
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "寄存器", FillWeight = 40 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "值", FillWeight = 60 });
            foreach (string n in RegisterSet.Names) _grid.Rows.Add(n, "----");
            _grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) PickRegValue(e.RowIndex); };

            var regBottom = new Panel { Dock = DockStyle.Bottom, Height = 96, Padding = new Padding(6) };
            _lblFlags = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = "FLAGS = ----",
                Font = new Font("Consolas", 10F)
            };
            var regRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            regRow.Controls.Add(new Label { Text = "寄存器", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            _cbReg = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 66 };
            _cbReg.Items.AddRange(RegisterSet.Names);
            _cbReg.SelectedIndex = 0;
            regRow.Controls.Add(_cbReg);
            regRow.Controls.Add(new Label { Text = "值(HEX)", AutoSize = true, Margin = new Padding(10, 6, 4, 0) });
            _tbRegVal = new TextBox { Width = 60, Font = new Font("Consolas", 10F), MaxLength = 4 };
            regRow.Controls.Add(_tbRegVal);
            var btnWrite = new Button { Text = "写入", Width = 58, Height = 26, Margin = new Padding(6, 2, 0, 0) };
            btnWrite.Click += (s, e) => DoWriteReg();
            regRow.Controls.Add(btnWrite);
            var btnRead = new Button { Text = "读回", Width = 58, Height = 26, Margin = new Padding(6, 2, 0, 0) };
            btnRead.Click += (s, e) => DoReadRegs();
            regRow.Controls.Add(btnRead);

            regBottom.Controls.Add(regRow);
            regBottom.Controls.Add(_lblFlags);

            tabReg.Controls.Add(_grid);
            tabReg.Controls.Add(regBottom);

            // --- 堆栈 (SS:SP 起的一段, 按小端取字) ---
            var tabStack = new TabPage("堆栈");
            var stkTop = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(6, 4, 6, 0) };
            var sflow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28, WrapContents = false };
            var btnStk = new Button { Text = "刷新 F3", Width = 84, Height = 24, Margin = new Padding(0, 3, 0, 0) };
            btnStk.Click += (s, e) => DoReadStack();
            sflow.Controls.Add(btnStk);
            sflow.Controls.Add(new Label { Text = "字数", AutoSize = true, Margin = new Padding(8, 7, 3, 0) });
            _tbStackWords = new TextBox { Width = 48, Text = "32", Font = new Font("Consolas", 10F), MaxLength = 4 };
            _tbStackWords.Margin = new Padding(0, 3, 0, 0);
            sflow.Controls.Add(_tbStackWords);
            _lblStackInfo = new Label
            {
                Text = "点「刷新 F3」从 SS:SP 读一段栈, 首行带 > 的是栈顶(SP)",
                Dock = DockStyle.Fill,
                Height = 32,
                TextAlign = ContentAlignment.TopLeft,
                Font = new Font("Consolas", 9F),
                ForeColor = Skin.TextDim
            };
            stkTop.Controls.Add(_lblStackInfo);
            stkTop.Controls.Add(sflow);

            _tbStack = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9.75F),
                BackColor = Color.White
            };
            tabStack.Controls.Add(_tbStack);
            tabStack.Controls.Add(stkTop);
            _tabStack = tabStack;

            // --- 变量 (源码里的 db/dw/dd/times/resb 定义) ---
            var tabVar = new TabPage("变量");
            var varTop = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6, 4, 6, 0) };
            var vflow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            var btnVarRead = new Button { Text = "刷新值 F6", Width = 92, Height = 25, Margin = new Padding(0, 3, 0, 0) };
            btnVarRead.Click += (s, e) => DoRefreshVars();
            vflow.Controls.Add(btnVarRead);
            _lblVarInfo = new Label
            {
                Text = "先编译(F7)才会列出变量",
                AutoSize = true,
                Margin = new Padding(10, 8, 0, 0),
                ForeColor = Skin.TextDim
            };
            vflow.Controls.Add(_lblVarInfo);
            varTop.Controls.Add(vflow);

            _gridVars = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 10.5F),
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false
            };
            _gridVars.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "变量", FillWeight = 100 });
            _gridVars.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "地址", FillWeight = 54 });
            _gridVars.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "字节", FillWeight = 40 });
            _gridVars.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "定义", FillWeight = 55 });
            _gridVars.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "当前值", FillWeight = 170 });
            _gridVars.CellDoubleClick += (s, e) => GotoVar(e.RowIndex);

            tabVar.Controls.Add(_gridVars);
            tabVar.Controls.Add(varTop);

            // --- 机器码 (地址 + 机器码 + 源行 + 指令) ---
            _tabCode = new TabPage("机器码");
            var codeTop = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6, 4, 6, 0) };
            var cflow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            var btnCodeRe = new Button { Text = "刷新 F11", Width = 84, Height = 25, Margin = new Padding(0, 3, 0, 0) };
            btnCodeRe.Click += (s, e) => { FillCode(); MarkIpCode(); };
            cflow.Controls.Add(btnCodeRe);
            var btnCodeIp = new Button { Text = "定位 IP", Width = 72, Height = 25, Margin = new Padding(6, 3, 0, 0) };
            btnCodeIp.Click += (s, e) => MarkIpCode();
            cflow.Controls.Add(btnCodeIp);
            _lblCodeInfo = new Label
            {
                Text = "先编译(F7): 这里列出每条指令的内存地址与机器码",
                AutoSize = true,
                Margin = new Padding(10, 8, 0, 0),
                ForeColor = Skin.TextDim
            };
            cflow.Controls.Add(_lblCodeInfo);
            codeTop.Controls.Add(cflow);

            _gridCode = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 10.5F),
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = false,
                ShowCellToolTips = true
            };
            _gridCode.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "地址", FillWeight = 52, SortMode = DataGridViewColumnSortMode.NotSortable });
            _gridCode.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "机器码", FillWeight = 105, SortMode = DataGridViewColumnSortMode.NotSortable });
            _gridCode.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "行", FillWeight = 34, SortMode = DataGridViewColumnSortMode.NotSortable });
            _gridCode.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "指令", FillWeight = 160, SortMode = DataGridViewColumnSortMode.NotSortable });
            _gridCode.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) GotoCodeLine(e.RowIndex); };
            _tabCode.Controls.Add(_gridCode);
            _tabCode.Controls.Add(codeTop);

            // --- 内存 ---
            var tabMem = new TabPage("内存");
            var memTop = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(6, 4, 6, 0) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            flow.Controls.Add(new Label { Text = "地址", AutoSize = true, Margin = new Padding(0, 7, 3, 0) });
            _tbMemAddr = new TextBox { Width = 66, Text = "2000", Font = new Font("Consolas", 10F) };
            flow.Controls.Add(_tbMemAddr);
            flow.Controls.Add(new Label { Text = "长度", AutoSize = true, Margin = new Padding(8, 7, 3, 0) });
            _tbMemLen = new TextBox { Width = 54, Text = "80", Font = new Font("Consolas", 10F) };
            flow.Controls.Add(_tbMemLen);
            var btnMem = new Button { Text = "读取 D", Width = 76, Height = 24, Margin = new Padding(8, 3, 0, 0) };
            btnMem.Click += (s, e) => DoReadMem();
            flow.Controls.Add(btnMem);
            _cbAscii = new CheckBox
            {
                Text = "ASCII",
                AutoSize = true,
                Margin = new Padding(10, 6, 0, 0),
                Checked = false
            };
            _cbAscii.CheckedChanged += (s, e) => RepaintDump();
            flow.Controls.Add(_cbAscii);
            memTop.Controls.Add(flow);

            _tbMem = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 10.5F),
                BackColor = Color.White
            };
            tabMem.Controls.Add(_tbMem);
            tabMem.Controls.Add(memTop);

            // --- 断点 ---
            var tabBrk = new TabPage("断点");
            _lstBreak = new ListBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 10.5F) };
            _lstBreak.DoubleClick += (s, e) => { if (_lstBreak.SelectedIndex >= 0) { GotoLine(_breakLines[_lstBreak.SelectedIndex], true); } };
            var brkBottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6) };
            var bDel = new Button { Text = "删除选中", Width = 84, Height = 28, Dock = DockStyle.Left };
            bDel.Click += (s, e) =>
            {
                if (_lstBreak.SelectedIndex < 0) return;
                _breakLines.RemoveAt(_lstBreak.SelectedIndex);
                RefreshBreakList();
            };
            var bClr = new Button { Text = "清空", Width = 64, Height = 28, Dock = DockStyle.Left, Margin = new Padding(6) };
            bClr.Click += (s, e) => ClearBreaks();
            brkBottom.Controls.Add(bClr);
            brkBottom.Controls.Add(bDel);
            tabBrk.Controls.Add(_lstBreak);
            tabBrk.Controls.Add(brkBottom);

            // --- 日志 ---
            var tabLog = new TabPage("日志");
            _tbLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false,
                Font = new Font("Consolas", 9.75F),
                BackColor = Color.FromArgb(250, 250, 250)
            };
            var logBottom = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(6) };
            var bLogClr = new Button { Text = "清空日志", Width = 84, Height = 28, Dock = DockStyle.Left };
            bLogClr.Click += (s, e) => _tbLog.Clear();
            var bCopy = new Button { Text = "复制全部", Width = 84, Height = 28, Dock = DockStyle.Left };
            bCopy.Click += (s, e) => { try { Clipboard.SetText(_tbLog.Text); } catch { } };
            logBottom.Controls.Add(bCopy);
            logBottom.Controls.Add(bLogClr);
            tabLog.Controls.Add(_tbLog);
            tabLog.Controls.Add(logBottom);

            _tabs.TabPages.Add(tabReg);
            _tabs.TabPages.Add(tabStack);
            _tabs.TabPages.Add(tabVar);
            _tabs.TabPages.Add(_tabCode);
            _tabs.TabPages.Add(tabMem);
            _tabs.TabPages.Add(tabBrk);
            _tabs.TabPages.Add(tabLog);

            // 第一次切到堆栈页, 已连接且还没有内容时自动读一次
            _tabs.SelectedIndexChanged += (s, e) =>
            {
                if (_tabs.SelectedTab == _tabStack && _tbStack.TextLength == 0
                    && _mon != null && _mon.IsOpen && !_busy) DoReadStack();
                // 切到机器码页: 有编译结果而清单还是空的, 就地填一次
                if (_tabs.SelectedTab == _tabCode && _gridCode != null && _gridCode.Rows.Count == 0)
                { FillCode(); MarkIpCode(); }
            };
            return _tabs;
        }

        //====================================================================
        // 蓝色调皮肤
        //====================================================================
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyBlueTitleBar();
        }

        /// <summary>让系统标题栏也变深蓝 (Win11 支持; 老系统调用失败无副作用)</summary>
        private void ApplyBlueTitleBar()
        {
            try
            {
                int caption = Skin.Navy.R | (Skin.Navy.G << 8) | (Skin.Navy.B << 16);  // COLORREF 是 BGR
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);   // DWMWA_CAPTION_COLOR
                int white = 0x00FFFFFF;
                DwmSetWindowAttribute(Handle, 36, ref white, 4);     // DWMWA_TEXT_COLOR
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);      // DWMWA_USE_IMMERSIVE_DARK_MODE
            }
            catch { }
        }

        private void ApplySkin()
        {
            // ---- 窗体 ----
            BackColor = Skin.BluePale;
            ForeColor = Skin.Text;

            // ---- 菜单栏 / 工具栏 / 状态栏：换蓝色渲染器 ----
            var r = new ToolStripProfessionalRenderer(new BlueColorTable());
            r.RoundedEdges = false;

            _menu.Renderer = r;
            _menu.BackColor = Skin.Navy;
            _menu.ForeColor = Skin.TextOnDark;
            _menu.Font = new Font("Microsoft YaHei UI", 9.5F);
            foreach (ToolStripItem it in _menu.Items)
            {
                it.ForeColor = Skin.TextOnDark;
                var mi = it as ToolStripMenuItem;
                if (mi != null) StyleDropDown(mi);
            }

            _tool.Renderer = r;
            _tool.BackColor = Skin.Navy;
            _tool.ForeColor = Skin.TextOnDark;
            foreach (ToolStripItem it in _tool.Items)
            {
                if (it is ToolStripSeparator) continue;
                it.ForeColor = Skin.TextOnDark;
                var b = it as ToolStripButton;
                if (b != null) b.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            }

            _status.Renderer = r;
            _status.BackColor = Skin.NavyDeep;
            _status.ForeColor = Skin.TextOnDark;
            _status.SizingGrip = false;
            _lblState.ForeColor = Skin.TextOnDark;
            _lblInfo.ForeColor = Skin.TextOnDark;
            _lblState.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);

            // 工具栏里的输入框 / 下拉框
            _cbPort.ComboBox.FlatStyle = FlatStyle.Flat;
            _cbPort.ComboBox.BackColor = Color.White;
            _cbPort.ComboBox.ForeColor = Skin.Text;
            _cbBaud.ComboBox.FlatStyle = FlatStyle.Flat;
            _cbBaud.ComboBox.BackColor = Color.White;
            _cbBaud.ComboBox.ForeColor = Skin.Text;
            _tbBase.BackColor = Color.White;
            _tbBase.ForeColor = Skin.Text;

            // ---- 代码编辑区 ----
            _edit.BackColor = Skin.Code;
            _edit.ForeColor = Skin.Text;
            _edit.BorderStyle = BorderStyle.None;

            // ---- 右侧页签：自绘蓝色标签 ----
            _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.ItemSize = new Size(78, 26);
            _tabs.Appearance = TabAppearance.Normal;
            _tabs.DrawItem -= TabsDrawItem;
            _tabs.DrawItem += TabsDrawItem;
            foreach (TabPage p in _tabs.TabPages)
            {
                p.BackColor = Skin.BluePale;
                p.ForeColor = Skin.Text;
            }

            // ---- 寄存器表 ----
            _grid.BackgroundColor = Skin.BluePale;
            _grid.GridColor = Skin.BlueEdge;
            _grid.EnableHeadersVisualStyles = false;      // 不关掉这行表头会退回系统灰
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Skin.Navy;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Skin.TextOnDark;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Skin.Navy;
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Skin.TextOnDark;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 0, 2);
            _grid.ColumnHeadersHeight = 26;
            _grid.DefaultCellStyle.BackColor = Skin.Code;
            _grid.DefaultCellStyle.ForeColor = Skin.Text;
            _grid.DefaultCellStyle.SelectionBackColor = Skin.Blue;
            _grid.DefaultCellStyle.SelectionForeColor = Color.White;
            _grid.AlternatingRowsDefaultCellStyle.BackColor = Skin.BluePale;
            _grid.AlternatingRowsDefaultCellStyle.ForeColor = Skin.Text;
            _grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = Skin.Blue;
            _grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;
            _grid.RowHeadersDefaultCellStyle.BackColor = Skin.BluePale;

            // ---- 变量表 / 机器码表: 与寄存器表同一套皮肤 ----
            StyleGrid(_gridVars);
            StyleGrid(_gridCode);

            _lblFlags.ForeColor = Skin.Navy;
            _lblFlags.Font = new Font("Consolas", 10F, FontStyle.Bold);

            // ---- 内存窗 / 日志窗 / 断点列表 ----
            _tbMem.BackColor = Skin.Code;
            _tbMem.ForeColor = Skin.Text;
            _tbMem.WordWrap = false;                      // 只横向滚动, 绝不折行, 一行就是 16 字节
            _tbMem.Font = new Font("Consolas", 9.75F);    // 73 字符/行放得下, 不会被控件宽度挤断
            _tbLog.BackColor = Skin.Terminal;             // 日志做成深蓝终端
            _tbLog.ForeColor = Skin.TerminalTx;
            _tbStack.BackColor = Skin.Code;               // 堆栈窗与内存窗同底色
            _tbStack.ForeColor = Skin.Text;
            _tbStack.WordWrap = false;
            _tbStack.Font = new Font("Consolas", 9.75F);
            _lstBreak.BackColor = Skin.Code;
            _lstBreak.ForeColor = Skin.Text;
            _gridCode.BackgroundColor = Skin.Code;          // 机器码清单: 与寄存器表同底色
            
            // ---- 其余面板 / 标签 / 按钮 ----
            Skin.Paint(this);
            _lblFlags.ForeColor = Skin.Navy;              // Paint 会覆盖 Label, 这里再钉一次
            _gutter.BackColor = Skin.BluePale;
        }

        /// <summary>给 DataGridView 套上蓝色表头 / 白底隔行色</summary>
        private static void StyleGrid(DataGridView g)
        {
            if (g == null) return;
            g.BackgroundColor = Skin.BluePale;
            g.GridColor = Skin.BlueEdge;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Skin.Navy;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Skin.TextOnDark;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Skin.Navy;
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Skin.TextOnDark;
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 0, 2);
            g.ColumnHeadersHeight = 26;
            g.DefaultCellStyle.BackColor = Skin.Code;
            g.DefaultCellStyle.ForeColor = Skin.Text;
            g.DefaultCellStyle.SelectionBackColor = Skin.Blue;
            g.DefaultCellStyle.SelectionForeColor = Color.White;
            g.AlternatingRowsDefaultCellStyle.BackColor = Skin.BluePale;
            g.AlternatingRowsDefaultCellStyle.ForeColor = Skin.Text;
            g.AlternatingRowsDefaultCellStyle.SelectionBackColor = Skin.Blue;
            g.AlternatingRowsDefaultCellStyle.SelectionForeColor = Color.White;
            g.RowHeadersDefaultCellStyle.BackColor = Skin.BluePale;
        }

        /// <summary>下拉菜单里的每一项用深蓝字 (它们坐在浅底上), 分隔线跟着调</summary>
        private static void StyleDropDown(ToolStripMenuItem mi)
        {
            foreach (ToolStripItem it in mi.DropDownItems)
            {
                it.ForeColor = Skin.Text;
                var sub = it as ToolStripMenuItem;
                if (sub != null) StyleDropDown(sub);
            }
            mi.DropDown.BackColor = Color.FromArgb(247, 251, 255);
        }

        /// <summary>自绘页签: 选中的深蓝底白字, 未选中的淡蓝底深蓝字</summary>
        private void TabsDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _tabs.TabPages.Count) return;
            Rectangle b = e.Bounds;
            bool sel = (e.Index == _tabs.SelectedIndex);

            using (var br = new SolidBrush(sel ? Skin.Navy : Skin.BlueLight))
                e.Graphics.FillRectangle(br, b);

            using (var pen = new Pen(Skin.NavyDeep))
                e.Graphics.DrawRectangle(pen, b.Left, b.Top, b.Width - 1, b.Height - 1);

            if (sel)
            {
                using (var br2 = new SolidBrush(Skin.Blue))
                    e.Graphics.FillRectangle(br2, b.Left + 1, b.Top + 1, b.Width - 2, 3);
            }

            TextRenderer.DrawText(e.Graphics, _tabs.TabPages[e.Index].Text, _tabs.Font, b,
                sel ? Skin.TextOnDark : Skin.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        //====================================================================
        // 配置与端口
        //====================================================================
        private void LoadCfgToUi()
        {
            RefreshPorts();
            _cbBaud.Text = _cfg.Baud.ToString(CultureInfo.InvariantCulture);
            _tbBase.Text = _base.ToString("X4");
            _tbBase.Leave += (s, e) =>
            {
                _base = (ushort)AppSettings.ParseHex(_tbBase.Text.Trim(), _base);
                _tbBase.Text = _base.ToString("X4");
                RefreshVarGrid();
            };
        }

        private void RefreshPorts()
        {
            string keep = _cbPort.SelectedItem as string;
            _cbPort.Items.Clear();
            _cbPort.Items.Add("(演示模式)");
            foreach (string p in SerialPort.GetPortNames())
                _cbPort.Items.Add(p);
            if (keep != null && _cbPort.Items.Contains(keep)) _cbPort.SelectedItem = keep;
            else if (_cfg.Port.Length > 0 && _cbPort.Items.Contains(_cfg.Port)) _cbPort.SelectedItem = _cfg.Port;
            else _cbPort.SelectedIndex = _cbPort.Items.Count > 1 ? 1 : 0;
        }

        //====================================================================
        // 文件
        //====================================================================
        private void NewFile()
        {
            if (!ConfirmDiscard()) return;
            _edit.Clear();
            _path = ""; _dirty = false; _build = null;
            _syms = null;
            _enc = Encoding.GetEncoding(936);
            _breakLines.Clear(); RefreshBreakList();
            _gutter.SetPc(-1);
            RefreshVarGrid();
            HighlightLine(-1);
            UpdateTitle();
        }

        private void DoOpen()
        {
            if (!ConfirmDiscard()) return;
            using (var d = new OpenFileDialog
            {
                Filter = "汇编源文件 (*.asm)|*.asm|所有文件 (*.*)|*.*",
                Title = "打开汇编源文件"
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                OpenFile(d.FileName);
            }
        }

        private void OpenFile(string path)
        {
            try
            {
                _enc = DetectEncoding(path);
                _edit.Text = File.ReadAllText(path, _enc);
                _path = path;
                _dirty = false;
                _cfg.LastFile = path;
                _build = null;
                _syms = null;
                HighlightLine(-1);
                UpdateTitle();
                Log("已打开 " + path);
                _gutter.SetBreaks(_breakLines);
                _gutter.SetPc(-1);
                RefreshVarGrid();
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static Encoding DetectEncoding(string path)
        {
            return TextEnc.Auto(path);      // 探测逻辑放在 Build\TextEnc.cs, 编译层与界面层共用
        }

        private bool SaveFile(bool asNew)
        {
            if (asNew || _path.Length == 0)
            {
                using (var d = new SaveFileDialog
                {
                    Filter = "汇编源文件 (*.asm)|*.asm|所有文件 (*.*)|*.*",
                    FileName = _path.Length > 0 ? Path.GetFileName(_path) : "main.asm"
                })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return false;
                    _path = d.FileName;
                }
            }
            try
            {
                File.WriteAllText(_path, _edit.Text, _enc);   // 沿用打开时的编码, 不擅自转码
                _dirty = false;
                UpdateTitle();
                Log("已保存 " + _path);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        //---------------------------------------------------------------
        // 文件菜单: 打开文件路径(资源管理器定位) / 复制文件路径
        //---------------------------------------------------------------
        private void RevealFilePath()
        {
            if (_path.Length == 0 || !File.Exists(_path))
            {
                MessageBox.Show("当前文件还没有保存到磁盘。\r\n先「保存」(Ctrl+S), 再打开文件路径。",
                    "打开文件路径", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                // /select 只定位并选中, 不启动文件本身; 路径带空格时用引号包住
                Process.Start("explorer.exe", "/select,\"" + _path + "\"");
                _lblInfo.Text = "已定位: " + Path.GetFileName(_path);
                Log("[文件] 资源管理器定位 " + _path);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开资源管理器: " + ex.Message, "打开文件路径",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CopyFilePath()
        {
            if (_path.Length == 0)
            {
                MessageBox.Show("当前文件还没有保存到磁盘, 没有路径可复制。\r\n先「保存」(Ctrl+S) 再试。",
                    "复制文件路径", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                Clipboard.SetText(_path);
                _lblInfo.Text = "已复制路径";
                Log("[文件] 已复制路径 " + _path);
            }
            catch (Exception ex)
            {
                // 不弹窗打断: 剪贴板被别的程序占用时, 重试一次并只提示状态栏
                try
                {
                    Clipboard.Clear();
                    Clipboard.SetText(_path);
                    _lblInfo.Text = "已复制路径(重试成功)";
                    Log("[文件] 已复制路径(第二次尝试) " + _path);
                }
                catch (Exception ex2)
                {
                    _lblInfo.Text = "复制路径失败: 剪贴板被占用";
                    Log("[文件] 复制路径失败: " + ex.Message + " / " + ex2.Message);
                }
            }
        }

        private bool ConfirmDiscard()
        {
            if (!_dirty) return true;
            var r = MessageBox.Show("当前文件有改动, 是否保存?", "BL2000 IDE",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return SaveFile(false);
            return true;
        }

        private void UpdateTitle()
        {
            string name = _path.Length > 0 ? Path.GetFileName(_path) : "(未命名)";
            Text = string.Format("BL2000 8088 IDE 调试工作台  v1.7  -  {0}{1}",
                name, _dirty ? " *" : "");
        }

        //====================================================================
        // 编译 / 下载
        //====================================================================
        private void PickNasm()
        {
            using (var d = new OpenFileDialog { Filter = "nasm.exe|nasm.exe|可执行文件 (*.exe)|*.exe" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _cfg.NasmPath = d.FileName;
                _cfg.Save();
                Log("NASM 路径 = " + _cfg.NasmPath);
            }
        }

        private void PickBase()
        {
            string s = Prompt("装载地址(HEX, 缺省 2000):", _base.ToString("X4"));
            if (s == null) return;
            int v = AppSettings.ParseHex(s.Trim(), -1);
            if (v < 0 || v > 0xFFFF) { MessageBox.Show("地址必须是 0000-FFFF。"); return; }
            _base = (ushort)v;
            _tbBase.Text = _base.ToString("X4");
            RefreshVarGrid();
        }

        private void PickLineWidth()
        {
            string s = Prompt("每行数据字节数(1-32, 缺省 16, 越大越快但行越长):",
                _cfg.BytesPerLine.ToString(CultureInfo.InvariantCulture));
            if (s == null) return;
            int v;
            if (!int.TryParse(s.Trim(), out v) || v < 1 || v > 32) { MessageBox.Show("必须是 1-32。"); return; }
            _cfg.BytesPerLine = v;
            _cfg.Save();
            Log("HEX 每行 " + v + " 字节(行长 " + (v * 2 + 11) + " 字符, 上限 60)。");
        }

        private void DoBuild()
        {
            if (_path.Length == 0)
            {
                if (!SaveFile(false)) return;
            }
            else if (_dirty)
            {
                SaveFile(false);
            }

            string src = _path;
            string nasm = NasmBuilder.FindNasm(_cfg.NasmPath, Path.GetDirectoryName(src));
            ushort b = _base;

            RunIo<BuildResult>("编译", () => NasmBuilder.Build(nasm, src, b), r =>
            {
                _build = r;
                Log("----------------------------------------------");
                Log("$ " + r.CommandLine);
                if (r.Message.Trim().Length > 0) Log(r.Message.TrimEnd());

                if (!r.Ok)
                {
                    Log("[编译失败] " + r.ElapsedMs + " ms");
                    if (r.FirstErrorLine > 0) GotoLine(r.FirstErrorLine, true);
                    _lblInfo.Text = "编译失败";
                    return;
                }

                Log(string.Format("[编译成功] {0} 字节, 装载 {1:X4}-{2:X4}, {3} 条源指令有地址, {4} ms",
                    r.Binary.Length, _base, _base + r.Binary.Length - 1, r.Map.Count, r.ElapsedMs));
                _lblInfo.Text = string.Format("编译成功: {0} 字节", r.Binary.Length);
                RefreshBreakList();

                // 从源码 + lst 地址表解析数据变量(名字 / 地址 / 字节数)
                _syms = AsmSymbols.Parse(src, r.Map, DetectEncoding(src));
                RefreshVarGrid();

                // 机器码页: 地址 / 机器码 / 源行
                FillCode();
                MarkIpCode();
            }, ex =>
            {
                Log("[编译异常] " + ex.Message);
            });
        }

        private void DoDownload()
        {
            if (_build == null || !_build.Ok || _build.Binary.Length == 0)
            {
                MessageBox.Show("请先成功编译一次。", "下载", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!EnsureMonitor()) return;

            var lines = IntelHex.ToLines(_build.Binary, _base, _cfg.BytesPerLine);
            byte[] bin = _build.Binary;
            int totalBytes = bin.Length;
            ushort loadBase = _base;

            RunIo<string>("下载",
                () =>
                {
                    string all = _mon.LoadHex(lines, 1, (i, n) => Ui(() =>
                        _lblInfo.Text = string.Format("下载 {0}/{1} 行", i, n)));

                    string err = MonitorText.DetectError(all);
                    if (err != null)
                        throw new System.IO.IOException("下载失败: " + err +
                            "\r\n完整往返记录已存到 %APPDATA%\\BdmIde\\last-download.log");

                    // ---- 回读校验: 用 D 命令把刚写进去的内容读回来逐字节比对 ----
                    string cmd = string.Format("D {0:X4} {1:X4}", loadBase, totalBytes);
                    string dump = _mon.Execute(cmd, 8000);
                    var items = MonitorText.ParseDump(dump);
                    if (items.Count == 0)
                        throw new System.IO.IOException("回读校验失败: D 命令没有返回可解析的内存行。\r\n" + dump);

                    int compared = 0;
                    foreach (var kv in items)
                    {
                        int off = kv.Key - loadBase;
                        if (off < 0) continue;
                        byte[] got = kv.Value;
                        for (int k = 0; k < got.Length && off + k < totalBytes; k++)
                        {
                            if (got[k] != bin[off + k])
                                throw new System.IO.IOException(string.Format(
                                    "回读校验失败: 地址 {0:X4} 板上是 {1:X2}, 应该是 {2:X2}",
                                    loadBase + off + k, got[k], bin[off + k]));
                            compared++;
                        }
                    }
                    if (compared == 0)
                        throw new System.IO.IOException("回读校验失败: 读回的地址段与装载地址不重叠。\r\n" + dump);

                    string range = MonitorText.ParseLoadedRange(all);
                    return string.Format("[下载完成] {0} 字节 / {1} 行 HEX{2}; 回读校验通过 {3} 字节",
                        totalBytes, lines.Length, range != null ? ", 地址范围 " + range : "", compared);
                },
                msg =>
                {
                    Log(msg);
                    _lblInfo.Text = "下载完成 + 校验通过";
                },
                ex =>
                {
                    Log("[下载异常] " + ex.Message);
                    _lblInfo.Text = "下载失败";
                });
        }

        //====================================================================
        // 连接
        //====================================================================
        private void DoConnect()
        {
            if (_busy) return;
            if (_mon != null && _mon.IsOpen) { Disconnect(); return; }

            string port = _cbPort.SelectedItem as string;
            if (string.IsNullOrEmpty(port)) { MessageBox.Show("请先选择串口。"); return; }

            if (port == "(演示模式)")
            {
                _mon = new MockMonitor();
                _mon.Open("", 0);
                _btnConnect.Text = "断开";
                _lblState.Text = "演示模式(不接板子)";
                Log("[演示模式] 应答文本与真实 BDM 一致, 但指令执行是模拟的。");
                return;
            }

            int baud = 9600;
            int.TryParse(_cbBaud.Text, out baud);
            if (baud <= 0) baud = 9600;

            var m = new SerialMonitor();
            RunIo<string>("连接", () =>
            {
                m.Open(port, baud);
                m.Sync(2500);
                return "已连接 " + m.Name;
            }, s =>
            {
                _mon = m;
                _btnConnect.Text = "断开";
                _lblState.Text = m.Name;
                _cfg.Port = port; _cfg.Baud = baud; _cfg.Save();
                Log(s);
            }, ex =>
            {
                try { m.Dispose(); } catch { }
                _lblState.Text = "未连接";
                Log("[连接失败] " + ex.Message);
            });
        }

        private void Disconnect()
        {
            try { if (_mon != null) _mon.Close(); } catch { }
            _mon = null;
            _btnConnect.Text = "连接";
            _lblState.Text = "未连接";
            Log("已断开。");
        }

        private bool EnsureMonitor()
        {
            if (_mon != null && _mon.IsOpen) return true;
            MessageBox.Show("请先连接串口(或选「演示模式」)。", "未连接",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        //====================================================================
        // 调试动作
        //====================================================================
        //---------------------------------------------------------------
        // 变量观测: 名字 / 地址 / 字节数 / 当前值
        //---------------------------------------------------------------
        private void RefreshVarGrid()
        {
            if (_gridVars == null) return;
            _gridVars.Rows.Clear();
            if (_syms == null || _syms.Count == 0)
            {
                _lblVarInfo.Text = (_build != null && _build.Ok)
                    ? "没找到数据变量(只认 名字: db/dw/dd/times/resb 这类定义)"
                    : "先编译(F7)才会列出变量";
                return;
            }
            foreach (AsmSymbol s in _syms)
            {
                _gridVars.Rows.Add(s.Name,
                    s.Addr(_base).ToString("X4"),
                    s.Size.ToString(CultureInfo.InvariantCulture),
                    s.Decl,
                    "----");
            }
            _lblVarInfo.Text = string.Format("{0} 个变量, 地址 = 装载基址 {1:X4} + lst 偏移, 双击行跳到源码",
                _syms.Count, _base);
        }

        private void GotoVar(int row)
        {
            if (row < 0 || _syms == null || row >= _syms.Count) return;
            AsmSymbol s = _syms[row];
            _tbMemAddr.Text = s.Addr(_base).ToString("X4");
            _tbMemLen.Text = s.Size.ToString(CultureInfo.InvariantCulture);
            HighlightLine(s.SrcLine);
            GotoLine(s.SrcLine, true);
            _edit.Focus();
        }

        //====================================================================
        // 机器码窗口: 每条指令的内存地址 + 机器码 + 源行
        //====================================================================
        private void FillCode()
        {
            if (_gridCode == null) return;
            _gridCode.Rows.Clear();
            _codeIpIndex = -1;
            var code = (_build != null && _build.Ok) ? _build.Code : null;
            if (code == null || code.Count == 0)
            {
                _lblCodeInfo.Text = (_build != null && !_build.Ok)
                    ? "编译失败, 没有机器码可显示"
                    : "先编译(F7): 这里列出每条指令的内存地址与机器码";
                _lblCodeInfo.ForeColor = Skin.TextDim;
                return;
            }
            foreach (CodeLine c in code)
            {
                int i = _gridCode.Rows.Add(AddrOf(c.Offset),
                                           CodeListing.BytesToHex(c.Bytes, 6),
                                           c.SrcLine,
                                           c.Text);
                // 完整内容挂在 ToolTip 上: 列窄时会截断, 悬停即可看全
                _gridCode.Rows[i].Cells[1].ToolTipText = CodeListing.BytesToHex(c.Bytes, 64);
                _gridCode.Rows[i].Cells[3].ToolTipText = c.Text;
            }
            _lblCodeInfo.ForeColor = Skin.Text;
            _lblCodeInfo.Text = string.Format("装载 {0:X4} / {1} 条 / {2} 字节",
                _base, code.Count, _build.Binary.Length);

            // 不默认选中首行, 否则蓝色选中底会把 IP 的淡黄条盖掉
            _gridCode.ClearSelection();
            _gridCode.CurrentCell = null;
        }

        private string AddrOf(int offset)
        {
            return ((_base + offset) & 0xFFFF).ToString("X4");
        }

        /// <summary>把 IP 落在的那一条涂淡黄 + 加粗, 与行号栏的黄箭头呼应; 纯本地操作, 不发串口命令</summary>
        private void MarkIpCode()
        {
            if (_gridCode == null || _build == null || !_build.Ok) return;
            var code = _build.Code;
            if (code == null || code.Count == 0 || _lastRegs == null) return;
            if (_gridCode.Rows.Count != code.Count) return;      // 表还没按当前编译结果填好

            int ip = _lastRegs["IP"];
            int off = (ip - _base) & 0xFFFF;
            int idx = -1;
            for (int i = 0; i < code.Count; i++)
            {
                int a = code[i].Offset;
                int nxt = i + 1 < code.Count ? code[i + 1].Offset : 0x10000;
                if (off >= a && off < nxt) { idx = i; break; }
            }

            if (_codeIpIndex >= 0 && _codeIpIndex < _gridCode.Rows.Count)
            {
                DataGridViewRow old = _gridCode.Rows[_codeIpIndex];
                old.DefaultCellStyle.BackColor = Color.Empty;
                old.DefaultCellStyle.SelectionBackColor = Color.Empty;
                old.DefaultCellStyle.SelectionForeColor = Color.Empty;
                old.DefaultCellStyle.Font = null;
            }
            _codeIpIndex = idx;
            if (idx < 0) return;

            // 淡黄底 + 加粗: 选中/未选中都保持淡黄, 不会被蓝色选中底盖掉
            DataGridViewRow row = _gridCode.Rows[idx];
            row.DefaultCellStyle.BackColor = Skin.PcRow;
            row.DefaultCellStyle.SelectionBackColor = Skin.PcRow;
            row.DefaultCellStyle.SelectionForeColor = Skin.Text;
            row.DefaultCellStyle.Font = new Font(_gridCode.Font, FontStyle.Bold);
            try
            {
                if (_gridCode.FirstDisplayedScrollingRowIndex > idx + 4 || _gridCode.FirstDisplayedScrollingRowIndex < idx - 4)
                    _gridCode.FirstDisplayedScrollingRowIndex = Math.Max(0, idx - 4);
            }
            catch { }
            _lblCodeInfo.Text = string.Format("装载 {0:X4} / {1} 条 / IP {2:X4} 在第 {3} 条",
                _base, code.Count, ip, idx + 1);
        }

        private void GotoCodeLine(int rowIndex)
        {
            if (_gridCode == null || _build == null || !_build.Ok) return;
            var code = _build.Code;
            if (code == null || rowIndex < 0 || rowIndex >= code.Count) return;
            int line = code[rowIndex].SrcLine;
            if (line < 1) return;
            HighlightLine(line);
            GotoLine(line, true);
            _edit.Focus();
            _lblInfo.Text = string.Format("{0} → 行 {1}", AddrOf(code[rowIndex].Offset), line);
        }

        private void DoRefreshVars()
        {
            if (_build == null || !_build.Ok)
            {
                MessageBox.Show("请先编译一次(F7)。", "变量", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_syms == null || _syms.Count == 0)
            {
                MessageBox.Show("源码里没有找到数据变量。\r\n只认这种形式: 名字: db/dw/dd/times N db/resb N ...",
                    "变量", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!EnsureMonitor()) return;

            int lo = 0x10000, hi = 0;
            foreach (AsmSymbol s in _syms)
            {
                int a = s.Addr(_base);
                if (a < lo) lo = a;
                if (a + s.Size > hi) hi = a + s.Size;
            }
            if (hi <= lo) return;

            int len = hi - lo;
            if (len > 0x800)
            {
                Log(string.Format("[变量] 变量区跨度 {0} 字节, 只读前 800h 字节", len));
                len = 0x800;
            }
            int start = lo;
            RunIo<byte[]>("读变量",
                () => ReadRange(start, len),
                buf => FillVarValues(buf, start),
                ex => Log("[读变量失败] " + ex.Message));
        }

        /// <summary>用 D 命令分段把 [addr, addr+len) 读回来</summary>
        private byte[] ReadRange(int addr, int len)
        {
            var buf = new byte[len];
            int got = 0;
            while (got < len)
            {
                int chunk = Math.Min(0x100, len - got);
                string cmd = string.Format("D {0:X4} {1:X4}", (addr + got) & 0xFFFF, chunk);
                string reply = _mon.Execute(cmd, 15000);
                var items = MonitorText.ParseDump(reply);
                if (items.Count == 0)
                    throw new System.IO.IOException("板子没回内存数据: " + cmd + "\r\n" + reply);

                bool any = false;
                foreach (var kv in items)
                {
                    for (int i = 0; i < kv.Value.Length; i++)
                    {
                        int off = ((kv.Key + i) & 0xFFFF) - addr;
                        if (off >= 0 && off < len)
                        {
                            buf[off] = kv.Value[i];
                            any = true;
                        }
                    }
                }
                if (!any) throw new System.IO.IOException("D 应答地址对不上: " + cmd);
                got += chunk;
            }
            return buf;
        }

        private void FillVarValues(byte[] buf, int start)
        {
            if (_syms == null) return;
            for (int i = 0; i < _syms.Count && i < _gridVars.Rows.Count; i++)
            {
                AsmSymbol s = _syms[i];
                int off = s.Addr(_base) - start;
                if (off < 0 || off >= buf.Length)
                {
                    _gridVars.Rows[i].Cells[4].Value = "(越界)";
                    continue;
                }
                int n = Math.Min(s.Size, buf.Length - off);
                var part = new byte[n];
                Array.Copy(buf, off, part, 0, n);
                _gridVars.Rows[i].Cells[4].Value = FmtBytes(part, s.Size > n);
            }
            _lblInfo.Text = string.Format("变量值已刷新 ({0} 个)", _syms.Count);
            Log("[变量] 已刷新 " + _syms.Count + " 个变量");
        }

        private static string FmtBytes(byte[] b, bool truncated)
        {
            const int MAX = 8;
            int n = Math.Min(b.Length, MAX);
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(b[i].ToString("X2"));
            }
            if (truncated || b.Length > MAX) sb.Append(" ...");
            return sb.ToString();
        }

        //---------------------------------------------------------------
        // 堆栈观察: 读 SS:SP 起的一段, 按字显示 (首行带 > 的是栈顶)
        //---------------------------------------------------------------
        private void DoReadStack()
        {
            if (!EnsureMonitor()) return;
            RunIo<RegisterSet>("读寄存器",
                () => MonitorText.ParseRegisters(_mon.Execute("R", 10000)),
                rs =>
                {
                    if (rs == null)
                    {
                        Log("[堆栈] 寄存器应答解析失败, 请确认已连接");
                        return;
                    }
                    _lastRegs = rs;
                    FillStack(rs, false);
                },
                ex => Log("[堆栈] " + ex.Message));
        }

        /// <summary>读堆栈区并重画。quiet=true 用于停机后自动刷新: 只发一条 D, 不动状态栏</summary>
        private void FillStack(RegisterSet rs, bool quiet)
        {
            if (rs == null || _tbStack == null) return;
            int words = ParseCount(_tbStackWords.Text, 32, 256);
            RunIo<StackView>("读堆栈",
                () => BuildStackView(rs, words),
                v =>
                {
                    _tbStack.Text = v.Text.TrimEnd();
                    _lblStackInfo.Text = v.Info;
                    if (!quiet) Log("[堆栈] " + v.Info);
                },
                ex => Log("[堆栈] " + ex.Message),
                quiet);
        }

        private StackView BuildStackView(RegisterSet rs, int words)
        {
            ushort ss = rs["SS"], sp = rs["SP"];
            int linear = ((ss << 4) + sp) & 0xFFFF;
            int len = words * 2;
            if (len > 0x10000 - linear) len = 0x10000 - linear;   // 栈跨段尾时截断

            var v = new StackView();
            v.Buf = ReadRange(linear, len);
            v.Words = v.Buf.Length / 2;
            v.Text = MonitorText.FormatStack(ss, sp, v.Buf, v.Words);
            v.Info = string.Format("SS:SP={0:X4}:{1:X4} → 线性 {2:X4}\r\n{3} 字 / {4} 字节",
                ss, sp, linear, v.Words, v.Buf.Length);

            int codeLo = _base;
            int codeHi = _base;
            if (_build != null && _build.Ok && _build.Binary != null) codeHi = _base + _build.Binary.Length;
            var sus = MonitorText.SuspectReturns(sp, v.Buf, v.Words, codeLo, codeHi);
            if (sus.Count > 0)
            {
                var sb = new StringBuilder("  疑似返回地址: ");
                for (int i = 0; i < sus.Count && i < 3; i++)
                {
                    if (i > 0) sb.Append(' ');
                    sb.AppendFormat("{0:X4}", sus[i]);
                }
                if (sus.Count > 3) sb.Append(" ...");
                v.Info += sb.ToString();
            }
            return v;
        }

        private sealed class StackView
        {
            public byte[] Buf;
            public int Words;
            public string Text;
            public string Info;
        }

        /// <summary>字数: 十进制, 也容许 20h 这种十六进制写法; 出错回缺省值</summary>
        private static int ParseCount(string s, int def, int max)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return def;
            int v;
            bool ok;
            if (s.EndsWith("h", StringComparison.OrdinalIgnoreCase))
                ok = int.TryParse(s.Substring(0, s.Length - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
            else
                ok = int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
            if (!ok || v <= 0) return def;
            return Math.Min(v, max);
        }

        //---------------------------------------------------------------
        // 复位: 把现场恢复成上电缺省, 程序回到起点
        //---------------------------------------------------------------
        private void DoReset()
        {
            if (!EnsureMonitor()) return;

            ushort ip = _base;
            RunIo<string>("复位", () => ResetToStart(ip), reply =>
            {
                ApplyRegisters(reply, StopKind.None);
                string where = "";
                if (_build != null && _build.Ok)
                {
                    int ln = _build.Map.LineOfOffset(0);
                    if (ln > 0) where = string.Format(", 源码第 {0} 行", ln);
                }
                Log(string.Format("[复位] CS:IP=0000:{0:X4}{1}, 通用寄存器/段寄存器清零, SP=7FFE, FLAGS=0202", ip, where));
                _lblInfo.Text = string.Format("已复位: 程序回到起点 {0:X4}{1}", ip, where);
            }, ex =>
            {
                Log("[复位失败] " + ex.Message);
                MessageBox.Show(ex.Message, "复位", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
        }

        /// <summary>在后台线程跑: 逐条 R 把 14 个寄存器写回缺省, 最后再 R 一次读回全部现场</summary>
        private string ResetToStart(ushort ip)
        {
            var seq = new List<string>();
            foreach (string r in new string[] { "AX", "BX", "CX", "DX", "SI", "DI", "BP", "DS", "ES", "SS" })
                seq.Add("R " + r + " 0000");
            seq.Add("R CS 0000");
            seq.Add("R SP 7FFE");
            seq.Add("R FL 0202");                       // 固件里标志字叫 FL (两字母查表)
            seq.Add("R IP " + ip.ToString("X4"));       // IP 放最后, 避免中途被别的命令影响

            var sb = new StringBuilder();
            foreach (string cmd in seq)
            {
                string rp = _mon.Execute(cmd, 8000);
                string err = MonitorText.DetectError(rp);
                if (err != null) throw new System.IO.IOException("复位失败: " + cmd + " → " + err);
                sb.Append(MonitorText.StripEcho(rp, cmd).Trim()).Append("  ");
            }

            string all = _mon.Execute("R", 10000);      // 读回完整现场给界面用
            return all;
        }

        private void DoReadRegs()        {
            if (!EnsureMonitor()) return;
            RunIo<string>("读寄存器", () => _mon.Execute("R", 10000), reply =>
            {
                Log("R →");
                Log(MonitorText.StripEcho(reply, "R").Trim());
                ApplyRegisters(reply, StopKind.None);
            }, ex => Log("[读寄存器失败] " + ex.Message));
        }

        private void DoStep(string cmd)
        {
            if (!EnsureMonitor()) return;
            RunIo<string>("单步 " + cmd, () => _mon.Execute(cmd, 20000), reply =>
            {
                string body = MonitorText.StripEcho(reply, cmd);
                Log(cmd + " →");
                Log(body.Trim());
                ApplyRegisters(reply, MonitorText.ParseStop(reply));
            }, ex => Log("[单步失败] " + ex.Message));
        }

        private void DoRun()
        {
            if (!EnsureMonitor()) return;

            var addrs = new List<ushort>();
            foreach (int line in _breakLines)
            {
                int off;
                if (_build != null && _build.Ok && _build.Map.TryOffsetOfLine(line, out off))
                    addrs.Add((ushort)(_base + off));
            }
            if (addrs.Count > 4)
            {
                MessageBox.Show("BDM 的 G 命令最多带 4 个断点。当前有效断点 " + addrs.Count + " 个。");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendFormat("G ={0:X4}", _base);
            foreach (ushort a in addrs) sb.AppendFormat(" {0:X4}", a);
            string cmd = sb.ToString();

            RunIo<string>("运行", () => _mon.Execute(cmd, 180000), reply =>
            {
                Log(cmd + " →");
                Log(MonitorText.StripEcho(reply, cmd).Trim());
                ApplyRegisters(reply, MonitorText.ParseStop(reply));
            }, ex =>
            {
                Log("[运行失败] " + ex.Message);
                Log("如果板子还在跑, 按面板 NMI 键让它停下来。");
            });
        }

        private void DoWriteReg()
        {
            if (!EnsureMonitor()) return;
            string name = _cbReg.SelectedItem as string;
            string val = _tbRegVal.Text.Trim();
            if (val.Length == 0) { MessageBox.Show("请输入 4 位十六进制值。"); return; }
            int v = AppSettings.ParseHex(val, -1);
            if (v < 0 || v > 0xFFFF) { MessageBox.Show("值必须是 0000-FFFF。"); return; }

            string cmd = "R " + name + " " + v.ToString("X4");
            RunIo<string>("写寄存器", () => _mon.Execute(cmd, 10000), reply =>
            {
                Log(cmd + " → " + MonitorText.StripEcho(reply, cmd).Trim());
                ApplyRegisters(reply, StopKind.None);
            }, ex => Log("[写寄存器失败] " + ex.Message));
        }

        private void DoReadMem()
        {
            if (!EnsureMonitor()) return;
            string addr = _tbMemAddr.Text.Trim();
            string len = _tbMemLen.Text.Trim();
            int a = AppSettings.ParseHex(addr, -1);
            if (a < 0) { MessageBox.Show("地址非法。"); return; }
            int l = AppSettings.ParseHex(len, 0x80);
            if (l <= 0) l = 0x80;
            if (l > 0x400) l = 0x400;

            string cmd = string.Format("D {0:X4} {1:X4}", a, l);
            RunIo<string>("读内存", () => _mon.Execute(cmd, 15000), reply =>
            {
                string body = MonitorText.StripEcho(reply, cmd);
                body = body.Replace(MonitorText.Prompt, "").TrimEnd();
                // 统一按每行 16 字节重排, 避免板子原始行被文本框折成两半看不清
                var dump = MonitorText.ParseDump(reply);
                _lastDump = dump;
                if (dump.Count > 0) body = MonitorText.FormatHexDump(dump, 16, _cbAscii.Checked).TrimEnd();
                _tbMem.Text = body;
                Log(cmd + " → " + dump.Count + " 段 / " + body.Split('\n').Length + " 行 (16 字节/行)");
            }, ex => Log("[读内存失败] " + ex.Message));
        }

        /// <summary>改了 ASCII 勾选就按最近一次的数据重排, 不用再读一遍板子</summary>
        private void RepaintDump()
        {
            if (_lastDump == null || _lastDump.Count == 0) return;
            _tbMem.Text = MonitorText.FormatHexDump(_lastDump, 16, _cbAscii.Checked).TrimEnd();
        }

        private void ApplyRegisters(string reply, StopKind stop)
        {
            RegisterSet rs = MonitorText.ParseRegisters(reply);
            if (rs == null) return;

            for (int i = 0; i < RegisterSet.Names.Length; i++)
            {
                string n = RegisterSet.Names[i];
                _grid.Rows[i].Cells[1].Value = rs.Has(n) ? rs[n].ToString("X4") : "----";
            }
            _lblFlags.Text = string.Format("FLAGS = {0:X4}    {1}", rs.FlagWord, rs.FlagText);

            int ip = rs["IP"];
            int line = -1;
            if (_build != null && _build.Ok)
            {
                int off = (ip - _base) & 0xFFFF;
                if (off >= 0 && off < 0x10000) line = _build.Map.LineOfOffset(off);
            }
            HighlightLine(line, Skin.PcRow);      // 停留行淡黄, 与行号栏黄箭头呼应
            _gutter.SetPc(line);          // 行号栏黄色箭头跟着 IP 走

            string where = line > 0 ? string.Format("行 {0}", line) : "（不在源码范围）";
            if (stop != StopKind.None)
            {
                _lblInfo.Text = string.Format("停机[{0}]  IP={1:X4} → {2}", MonitorText.StopText(stop), ip, where);
                Log(string.Format("停机: {0}, IP={1:X4}, 对应 {2}", MonitorText.StopText(stop), ip, where));
            }
            else
            {
                _lblInfo.Text = string.Format("IP={0:X4} → {1}", ip, where);
            }

            // 堆栈页看得见时, 停机/复位后顺手刷一下 (只多一条 D 命令, 不动状态栏)
            _lastRegs = rs;
            if (_tabStack != null && _tabs.SelectedTab == _tabStack && _mon != null && _mon.IsOpen && !_busy)
                FillStack(rs, true);

            // 机器码页的淡黄高亮条跟着 IP 走(纯本地, 不发命令)
            try { if (_gridCode != null && _gridCode.Rows.Count > 0) MarkIpCode(); } catch { }
        }

        //====================================================================
        // 断点
        //====================================================================
        private void ToggleBreakCur()
        {
            int line = _edit.GetLineFromCharIndex(_edit.SelectionStart) + 1;
            ToggleBreak(line);
        }

        private void ToggleBreak(int line)
        {
            if (line < 1) return;
            if (_breakLines.Contains(line)) _breakLines.Remove(line);
            else
            {
                if (_breakLines.Count >= 4)
                {
                    Log("[断点] BDM 的 G 最多 4 个断点, 请先删掉一个。");
                    return;
                }
                _breakLines.Add(line);
                _breakLines.Sort();
            }
            RefreshBreakList();
        }

        private void ClearBreaks()
        {
            _breakLines.Clear();
            RefreshBreakList();
        }

        private void RefreshBreakList()
        {
            _lstBreak.Items.Clear();
            foreach (int line in _breakLines)
            {
                int off;
                if (_build != null && _build.Ok && _build.Map.TryOffsetOfLine(line, out off))
                    _lstBreak.Items.Add(string.Format("行 {0,4}  →  {1:X4}", line, _base + off));
                else
                    _lstBreak.Items.Add(string.Format("行 {0,4}  →  (未编译, 无地址)", line));
            }
            _gutter.SetBreaks(_breakLines);
        }

        //====================================================================
        // 编辑器辅助
        //====================================================================
        private void EditKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F9) { ToggleBreakCur(); e.Handled = true; }
            else if (e.KeyCode == Keys.F10) { DoStep("T"); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { DoRun(); e.Handled = true; }
            else if (e.KeyCode == Keys.F7) { DoBuild(); e.Handled = true; }
            else if (e.KeyCode == Keys.F8) { DoDownload(); e.Handled = true; }
            else if (e.KeyCode == Keys.F2) { DoReadRegs(); e.Handled = true; }
            else if (e.KeyCode == Keys.F6) { DoRefreshVars(); e.Handled = true; }
            else if (e.KeyCode == Keys.F3) { _tabs.SelectedTab = _tabStack; DoReadStack(); e.Handled = true; }
            else if (e.KeyCode == Keys.F4) { DoReset(); e.Handled = true; }
            else if (e.KeyCode == Keys.F11) { _tabs.SelectedTab = _tabCode; FillCode(); MarkIpCode(); e.Handled = true; }
        }

        private void GotoLine(int line, bool scroll)
        {
            if (line < 1) return;
            if (line > _edit.Lines.Length) return;
            int idx = _edit.GetFirstCharIndexFromLine(line - 1);
            if (idx < 0) return;
            _edit.Select(idx, _edit.Lines[line - 1].Length);
            if (scroll) _edit.ScrollToCaret();
        }

        private void HighlightLine(int line)
        {
            HighlightLine(line, Skin.LineHl);
        }

        /// <summary>把某一行涂成底色; 程序停留行传 Skin.PcRow(淡黄), 其他用淡蓝</summary>
        private void HighlightLine(int line, Color tint)
        {
            if (line == _hlLine && tint == _hlTint) return;
            int s0 = _edit.SelectionStart, l0 = _edit.SelectionLength;
            if (_hlLine > 0) SetLineBack(_hlLine, Color.Empty);
            _hlLine = line;
            _hlTint = tint;
            if (line > 0)
            {
                SetLineBack(line, tint);
                _edit.Select(Math.Max(0, _edit.GetFirstCharIndexFromLine(line - 1)), 0);
                _edit.ScrollToCaret();
            }
            _edit.Select(s0, l0);
        }

        private void SetLineBack(int line, Color c)
        {
            if (line < 1 || line > _edit.Lines.Length) return;
            int idx = _edit.GetFirstCharIndexFromLine(line - 1);
            if (idx < 0) return;
            int len = _edit.Lines[line - 1].Length;
            _edit.Select(idx, len > 0 ? len : 1);
            try { _edit.SelectionBackColor = c; } catch { }
        }

        private void PickRegValue(int row)
        {
            string name = _grid.Rows[row].Cells[0].Value as string;
            _cbReg.SelectedItem = name;
            _tbRegVal.Text = (_grid.Rows[row].Cells[1].Value as string ?? "").Replace("----", "");
            _tbRegVal.Focus();
            _tbRegVal.SelectAll();
        }

        //====================================================================
        // 杂项
        //====================================================================
        private void RunIo<T>(string what, Func<T> work, Action<T> ok, Action<Exception> fail = null, bool keepStatus = false)
        {
            if (_busy) { Log("[忙] 已忽略: " + what); return; }
            _busy = true;
            SetIoEnabled(false);
            if (!keepStatus) _lblInfo.Text = what + " ...";

            Task.Run(() =>
            {
                T r = default(T);
                Exception err = null;
                try { r = work(); }
                catch (Exception ex) { err = ex; }

                Ui(() =>
                {
                    _busy = false;
                    SetIoEnabled(true);
                    if (err != null)
                    {
                        _lblInfo.Text = what + " 失败";
                        if (fail != null) fail(err);
                        else
                        {
                            Log("[" + what + " 失败] " + err.Message);
                            MessageBox.Show(err.Message, what, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        return;
                    }
                    if (!keepStatus) _lblInfo.Text = "就绪";
                    if (ok != null) ok(r);
                });
            });
        }

        private void SetIoEnabled(bool on)
        {
            _btnConnect.Enabled = on;
            _btnBuild.Enabled = on;
            _btnLoad.Enabled = on;
            _btnReset.Enabled = on;
            _btnStep.Enabled = on;
            _btnRun.Enabled = on;
            _cbPort.Enabled = on;
        }

        private void Ui(Action a)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(a); } catch { }
            }
            else a();
        }

        private void Log(string s)
        {
            Ui(() =>
            {
                if (_tbLog.TextLength > 400000) _tbLog.Clear();
                _tbLog.AppendText(s.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n");
            });
        }

        private static string Prompt(string label, string def)
        {
            using (var f = new Form())
            {
                f.Text = "BL2000 IDE";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false; f.MaximizeBox = false;
                f.ClientSize = new Size(360, 110);
                f.Font = new Font("Microsoft YaHei UI", 9F);

                var l = new Label { Text = label, Left = 12, Top = 14, Width = 336, Height = 32 };
                var t = new TextBox { Left = 12, Top = 48, Width = 336, Text = def ?? "" };
                var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Left = 192, Top = 76, Width = 74 };
                var no = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Left = 274, Top = 76, Width = 74 };

                f.Controls.Add(l); f.Controls.Add(t); f.Controls.Add(ok); f.Controls.Add(no);
                f.AcceptButton = ok; f.CancelButton = no;
                return f.ShowDialog() == DialogResult.OK ? t.Text : null;
            }
        }

        private void ShowStopHelp()
        {
            MessageBox.Show(
                "BDM 没有「软件停止」命令: 一旦发出 G, 监控程序就在用户程序里, 串口不再响应。\r\n\r\n" +
                "停止办法只有两个:\r\n" +
                "  1) 按板子面板上的 NMI 按键(急停), 串口会回到 BDM> 并打印停机现场;\r\n" +
                "  2) 事先用 G 带断点: G =2000 2100, 跑到 2100 自动停。\r\n\r\n" +
                "本 IDE 的「运行」会自动携带你在断点页里设置的地址。",
                "如何停止运行", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowCommands()
        {
            MessageBox.Show(
                "? 帮助           R 看/改寄存器     D 显示内存\r\n" +
                "E 改内存         F 填充            M 搬移\r\n" +
                "S 搜索           H 十六进制加减    G 运行(<=4 断点)\r\n" +
                "T 单步           P 越过 CALL/INT   L 收 Intel HEX\r\n" +
                "B 收裸二进制     I 读端口          O 写端口\r\n" +
                "V 硬件自检(流水灯 + 数码管)\r\n\r\n" +
                "地址写法: 2000 或 01F0:0100; 运行中按 NMI 停机",
                "BDM 命令速查", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowAbout()
        {
            MessageBox.Show(
                "BL2000 8088 IDE 调试工作台  v1.7\r\n\r\n" +
                "NASM 编译 → Intel HEX → 串口 9600-8N1 → BDM 监控程序\r\n" +
                "支持: 单步 T / 越过 P / 运行 G(断点) / 寄存器 R / 内存 D\r\n" +
                "      变量观测(源码 db/dw) / 堆栈观察(SS:SP 起按字显示)\r\n" +
                "      源码级当前行高亮(依据 .lst 地址映射)\r\n\r\n" +
                "配套下位机: BL2000 ROM Bootloader + BDM 调试监控程序 V1.1",
                "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ConfirmDiscard()) { e.Cancel = true; return; }
            try { if (_mon != null) _mon.Close(); } catch { }
            _cfg.LastFile = _path;
            _cfg.LoadBase = _base;
            int baud;
            int.TryParse(_cbBaud.Text, out baud);
            if (baud > 0) _cfg.Baud = baud;
            _cfg.Save();
            base.OnFormClosing(e);
        }
    }
}
