# -*- coding: utf-8 -*-
"""生成《BL2000 上位机调试链路实现说明》PDF：下载 / 复位 / 单步 / 运行"""
import os

from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER, TA_LEFT
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.lib.units import mm
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import (BaseDocTemplate, Frame, PageBreak, PageTemplate,
                               Paragraph, Spacer, Table, TableStyle, XPreformatted)

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(ROOT, 'BL2000_上位机调试链路实现说明_V1.0.pdf')

pdfmetrics.registerFont(TTFont('CN', r'C:\Windows\Fonts\simsun.ttc', subfontIndex=0))
pdfmetrics.registerFont(TTFont('CNB', r'C:\Windows\Fonts\simhei.ttf'))
pdfmetrics.registerFont(TTFont('CNM', r'C:\Windows\Fonts\simsun.ttc', subfontIndex=1))

SS = getSampleStyleSheet()
TITLE = ParagraphStyle('t', parent=SS['Title'], fontName='CNB', fontSize=24, leading=32,
                       spaceAfter=6, alignment=TA_CENTER)
SUB = ParagraphStyle('s', parent=SS['Normal'], fontName='CN', fontSize=12.5, leading=21,
                     alignment=TA_CENTER, textColor=colors.HexColor('#333333'))
H1 = ParagraphStyle('h1', parent=SS['Heading1'], fontName='CNB', fontSize=15.5, leading=23,
                    spaceBefore=13, spaceAfter=7, textColor=colors.HexColor('#10396b'))
H2 = ParagraphStyle('h2', parent=SS['Heading2'], fontName='CNB', fontSize=12, leading=19,
                    spaceBefore=9, spaceAfter=4, textColor=colors.HexColor('#1a4b85'))
BODY = ParagraphStyle('b', parent=SS['Normal'], fontName='CN', fontSize=10, leading=16.5,
                      spaceAfter=5, alignment=TA_LEFT, wordWrap='CJK')
NOTE = ParagraphStyle('note', parent=BODY, fontSize=9.3, leading=15,
                      textColor=colors.HexColor('#8a4b00'))
CODE = ParagraphStyle('code', parent=SS['Code'], fontName='CNM', fontSize=8.0, leading=11.4,
                      textColor=colors.HexColor('#1b1b1b'), wordWrap='CJK',
                      leftIndent=0, rightIndent=0, firstLineIndent=0, spaceBefore=0, spaceAfter=0)
TCELL = ParagraphStyle('tc', parent=BODY, fontName='CN', fontSize=8.5, leading=12.6,
                       spaceAfter=0, wordWrap='CJK')
THEAD = ParagraphStyle('th', parent=TCELL, fontName='CNB', textColor=colors.white)
CAP = ParagraphStyle('cap', parent=BODY, fontName='CN', fontSize=8.8, leading=14,
                     alignment=TA_CENTER, textColor=colors.HexColor('#555555'))


def P(txt, st=BODY):
    return Paragraph(txt, st)


def esc(txt):
    return txt.replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;')


def code(txt, width=None):
    t = Table([[XPreformatted(txt, CODE)]], colWidths=[width or 170 * mm])
    t.setStyle(TableStyle([
        ('BACKGROUND', (0, 0), (-1, -1), colors.HexColor('#f4f5f7')),
        ('BOX', (0, 0), (-1, -1), 0.4, colors.HexColor('#c8ccd4')),
        ('LEFTPADDING', (0, 0), (-1, -1), 6),
        ('RIGHTPADDING', (0, 0), (-1, -1), 6),
        ('TOPPADDING', (0, 0), (-1, -1), 5),
        ('BOTTOMPADDING', (0, 0), (-1, -1), 5),
    ]))
    return t


def table(head, rows, widths):
    data = [[Paragraph(h, THEAD) for h in head]]
    for r in rows:
        data.append([Paragraph(str(c), TCELL) for c in r])
    t = Table(data, colWidths=widths, repeatRows=1)
    t.hAlign = 'LEFT'
    t.setStyle(TableStyle([
        ('BACKGROUND', (0, 0), (-1, 0), colors.HexColor('#1a4b85')),
        ('ROWBACKGROUNDS', (0, 1), (-1, -1), [colors.white, colors.HexColor('#f2f4f8')]),
        ('GRID', (0, 0), (-1, -1), 0.35, colors.HexColor('#aab2c0')),
        ('VALIGN', (0, 0), (-1, -1), 'MIDDLE'),
        ('LEFTPADDING', (0, 0), (-1, -1), 4),
        ('RIGHTPADDING', (0, 0), (-1, -1), 4),
        ('TOPPADDING', (0, 0), (-1, -1), 3),
        ('BOTTOMPADDING', (0, 0), (-1, -1), 3),
    ]))
    return t


def footer(canvas, doc):
    canvas.saveState()
    canvas.setFont('CN', 8)
    canvas.setFillColor(colors.HexColor('#777777'))
    canvas.drawString(18 * mm, 12 * mm, 'BL2000 上位机调试链路实现说明 V1.0')
    canvas.drawRightString(A4[0] - 18 * mm, 12 * mm, '第 %d 页' % doc.page)
    canvas.setStrokeColor(colors.HexColor('#cccccc'))
    canvas.line(18 * mm, 15.5 * mm, A4[0] - 18 * mm, 15.5 * mm)
    canvas.restoreState()


def build():
    doc = BaseDocTemplate(OUT, pagesize=A4,
                          leftMargin=20 * mm, rightMargin=20 * mm,
                          topMargin=18 * mm, bottomMargin=20 * mm,
                          title='BL2000 上位机调试链路实现说明 V1.0',
                          author='BL2000 8088 单板机')
    frame = Frame(doc.leftMargin, doc.bottomMargin, doc.width, doc.height, id='f')
    doc.addPageTemplates([PageTemplate(id='p', frames=[frame], onPage=footer)])
    S = []

    # ============================================================ 封面
    S.append(Spacer(1, 34 * mm))
    S.append(P('BL2000 8088 单板机', SUB))
    S.append(P('上位机调试链路', TITLE))
    S.append(P('下载 / 复位 / 单步 / 运行', TITLE))
    S.append(Spacer(1, 5 * mm))
    S.append(P('从 C# IDE 到 BDM 监控程序的命令、代码与时序', SUB))
    S.append(Spacer(1, 3 * mm))
    S.append(P('版本 V1.0　　2026-12-30', SUB))
    S.append(Spacer(1, 20 * mm))
    S.append(table(['项目', '内容'], [
        ['上位机', 'BdmIde.exe V1.4（C# / .NET 4.8 / WinForms，单文件 84KB）'],
        ['下位机', 'BDM 监控程序 V1.1（NASM 2186 行，64KB ROM 镜像 bdm.bin）'],
        ['通信', 'PC16550 串口 9600-8N1，文本命令 + 文本应答，提示符 BDM&gt;'],
        ['涉及命令', 'L（Intel HEX 装载）、R（寄存器读/写）、T（单步）、G（运行+断点）、P（越过 CALL/INT）、D（回读校验）'],
        ['源码位置', 'BL2000_IDE\\Monitor\\*.cs、UI\\MainForm.cs；BL2000_Debug_Bootloader\\bdm_utf8.asm'],
    ], [26 * mm, 144 * mm]))
    S.append(Spacer(1, 12 * mm))
    S.append(P('本文按“一条命令从按键到硬件动作”的顺序拆解四件事：<br/>'
               '① 下载 —— 字节流怎么变成 RAM 里的程序，怎么确认写对了；<br/>'
               '② 复位 —— 14 条 R 命令把现场恢复成上电缺省，界面箭头怎么落到源码行；<br/>'
               '③ 单步 —— TF 标志、INT1 陷阱、12 字现场搬运的完整回路；<br/>'
               '④ 运行 —— 0CCh 断点埋设、INT3 回退、断点撤销与停机原因判定。', BODY))

    S.append(PageBreak())

    # ============================================================ 1 总体
    S.append(P('1　链路与命令总览', H1))
    S.append(P('上位机不直接操作硬件，它只会做三件事：<b>发一行文本命令</b>、<b>读文本直到出现提示符 BDM&gt;</b>、'
               '<b>把应答解析成结构化数据</b>。所有调试能力都在 BDM 固件里，IDE 负责编排与显示。', BODY))
    S.append(code(esc(
        '  BdmIde.exe (C#)                     BL2000 板 (8088 + ROM)\n'
        '  Build   : nasm -> .lst   ┐          CMD_LOOP: 打印 BDM>\n'
        '  IntelHex: bin  -> HEX    ├ 9600-8N1  读一行 -> DISPATCH 分派\n'
        '  Monitor : Execute(cmd)   │ 8N1 文本  L / R / T / G / P / D ...\n'
        '  Parse   : 寄存器 / 停机  ┘          SHOW_REGS / TRAP_INT1/INT3/NMI\n'
        '  SourceMap: lst 偏移 -> IP           RESUME: 影子 -> 真实现场\n'
        '  界面: 源码高亮 + 黄箭头             硬件: 0CCh 断点 / TF 单步 / NMI 键')))
    S.append(Spacer(1, 3 * mm))
    S.append(table(['动作', 'IDE 按键', '发出的命令', '固件入口', '应答关键串'], [
        ['下载', 'F8 下载', 'L，随后逐行 HEX，末行 :00000001FF', 'CMD_L / READ_HEXLINE',
         '请发送 Intel HEX… / 装载完成, 地址范围 xxxx-yyyy'],
        ['回读', '（下载后自动）', 'D 2000 03B9', 'CMD_D', '2000: FA 8C C8 …（每行 16 字节）'],
        ['复位', 'F4 复位', 'R AX 0000 … R IP 2000（14 条）', 'CMD_R / FINDREG', 'AX=0000  BX=0000 …'],
        ['单步', 'F10 单步', 'T', 'CMD_T → RESUME → TRAP_INT1',
         '** 停机 ** 单步 + 三行寄存器'],
        ['运行', 'F5 运行', 'G =2000 2010 2020（≤4 断点）', 'CMD_G → RESUME → TRAP_INT3',
         '** 停机 ** 断点 + 三行寄存器'],
        ['越过调用', '（菜单/命令行）', 'P', 'CMD_P', '** 停机 ** 单步(越过 CALL/INT)'],
        ['急停', '板上 NMI 键', '（无命令，硬件中断）', 'TRAP_NMI', '** 停机 ** NMI 按键'],
        ['读现场', 'F2', 'R', 'CMD_R → SHOW_REGS', '三行：AX..IP + 8 个标志词'],
    ], [16 * mm, 20 * mm, 44 * mm, 40 * mm, 50 * mm]))

    # ============================================================ 2 公共约定
    S.append(P('2　四条命令共用的通信约定', H1))
    S.append(P('2.1　握手与同步', H2))
    S.append(P('板子随时可能处在三种状态：等命令行、正在跑用户程序、正在等 HEX 行（L 已开始但没结束）。'
               'STEP 1 都是把板子拉回提示符：', BODY))
    S.append(code(esc(
        'Sync():  前一次若把板子留在 HEX 接收态 → AbortPending() 发 ESC + 空行\n'
        '         重复 2 次： Drain(60ms) → 发 "\\r" → ReadUntil("BDM>", timeout/2)\n'
        '         两次都超时 → 抛 TimeoutException("串口无应答…波特率 9600 / 是否复位 / ROM 是否烧好")\n'
        '\n'
        'Execute(cmd):  Drain(80ms) → 写 cmd + "\\r" → ReadUntil("BDM>", timeout)\n'
        'LoadHex():     Sync(3000) → 写 "L\\r" → ReadUntil("中止") → 逐行写 HEX + ReadLine() …\n')))
    S.append(P('2.2　三个必须记住的细节', H2))
    S.append(table(['细节', '原因', '代码处置'], [
        ['提示符后面一定跟 CRLF',
         '板子 msgPrompt = 13,10,"BDM&gt;",0，用 EndsWith("BDM&gt;") 永远匹配不上',
         'ReadUntil 用 <b>IndexOf(terminator)</b>，即 Contains 语义'],
        ['串口是 GBK，不是 UTF-8',
         '固件所有中文提示是 GBK 双字节',
         'SerialMonitor 里 Encoding.GetEncoding(936) 解码'],
        ['命令不能带等号',
         'CMD_R 只取寄存器名前两个字符再查表，后面的空格与值是数字解析；"R AX=1234" 会把 "=1234" 当参数 → 参数错误',
         '界面只发 "R AX 1234"'],
        ['L 中途出错必须中止',
         'CMD_L 在 READ_HEXLINE 里循环，不发 ESC 就一直等',
         '_needAbort 标记 → 下次任何命令前自动 AbortPending()'],
        ['G 会长时间阻塞',
         '板子跑用户程序期间不回应答，直到断点/单步/NMI 才回提示符',
         'DoRun 超时给 180 秒，界面用 RunIo 后台线程 + 禁用按钮'],
    ], [34 * mm, 76 * mm, 60 * mm]))

    # ============================================================ 3 下载
    S.append(P('3　下载：L 命令 + Intel HEX + 回读校验', H1))
    S.append(P('3.1　上位机侧四步', H2))
    S.append(P('① 编译产物在内存里（<font face="CNB">BuildResult.Binary</font>，装载基址 _base 默认 2000h）；'
               '② <font face="CNB">IntelHex.ToLines(bin, _base, 16)</font> 切成 16 字节一行的数据记录（44 字符，'
               '远小于固件 60 字符行缓冲）；③ <font face="CNB">SerialMonitor.LoadHex</font> 逐行送出并等回显；'
               '④ 下载完立刻用 <font face="CNB">D</font> 命令把 RAM 读回来逐字节比对。', BODY))
    S.append(code(esc(
        '// IntelHex.cs —— 记录格式 :LLAAAATT + 数据 + 校验和（不含结束记录，由 LoadHex 补发）\n'
        'public static string Record(int addr, byte[] data, int offset, int len, int type)\n'
        '{\n'
        '    int sum = len + ((addr >> 8) & 0xFF) + (addr & 0xFF) + type;\n'
        '    sb.Append(":" + len.ToString("X2") + (addr & 0xFFFF).ToString("X4") + type.ToString("X2"));\n'
        '    for (i...) { sb.Append(b.ToString("X2")); sum += b; }            // 数据字节累加\n'
        '    sb.Append(((byte)(0x100 - (sum & 0xFF))).ToString("X2"));       // 补码校验和\n'
        '}\n'
        'public const string EofRecord = ":00000001FF";\n'
        '\n'
        '// SerialMonitor.cs —— L 命令时序\n'
        'Sync(3000);                         _sp.Write("L\\r");\n'
        'go = ReadUntil("中止", 5000);       // 等 "请发送 Intel HEX 文件内容(ESC 中止)..."\n'
        'foreach (line in hexLines) {        _sp.Write(line + "\\r");\n'
        '                                    echo = ReadLine(2500);        // 固件会原样回显\n'
        '    if (echo.Contains("HEX 记录错误")) → 标记 _needAbort 并报第几行/行长 }\n'
        '_sp.Write(":00000001FF\\r");        tail = ReadUntil("BDM>", 8000);\n'
        'SaveTrace(整段往返文本)  →  %APPDATA%\\BdmIde\\last-download.log')))
    S.append(P('3.2　固件侧：CMD_L 的解析与落盘', H2))
    S.append(P('<font face="CNB">READ_HEXLINE</font> 逐字符读入 HEXBUF（遇 CR 结束、BS 退格、ESC 置 CF=1 中止、'
               '最多 60 字符）。<font face="CNB">CMD_L</font> 主循环用 <font face="CNB">GET2</font> 取两字符十六进制，'
               '按“长度 / 地址高 / 地址低 / 类型”顺序累加校验和，再按类型分支：', BODY))
    S.append(table(['类型', '含义', '固件处置'], [
        ['00', '数据记录', 'CL=字节数，DL=低地址，BL=TMP2（段基址）。逐字节：写入 [BX+TMP2]，'
                          '同时更新 HEXSTART（最小）/HEXEND（最大）'],
        ['01', '结束记录', '再读校验和；打印 “装载完成, 地址范围 xxxx-yyyy”；若 HEXSTART≠FFFF 则 '
                          'R_IP=HEXSTART、R_CS=0，即自动把 PC 定位到装载起点'],
        ['02', '扩展段地址', '读 2 字节值左移 4 位存入 TMP2，作为后续线性地址的段基址'],
        ['04', '扩展线性地址', '只做校验（高 16 位必须为 0，64KB 内用不到）'],
        ['其它', '—', '按长度跳过，只用校验和验证'],
    ], [14 * mm, 30 * mm, 126 * mm]))
    S.append(code(esc(
        '; bdm_utf8.asm  CMD_L  —— 数据记录部分（节选，原文 1666 行起）\n'
        '.l_data:\n'
        '        call    GET2                ; AL=一个字节, CH 累加校验和\n'
        '        add     ch,al\n'
        '        mov     bx,dx               ; DX = 记录内地址偏移\n'
        '        add     bx,[TMP2]           ; + 段基址 = 线性地址\n'
        '        mov     [bx],al             ; 直接写 RAM\n'
        '        cmp     bx,[HEXSTART]  /  mov [HEXSTART],bx     ; 更新范围下限\n'
        '        cmp     bx,[HEXEND]    /  mov [HEXEND],bx       ; 更新范围上限\n'
        '        inc     dx  /  dec     cl  /  jnz .l_data\n'
        '.l_sum: call GET2  /  add ch,al  /  cmp ch,0  /  jnz .l_err   ; 全行和为 0 才算对\n'
        '.l_eof: ...  mov ax,[HEXSTART]  /  mov [R_IP],ax  /  mov word [R_CS],0')))
    S.append(P('3.3　回读校验：不信任“装载完成”', H2))
    S.append(P('“装载完成”只说明每行校验和对了，不保证 RAM 真的写进去（总线错、地址重叠、写保护都可能静默失败）。'
               '所以 <font face="CNB">DoDownload</font> 紧接着发 <font face="CNB">D 基址 长度</font>，'
               '用 <font face="CNB">ParseDump</font> 解析成（地址, 字节）列表，再按下标与原始 bin 逐字节比：', BODY))
    S.append(code(esc(
        'string cmd = string.Format("D {0:X4} {1:X4}", loadBase, totalBytes);\n'
        'var items = MonitorText.ParseDump(_mon.Execute(cmd, 8000));\n'
        'foreach (kv in items) {\n'
        '    int off = kv.Key - loadBase;                     // 板子回的地址 - 装载基址\n'
        '    for (k...) if (got[k] != bin[off + k])\n'
        '        throw new IOException("地址 {0:X4} 板上是 {1:X2}, 应该是 {2:X2}");\n'
        '}\n'
        'if (compared == 0) throw new IOException("读回地址段与装载地址不重叠");\n')))
    S.append(P('3.4　下载失败的排查顺序', H2))
    S.append(table(['现象', '根因', '处置'], [
        ['L 命令没有回 “请发送 Intel HEX…”', '板子不在命令行，或串口被别的程序占用', 'IDE 自动发 ESC + 空行，提示先 Sync；看是否 9600'],
        ['第 N 行被判 “HEX 记录错误”', '行超 60 字符 / 校验和不符 / 缺冒号', '把每行字节数降到 8～16；核对生成器'],
        ['装载完成但回读不一致', 'RAM 段被 ROM 覆盖或地址越界', '检查 org 与 _base 是否一致、是否落到 8000h 以上'],
        ['下载后 G 跑飞', 'org 与装载基址不符，或入口不是第一条指令', '让 org 与 _base 相同；必要时 G =入口'],
    ], [52 * mm, 58 * mm, 60 * mm]))

    # ============================================================ 4 复位
    S.append(P('4　复位：14 条 R 命令恢复上电现场', H1))
    S.append(P('固件没有“复位”这条命令，也没有把 CPU 拉回已知状态的能力——它能做的只是<b>改写 REGS 里的映像</b>。'
               '所以 IDE 用最笨也最可靠的办法：把每个寄存器逐条写成上电缺省值。', BODY))
    S.append(code(esc(
        '// MainForm.cs  ResetToStart()  —— 顺序和值都不能随便改\n'
        'foreach (r in { "AX","BX","CX","DX","SI","DI","BP","DS","ES","SS" })\n'
        '    seq.Add("R " + r + " 0000");        // 10 条: 通用 + 段寄存器清零\n'
        'seq.Add("R CS 0000");                  // 代码段 0000\n'
        'seq.Add("R SP 7FFE");                  // 栈顶 = RAM 顶端\n'
        'seq.Add("R FL 0202");                  // FLAGS: bit1 恒 1, IF=1, 其余清 0\n'
        'seq.Add("R IP " + ip.ToString("X4"));  // IP 必须最后写: 中途 IP 变了也不影响别的\n'
        '// 每条都 DetectError(); 全过后再发一条 "R" 读回完整现场交给界面')))
    S.append(P('4.1　固件怎么认这些寄存器名', H2))
    S.append(P('<font face="CNB">CMD_R</font> 取参数前两个字符（UPPER 转大写）存入 HB1/HB2：'
               '先特判 <font face="CNB">SP</font>/<font face="CNB">SS</font>（它们不在通用寄存器里，分别对应 IMG_SP / IMG_SS），'
               '其余查 <font face="CNB">REGTAB</font>（每条 4 字节：字母1、字母2、映像地址低、高）。'
               '找到后先回显 “AX=1234  ”，再看后面还有没有值：有就直接写，没有就打印 “: ” 等一行输入。', BODY))
    S.append(table(['寄存器', 'REGTAB 条目指向', '为什么'], [
        ['AX…IP', 'REGS 结构里的 R_AX … R_IP', '停机时从用户栈复制过来的映像'],
        ['SP', 'IMG_SP', 'SP 不在栈现场的 push 序列里，单独记录中断前的值'],
        ['SS', 'IMG_SS', '同上，且 RESUME 要靠它切回用户栈'],
        ['FL', 'R_FL（两字母查表）', '标志字不叫 PSW/FLAGS，固件表里就是 FL'],
    ], [24 * mm, 62 * mm, 84 * mm]))
    S.append(P('4.2　界面怎么把 IP 变成黄色箭头', H2))
    S.append(code(esc(
        '// ApplyRegisters(): 解析三行寄存器 → 填表 → 定位源码行 → 画箭头\n'
        'RegisterSet rs = MonitorText.ParseRegisters(reply);       // 13 个 xx=hhhh + 8 个标志词\n'
        'int off  = (rs["IP"] - _base) & 0xFFFF;\n'
        'int line = _build.Map.LineOfOffset(off);                  // lst 偏移 → 源码行号\n'
        'HighlightLine(line, Skin.PcRow);                          // 该行淡黄底 #FFF6D6\n'
        '_gutter.SetPc(line);                                      // 行号栏画黄色三角 ▶ (#F0A000)\n'
        '_lblInfo.Text = "IP=2000 → 行 11";')))
    S.append(P('复位后 IP=_base（默认 2000h）→ 偏移 0 → lst 里第一条有机器码的源码行，'
               '于是箭头落在程序第一条指令上，这正是“复位后被调试程序自动回到起点”的实现方式：'
               '不重启 CPU，只把 IP 改回起点并刷新显示。', BODY))
    S.append(P('注意：复位只改寄存器映像，<b>不清 RAM、不清断点字节、不改用户已写过的外设</b>。'
               '若之前 G 运行时埋了 0CCh，TRAP_STOP 里已经 UNBRK_ALL 撤掉，所以复位前不会有残留。', NOTE))

    # ============================================================ 5 单步
    S.append(P('5　单步：TF 标志 + INT1 陷阱 + 现场搬运', H1))
    S.append(P('5.1　一条 T 命令的完整回路', H2))
    S.append(code(esc(
        '  IDE                      BDM 固件                                   8088\n'
        '  Execute("T")  ───────▶  CMD_T: BRKCNT=0, STEPCNT=1, PFLAG=0\n'
        '                                   R_FL |= 0100h            (TF=1)\n'
        '                                   jmp RESUME ────────────▶ 把 12 字现场写回用户栈,\n'
        '                                                             pop 全部寄存器, IRET\n'
        '                                                             ── 用户程序执行 1 条指令 ──\n'
        '                                                             TF 触发 → INT 1\n'
        '                          TRAP_INT1 → TRAP_STUB 1  ◀────────  CPU 压 FLAGS/CS/IP 进用户栈\n'
        '                          push 9 个字 / 切监控栈 / 拷 12 字到 REGS\n'
        '                          TRAP_STOP: UNBRK_ALL, UART_INIT, LED=55h\n'
        '                                     打印 "** 停机 ** 单步" + SHOW_REGS\n'
        '                                     回 BDM>  ◀───────────  IDE 收到应答\n'
        '  ReadUntil("BDM>") ◀───')))
    S.append(P('5.2　现场布局：为什么是 12 个字、SP 要 +24', H2))
    S.append(P('INT 指令由 CPU 自己压入 FLAGS、CS、IP（6 字节），<font face="CNB">TRAP_STUB</font> 再 push 9 个寄存器'
               '（AX BX CX DX SI DI BP DS ES，18 字节），共 24 字节 = 12 个字，正好用一条 '
               '<font face="CNB">rep movsw</font> 搬到 <font face="CNB">REGS</font>：', BODY))
    S.append(code(esc(
        '栈顶(低地址) →  ES  DS  BP  DI  SI  DX  CX  BX  AX   IP  CS  FLAGS  ← 栈底(高地址)\n'
        'REGS 结构(REGS+0 … REGS+22) 与上面顺序完全一一对应，所以:\n'
        '   mov si,[TMP_SP] / mov di,REGS / mov cx,12 / rep movsw\n'
        '   IMG_SP = 中断前 SP = TMP_SP + 24            ; 12 个字\n'
        '   IMG_SS = TMP_SS                             ; 用户栈段\n'
        'RESUME 反向来一遍: 把 REGS 写回 (IMG_SP-24) 起, 再 pop 9 个 + IRET')))
    S.append(P('5.3　为什么单步能“只走一条”而又不踩用户栈', H2))
    S.append(P('<font face="CNB">TRAP_STUB</font> 先把 9 个寄存器压到<b>用户栈</b>上（保证现场原样），'
               '立刻把 SS:SP 换成监控自己的栈（MONSTK）再干活——这样后面的 call/ret、'
               '甚至再发生一次中断都不会破坏用户栈里的现场。'
               '搬完现场后 DS/ES 归零（变量区在 0000 段低地址），整个监控程序都在线性 0000-7FFF 内跑。', BODY))
    S.append(P('5.4　连续 n 步、以及“在监控里中断要立刻返回”', H2))
    S.append(code(esc(
        '; T 带步数: "T 5" → STEPCNT=5；每停一次 TRAP_STOP 末尾:\n'
        '        cmp byte [CAUSE],1  /  jne .stop_here     ; 只有单步才计数\n'
        '        dec word [STEPCNT]  /  cmp word [STEPCNT],0 /  jg .go_on\n'
        '.go_on: or word [R_FL],0100h  /  jmp RESUME        ; TF 继续置 1, 再走一条\n'
        '\n'
        '; 中断若发生在监控程序自己执行时(例如 IDE 发命令期间按了 NMI):\n'
        '        cmp byte [es:STATE],ST_MON /  je %%back     ; 什么都不做, 直接 IRET\n'
        '        ; STATE 由 CMD_LOOP 置 ST_MON, 由 RESUME 置 ST_USER')))
    S.append(P('5.5　LED 与停机原因：不看屏幕也知道停在哪', H2))
    S.append(table(['停机原因', 'CAUSE', 'LED（灌电流，低有效）', '应答文本'], [
        ['单步 T', '1', '055h 相间亮', '** 停机 ** 单步'],
        ['NMI 按键', '2', 'LED_ALL=000h 全亮', '** 停机 ** NMI 按键'],
        ['断点 0CCh', '3', '0AAh 反相相间', '** 停机 ** 断点'],
        ['P 越过调用', '3 + PFLAG=1', '0AAh', '** 停机 ** 单步(越过 CALL/INT)'],
    ], [30 * mm, 24 * mm, 52 * mm, 64 * mm]))
    S.append(P('IDE 侧只认 “** 停机 **” 之后的关键词：先找 “越过 CALL”（StopOver）、再找 NMI、断点、单步，'
               '这个顺序很重要，因为 P 的文本里也含“单步”。', BODY))

    # ============================================================ 6 运行
    S.append(P('6　运行：G 命令与 0CCh 断点', H1))
    S.append(P('6.1　IDE 把“源码行断点”翻译成地址', H2))
    S.append(code(esc(
        'var addrs = new List<ushort>();\n'
        'foreach (int line in _breakLines)                       // F9 在编辑器中打的行断点\n'
        '    if (_build.Map.TryOffsetOfLine(line, out off))      // lst: 行号 → 段内偏移\n'
        '        addrs.Add((ushort)(_base + off));               // + 装载基址 = 线性地址\n'
        'if (addrs.Count > 4) { MessageBox.Show("G 最多带 4 个断点"); return; }\n'
        'cmd = "G =" + _base.ToString("X4");                     // G =2000 2010 2016 201C\n')))
    S.append(P('6.2　固件：埋断点 → 交权 → 命中回退', H2))
    S.append(code(esc(
        '; CMD_G  节选\n'
        '        cmp byte [EQFLAG],2  /  jne .g_nostart   ; 有 "=地址" 才改 IP/CS\n'
        '        and word [R_FL],0FEFFh                  ; 清 TF（连续运行不该带单步）\n'
        '        mov word [STEPCNT],0 / mov byte [PFLAG],0\n'
        '.g_loop: mov ax,[si]                            ; 断点线性地址\n'
        '        mov al,[bx] / mov [BRKOLD+bp],al        ; 1) 先存原字节（可能不是 0CCh）\n'
        '        mov byte [bx],0CCh                      ; 2) 埋 INT3\n'
        '        cmp byte [bx],0CCh / jne .g_bad          ; 3) 回读确认真的写进去了（ROM 写不进）\n'
        '        inc word [BRKCNT]                       ; 4) 记入断点表\n'
        '.g_run: jmp RESUME                              ; 交权\n'
        '\n'
        '; TRAP_INT3 → TRAP_STUB 3 → TRAP_SAVE，然后:\n'
        '        mov ax,[R_IP] / dec ax / mov dx,[R_CS] / call LIN16 / call FIND_BRK\n'
        '        jc .ts_brk_n / dec word [R_IP]           ; 确认是本程序埋的点 → IP 回退 1 字节\n'
        '        ; 否则 IP 保持（用户在程序里自己写了 INT3 的情况）')))
    S.append(P('6.3　为什么必须先存原字节、必须回读、必须撤断点', H2))
    S.append(table(['机制', '不做会怎样'], [
        ['BRKOLD 保存原字节', '第二次在同一地址设断点会把 0CCh 当成原字节存起来，撤销后该处永久变成 0CCh'],
        ['写入后立即回读比较', 'ROM 区写不进（F000-FFFF），若不校验会以为断点设好了，程序永远停不下来'],
        ['TRAP_STOP 里 UNBRK_ALL', '若不撤，程序在断点处继续跑时又执行一次 0CCh，陷入死循环；同时保证 IDE 的 D 命令读到的是原始代码'],
        ['IP 回退 1', 'CPU 压栈的是断点<b>之后</b>的地址，不回退就会跳过 0CCh 处的原指令'],
        ['命中后确认 FIND_BRK', '程序自身可能就有 CD 03（INT3），不能无条件回退'],
    ], [56 * mm, 114 * mm]))
    S.append(P('6.4　P：一步越过 CALL/INT', H2))
    S.append(P('<font face="CNB">CMD_P</font> 不做真正的“步过”，而是<b>在返回地址上临时埋一个断点</b>，'
               '再让 CPU 连续运行——本质是把“步过”翻译成“跑到返回地址停下”：', BODY))
    S.append(code(esc(
        'mov ax,[R_IP] / mov dx,[R_CS] / call LIN16 / jc .p_single   ; 取当前指令首字节\n'
        'cmp al,0E8h → cx=3      ; CALL NEAR   (E8 rel16)\n'
        'cmp al,9Ah  → cx=5      ; CALL FAR    (9A off16 seg16)\n'
        'cmp al,0CDh → cx=2      ; INT n       (CD imm8)\n'
        'add bx,cx / mov [BRKLIN],bx / 存原字节 / 埋 0CCh / BRKCNT=1 / PFLAG=1 → RESUME\n'
        '; 不是这三种指令 → 退化成单步（STEPCNT=1, TF=1）')))
    S.append(P('6.5　运行中想停下来', H2))
    S.append(P('软件侧没有任何“停止”命令（G 执行期间板子不读串口）。可行的三条路：'
               '① 事先设断点；② 按板上 NMI 键（TRAP_NMI → CAUSE=2 → 回提示符，LED 全亮）；'
               '③ 拔插串口无效——必须物理按键。IDE 在 DoRun 失败时也会提示这一点。', BODY))

    # ============================================================ 7 变量
    S.append(P('7　这套机制依赖的固件变量', H1))
    S.append(table(['变量', '含义', '谁写'], [
        ['STATE', 'ST_MON=在监控 / ST_USER=在跑用户程序', 'CMD_LOOP 置 MON，RESUME 置 USER'],
        ['CAUSE', '停机原因 1=单步 2=NMI 3=INT3', 'TRAP_STUB'],
        ['STEPCNT', '还要单步几条', 'CMD_T 置 n；TRAP_STOP 递减'],
        ['PFLAG', '1=这次 INT3 是 P 埋的（应答文本改口）', 'CMD_P / TRAP_STOP 读取后清零'],
        ['IMG_SS / IMG_SP', '中断前的用户栈段与栈顶', 'TRAP_SAVE（SP= TMP_SP+24）'],
        ['REGS（12 字）', '寄存器映像，SHOW_REGS / R 命令都读写它', 'TRAP_SAVE / CMD_R'],
        ['BRKCNT / BRKLIN / BRKOLD', '断点个数、线性地址表、原字节表', 'CMD_G / CMD_P 埋；UNBRK_ALL 撤'],
        ['HEXSTART / HEXEND / TMP2', 'L 命令的地址范围与段基址', 'CMD_L'],
    ], [40 * mm, 82 * mm, 48 * mm]))
    S.append(P('一句话概括：<b>REGS 是“寄存器的影子”，用户栈上的 24 字节是“真实现场”，RESUME 负责影子→真身，'
               'TRAP_SAVE 负责真身→影子。</b>所有调试命令都只改影子，只有 RESUME 才把它变成 CPU 的真实状态。', BODY))

    # ============================================================ 8 排错
    S.append(P('8　故障排查对照表', H1))
    S.append(table(['症状', '定位点', '结论 / 处置'], [
        ['发命令没反应', 'Sync 两次超时', '波特率/线序/ROM 未烧；先手动发一个回车看有无 BDM&gt;'],
        ['R AX 1234 报参数错误', 'CMD_R 只取两个字符查表，"=" 被当参数', '用空格分隔，不带等号'],
        ['R FL 报参数错误', 'REGTAB 里标志字叫 FL', '写 R FL 0202，不要写 PSW/FLAGS'],
        ['T 之后 IP 没动', '应答里 IP=xxxx 未变', '看是否 “** 停机 **” 之前有 “单步” 字样；若停在中断里说明 TF 被用户程序清了'],
        ['G 停不下来', '断点地址写错 / 落在 ROM', 'G 会回 “断点设置失败: 该地址不可写”；改地址或按 NMI'],
        ['断点命中但停在下一句', 'IP 回退逻辑', '改了 R_IP 却没 dec 就会跳过原指令；确认 FIND_BRK 命中'],
        ['下载后首次单步就飞', 'org ≠ 装载基址', '两者必须一致，否则 lst 偏移 + 基址 算出的断点/箭头全错'],
        ['黄色箭头不出现', 'LineOfOffset 返回 -1', 'IP 不在任何有机器码的行：检查是否停在数据区/监控区'],
    ], [44 * mm, 50 * mm, 76 * mm]))

    # ============================================================ 9 时序
    S.append(P('9　四条命令的完整时序（串口字符级）', H1))
    S.append(code(esc(
        '下载      IDE: "L\\r"                        BDM: "\\r\\n请发送 Intel HEX 文件内容(ESC 中止)...\\r\\n"\n'
        '          IDE: ":10200000FA8CC8…XX\\r"        BDM: 原样回显该行 + "\\r\\n"      (每行一次)\n'
        '          IDE: ":00000001FF\\r"               BDM: "装载完成, 地址范围 2000-23B8" + "\\r\\nBDM>"\n'
        '          IDE: "D 2000 03B9\\r"               BDM: 每行 "2000: FA 8C C8 …" 共 16 字节 + "BDM>"\n'
        '\n'
        '复位      IDE: "R AX 0000\\r" …"R IP 2000\\r"  BDM: 每条回显 "AX=0000  " 等；最后 "R\\r" 回三行完整现场\n'
        '\n'
        '单步      IDE: "T\\r"                         BDM: (此刻无输出, CPU 在跑 1 条指令)\n'
        '                                              BDM: "\\r\\n** 停机 ** 单步\\r\\n" + 三行寄存器 + "BDM>"\n'
        '\n'
        '运行      IDE: "G =2000 2016\\r"              BDM: (长时间无输出)\n'
        '                                              BDM: "\\r\\n** 停机 ** 断点\\r\\n" + 三行寄存器 + "BDM>"\n'
        '\n'
        '急停      (按键)                              BDM: "\\r\\n** 停机 ** NMI 按键\\r\\n" + 三行寄存器 + "BDM>"')))
    S.append(P('注意“长命令短应答”的对称性：G 与 T 在交权之后到停机之前完全不输出，'
               'IDE 的 180 秒超时就是为这段静默准备的；而 L 是“长命令长应答”，逐行等回显，'
               '一旦某行没回显就会卡住——所以 LoadHex 给每行 2500ms 超时并在异常时强制 ESC。', BODY))

    doc.build(S)
    print('OK', OUT, os.path.getsize(OUT), 'bytes')


if __name__ == '__main__':
    build()
