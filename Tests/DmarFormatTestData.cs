using System;
using System.Collections.Generic;
using System.Linq;

namespace XinSpect.Tests;

/// <summary>固定 wire layout；不呼叫被測 parser 來產生長度、offset 或 scope 身份。</summary>
internal static class DmarFormatTestData
{
    internal static byte[] Build(byte width, byte flags, params byte[][] structures)
    {
        var table = new byte[48 + structures.Sum(s => s.Length)];
        "DMAR"u8.CopyTo(table);
        BitConverter.GetBytes((uint)table.Length).CopyTo(table, 4);
        table[8] = 1;
        "TESTID"u8.CopyTo(table.AsSpan(10));
        table[36] = width;
        table[37] = flags;
        int p = 48;
        foreach (var structure in structures)
        {
            structure.CopyTo(table, p);
            p += structure.Length;
        }
        Checksum(table);
        return table;
    }

    internal static void Checksum(byte[] table)
    {
        table[9] = 0;
        table[9] = unchecked((byte)(0 - table.Sum(b => (int)b)));
    }

    internal static void WriteHeader(byte[] data, ushort type, ushort length)
    {
        BitConverter.GetBytes(type).CopyTo(data, 0);
        BitConverter.GetBytes(length).CopyTo(data, 2);
    }

    internal static byte[] Scope(byte type, byte bus, params (byte Device, byte Function)[] path)
    {
        var scope = new byte[6 + path.Length * 2];
        scope[0] = type;
        scope[1] = checked((byte)scope.Length);
        scope[5] = bus;
        for (int i = 0; i < path.Length; i++)
        {
            scope[6 + i * 2] = path[i].Device;
            scope[7 + i * 2] = path[i].Function;
        }
        return scope;
    }

    private static byte[] Container(ushort type, int fixedLength, ushort segment, byte[][] scopes)
    {
        var data = new byte[fixedLength + scopes.Sum(s => s.Length)];
        WriteHeader(data, type, checked((ushort)data.Length));
        BitConverter.GetBytes(segment).CopyTo(data, 6);
        int p = fixedLength;
        foreach (var scope in scopes) { scope.CopyTo(data, p); p += scope.Length; }
        return data;
    }

    internal static byte[] Drhd(byte flags, ushort segment, ulong registerBase, params byte[][] scopes)
    {
        var data = Container(0, 16, segment, scopes);
        data[4] = flags;
        BitConverter.GetBytes(registerBase).CopyTo(data, 8);
        return data;
    }

    internal static byte[] Rmrr(ushort segment, ulong baseAddress, ulong limit, params byte[][] scopes)
    {
        var data = Container(1, 24, segment, scopes);
        BitConverter.GetBytes(baseAddress).CopyTo(data, 8);
        BitConverter.GetBytes(limit).CopyTo(data, 16);
        return data;
    }

    internal static byte[] Atsr(byte flags, ushort segment, params byte[][] scopes)
    {
        var data = Container(2, 8, segment, scopes);
        data[4] = flags;
        return data;
    }
}
