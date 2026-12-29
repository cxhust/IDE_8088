using System;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;

namespace BdmIde
{
    /// <summary>真实串口: 9600-8N1, 与 BDM 监控程序对话</summary>
    public sealed class SerialMonitor : IMonitor
    {
        private readonly SerialPort _sp = new SerialPort();
        private readonly Encoding _enc = Encoding.GetEncoding(936);   // GBK, 板上中文是 GBK
        private readonly byte[] _buf = new byte[1024];
        private bool _needAbort;                                      // 上次把板子留在了 HEX 接收态

        public bool IsOpen { get { return _sp.IsOpen; } }

        public string Name
        {
            get { return _sp.IsOpen ? string.Format("{0} {1}", _sp.PortName, _sp.BaudRate) : "未连接"; }
        }

        public void Open(string portName, int baud)
        {
            if (_sp.IsOpen) _sp.Close();
            _sp.PortName = portName;
            _sp.BaudRate = baud;
            _sp.DataBits = 8;
            _sp.Parity = Parity.None;
            _sp.StopBits = StopBits.One;
            _sp.Handshake = Handshake.None;
            _sp.DtrEnable = true;
            _sp.RtsEnable = true;
            _sp.ReadTimeout = 400;
            _sp.WriteTimeout = 3000;
            _sp.Open();
            _sp.DiscardInBuffer();
            _sp.DiscardOutBuffer();
            _needAbort = false;
        }

        public void Close()
        {
            try { if (_sp.IsOpen) _sp.Close(); }
            catch { /* 端口已被拔掉 */ }
        }

        public void Dispose() { Close(); _sp.Dispose(); }

        /// <summary>同步到提示符: 板子可能在等输入, 也可能刚打过 BDM> 没人读</summary>
        public string Sync(int timeoutMs)
        {
            if (_needAbort) AbortPending(null);
            for (int i = 0; i < 2; i++)
            {
                Drain(60);
                _sp.Write("\r");
                try { return ReadUntil(MonitorText.Prompt, timeoutMs / 2); }
                catch (TimeoutException) { }
            }
            throw new TimeoutException("串口无应答。检查: 波特率 9600、板子是否已复位、" +
                                       "监控程序是否已烧进 ROM。");
        }

        public string Execute(string command, int timeoutMs)
        {
            if (_needAbort) AbortPending(null);
            Drain(80);
            _sp.Write(command + "\r");
            return ReadUntil(MonitorText.Prompt, timeoutMs);
        }

        public void WriteRaw(string text)
        {
            _sp.Write(text);
        }

        /// <summary>
        /// L 命令下载: 握手 -> 逐行发送并等回显 -> EOF 记录 -> 等提示符。
        /// 返回整段往返文本(含回显), 供上层做错误判定与日志。
        /// </summary>
        public string LoadHex(string[] hexLines, int lineDelayMs, Action<int, int> progress)
        {
            var trace = new StringBuilder();

            if (_needAbort) AbortPending(trace);
            Sync(3000);                                   // 先确认板子在 BDM> 提示符
            trace.Append("[sync ok]").Append("\r\n");

            Drain(120);
            _sp.Write("L\r");
            string go;
            try
            {
                go = ReadUntil("中止", 5000);              // "请发送 Intel HEX 文件内容(ESC 中止)..."
            }
            catch (TimeoutException ex)
            {
                _needAbort = true;
                AbortPending(trace);
                throw new TimeoutException(
                    "L 命令没有回应 \"请发送 Intel HEX 文件内容\"。已自动发 ESC 中止, 板子应已回到 BDM> 提示符。" +
                    "\r\n收到的原始内容: " + ex.Message);
            }
            trace.Append(go);

            for (int i = 0; i < hexLines.Length; i++)
            {
                _sp.Write(hexLines[i] + "\r");
                string echo = ReadLine(2500);
                trace.Append(echo);
                if (echo.IndexOf("HEX 记录错误", StringComparison.Ordinal) >= 0)
                {
                    _needAbort = true;
                    throw new IOException(string.Format(
                        "第 {0} 行被监控程序判为 HEX 记录错误(行长 {1} 字符, 上限 60)。\r\n出错行: {2}",
                        i + 1, hexLines[i].Length, hexLines[i]));
                }
                if (lineDelayMs > 0) Thread.Sleep(lineDelayMs);
                if (progress != null) progress(i + 1, hexLines.Length);
            }

            _sp.Write(":00000001FF\r");                    // 结束记录
            string tail = ReadUntil(MonitorText.Prompt, 8000);
            trace.Append(tail);

            int at = tail.IndexOf("HEX 记录错误", StringComparison.Ordinal);
            if (at >= 0) _needAbort = true;
            SaveTrace(trace.ToString());
            return trace.ToString();
        }

        /// <summary>把板子从 "等 HEX 行" 状态拉回提示符: 发 ESC, 再发一个空行</summary>
        private void AbortPending(StringBuilder trace)
        {
            try
            {
                Drain(80);
                _sp.Write(((char)27).ToString());         // ESC
                Thread.Sleep(120);
                Drain(120);
                _sp.Write("\r");                           // 空命令行, 让它重印 BDM>
                Thread.Sleep(120);
                Drain(200);
                _needAbort = false;
                if (trace != null) trace.Append("[ESC 中止, 已回提示符]").Append("\r\n");
            }
            catch { /* 端口没了就随它 */ }
        }

        private void Drain(int quietMs)
        {
            var sw = Stopwatch.StartNew();
            int idle = 0;
            while (sw.ElapsedMilliseconds < quietMs + quietMs)
            {
                if (_sp.BytesToRead > 0)
                {
                    int n = Math.Min(_sp.BytesToRead, _buf.Length);
                    _sp.Read(_buf, 0, n);
                    idle = 0;
                }
                else
                {
                    idle += 10;
                    if (idle >= quietMs) return;
                    Thread.Sleep(10);
                }
            }
        }

        /// <summary>
        /// 读到终止串就返回。注意用 Contains 而不是 EndsWith:
        /// 板上提示串后面一定跟着 CRLF, 用 EndsWith 会永远匹配不上(实测踩过)。
        /// </summary>
        private string ReadUntil(string terminator, int timeoutMs)
        {
            var sb = new StringBuilder();
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                int n = 0;
                try { n = _sp.BytesToRead; } catch { break; }
                if (n > 0)
                {
                    int got = _sp.Read(_buf, 0, Math.Min(n, _buf.Length));
                    if (got > 0)
                    {
                        sb.Append(_enc.GetString(_buf, 0, got));
                        if (sb.ToString().IndexOf(terminator, StringComparison.Ordinal) >= 0)
                            return sb.ToString();
                    }
                }
                else
                {
                    Thread.Sleep(3);
                }
            }
            throw new TimeoutException(string.Format(
                "等待 \"{0}\" 超时({1} ms)。已收到:\r\n{2}", terminator, timeoutMs,
                Escape(sb.ToString())));
        }

        private string ReadLine(int timeoutMs)
        {
            var sb = new StringBuilder();
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                int n = 0;
                try { n = _sp.BytesToRead; } catch { break; }
                if (n > 0)
                {
                    int got = _sp.Read(_buf, 0, Math.Min(n, _buf.Length));
                    if (got > 0)
                    {
                        sb.Append(_enc.GetString(_buf, 0, got));
                        if (sb.ToString().IndexOf('\n') >= 0) return sb.ToString();
                    }
                }
                else Thread.Sleep(2);
            }
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            return s.Replace("\r", "\\r").Replace("\n", "\\n\r\n");
        }

        /// <summary>把整段往返原文落到 %APPDATA%\BdmIde\last-download.log, 出问题直接看这个文件</summary>
        private static void SaveTrace(string text)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BdmIde");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "last-download.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + Escape(text),
                    new UTF8Encoding(true));
            }
            catch { /* 写不了就算了 */ }
        }
    }
}
