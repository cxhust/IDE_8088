using System;

namespace BdmIde
{
    /// <summary>
    /// 监控程序通信抽象: 串口实现 + 演示实现。
    /// 语义: 每条命令都以 "BDM>" 提示符结尾。
    /// </summary>
    public interface IMonitor : IDisposable
    {
        bool IsOpen { get; }

        /// <summary>显示名, 例如 "COM3 9600" 或 "演示模式"</summary>
        string Name { get; }

        void Open(string portName, int baud);

        void Close();

        /// <summary>发一条命令并读到提示符, 返回含回显的完整应答</summary>
        string Execute(string command, int timeoutMs);

        /// <summary>
        /// 用 L 命令下载 Intel HEX。lines 里只有数据行(不含结束记录),
        /// 结束记录由本方法补发。返回 L 命令的收尾应答。
        /// </summary>
        string LoadHex(string[] hexLines, int lineDelayMs, Action<int, int> progress);

        /// <summary>不带提示符的裸发送(用于逐行喂 HEX)</summary>
        void WriteRaw(string text);
    }
}
