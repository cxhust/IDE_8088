// 打印 BL2000 IDE 生成的 Intel HEX 行, 供仿真器验证
using System;
using System.IO;
using BdmIde;

internal static class HexOf
{
    private static void Main(string[] a)
    {
        byte[] bin = File.ReadAllBytes(a[0]);
        ushort baseAddr = Convert.ToUInt16(a[1], 16);
        string[] lines = IntelHex.ToLines(bin, baseAddr, 16);
        foreach (string l in lines) Console.WriteLine(l);
        Console.WriteLine("count=" + lines.Length + " maxlen=" + MaxLen(lines));
    }

    private static int MaxLen(string[] ls)
    {
        int m = 0;
        foreach (string s in ls) if (s.Length > m) m = s.Length;
        return m;
    }
}
