using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BdmIde
{
    /// <summary>Intel HEX 文本生成/解析</summary>
    public static class IntelHex
    {
        /// <summary>
        /// 生成数据记录（不含 :00000001FF 结束记录）。
        /// 每行缺省 16 字节 → 44 个字符，远小于 BDM 的行缓冲 60 字符上限。
        /// </summary>
        public static string[] ToLines(byte[] data, int baseAddr, int bytesPerLine)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (bytesPerLine < 1 || bytesPerLine > 32) bytesPerLine = 16;

            var list = new List<string>();
            int pos = 0;
            while (pos < data.Length)
            {
                int n = Math.Min(bytesPerLine, data.Length - pos);
                int addr = (baseAddr + pos) & 0xFFFF;
                list.Add(Record(addr, data, pos, n, 0));
                pos += n;
            }
            return list.ToArray();
        }

        /// <summary>拼一条记录: :LLAAAATT + 数据 + 校验和</summary>
        public static string Record(int addr, byte[] data, int offset, int len, int type)
        {
            var sb = new StringBuilder(len * 2 + 11);
            int sum = len + ((addr >> 8) & 0xFF) + (addr & 0xFF) + type;

            sb.Append(':');
            sb.Append(len.ToString("X2"));
            sb.Append((addr & 0xFFFF).ToString("X4"));
            sb.Append(type.ToString("X2"));
            for (int i = 0; i < len; i++)
            {
                byte b = data[offset + i];
                sb.Append(b.ToString("X2"));
                sum += b;
            }
            sb.Append(((byte)(0x100 - (sum & 0xFF))).ToString("X2"));
            return sb.ToString();
        }

        public const string EofRecord = ":00000001FF";

        /// <summary>解析一条记录, 返回 false 表示格式或校验错</summary>
        public static bool TryParse(string line, out int addr, out int type,
                                    out byte[] data, out string error)
        {
            addr = 0; type = -1; data = null; error = null;
            if (string.IsNullOrEmpty(line)) { error = "空行"; return false; }
            line = line.Trim();
            if (line.Length < 11 || line[0] != ':') { error = "缺少冒号或长度不足"; return false; }

            int len, sum;
            if (!TryHex(line.Substring(1, 2), out len)) { error = "长度字段非法"; return false; }
            if (!TryHex(line.Substring(3, 4), out addr)) { error = "地址字段非法"; return false; }
            if (!TryHex(line.Substring(7, 2), out type)) { error = "类型字段非法"; return false; }
            if (line.Length != 11 + len * 2) { error = "记录长度与声明不符"; return false; }

            sum = len + ((addr >> 8) & 0xFF) + (addr & 0xFF) + type;
            data = new byte[len];
            for (int i = 0; i < len; i++)
            {
                int b;
                if (!TryHex(line.Substring(9 + i * 2, 2), out b)) { error = "数据字段非法"; return false; }
                data[i] = (byte)b;
                sum += b;
            }
            int cks;
            if (!TryHex(line.Substring(9 + len * 2, 2), out cks)) { error = "校验和字段非法"; return false; }
            if (((sum + cks) & 0xFF) != 0) { error = "校验和错误"; return false; }
            return true;
        }

        private static bool TryHex(string s, out int v)
        {
            return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>把 HEX 文本还原成 (地址, 字节) 列表, 用于回读校验</summary>
        public static List<KeyValuePair<int, byte[]>> ParseText(string hexText)
        {
            var list = new List<KeyValuePair<int, byte[]>>();
            int seg = 0;
            foreach (string raw in (hexText ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                int addr, type; byte[] d; string err;
                if (!TryParse(raw, out addr, out type, out d, out err)) continue;
                if (type == 1) break;
                if (type == 2) { seg = (d[0] << 8 | d[1]) << 4; continue; }
                if (type == 4) { continue; }             // 扩展线性地址, 64KB 内用不到
                if (type == 0 && d.Length > 0)
                    list.Add(new KeyValuePair<int, byte[]>(addr + seg, d));
            }
            return list;
        }
    }
}
