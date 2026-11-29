using System.Buffers.Binary;

namespace XinSpect.Tests;

internal static class TpmWireFixture
{
    // TPM Part 3 PCR_Read: 10-byte header, counter, selection list, digest list.
    // Literal independent of the decoder. PCR0/SHA256, counter 0x42, one 32-byte digest.
    internal static byte[] Pcr(byte[] digest, uint pcr = 0, ushort alg = 0x000B)
    {
        var prefix = Convert.FromHexString("80010000003E000000000000004200000001000B03010000000000010020");
        var bytes = prefix.Concat(digest).ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(2), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(18), alg);
        bytes.AsSpan(21, 3).Clear();
        bytes[21 + pcr / 8] = (byte)(1 << (int)(pcr % 8));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(28), (ushort)digest.Length);
        return bytes;
    }
    internal static byte[] Reply(byte[] digest, byte[] command)
    {
        ushort alg = BinaryPrimitives.ReadUInt16BigEndian(command.AsSpan(14));
        uint pcr = (uint)Enumerable.Range(0, 24).Single(i => (command[17 + i / 8] & (1 << (i % 8))) != 0);
        // Fill the requested bank; the supplied digest is a deterministic fixture seed.
        int length = alg == 4 ? 20 : alg == 12 ? 48 : 32;
        var value = Enumerable.Range(0, length).Select(i => digest.Length == 0 ? (byte)0 : digest[i % digest.Length]).ToArray();
        return Pcr(value, pcr, alg);
    }
}
