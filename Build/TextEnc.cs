using System;
using System.IO;
using System.Text;

namespace BdmIde
{
    /// <summary>文本文件编码探测: 有 BOM 认 BOM, 无 BOM 先按严格 UTF-8 试, 失败回退 GBK</summary>
    public static class TextEnc
    {
        public static Encoding Auto(string path)
        {
            var head = new byte[4];
            int n;
            try
            {
                using (var fs = File.OpenRead(path)) n = fs.Read(head, 0, 4);
            }
            catch { return Encoding.GetEncoding(936); }

            if (n >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return new UTF8Encoding(true);
            if (n >= 2 && head[0] == 0xFF && head[1] == 0xFE) return Encoding.Unicode;
            if (n >= 2 && head[0] == 0xFE && head[1] == 0xFF) return Encoding.BigEndianUnicode;
            if (n >= 2 && head[0] == 0x3B && head[1] == 0x00) return Encoding.Unicode;   // "; " 宽字符

            try
            {
                byte[] all = File.ReadAllBytes(path);
                new UTF8Encoding(false, true).GetString(all);
                return new UTF8Encoding(false);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(936);
            }
            catch { return Encoding.GetEncoding(936); }
        }
    }
}
