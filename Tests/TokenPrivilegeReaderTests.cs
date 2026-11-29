using System;
using System.Runtime.InteropServices;
using Xunit;

namespace XinSpect.Tests;

public sealed class TokenPrivilegeReaderTests
{
    [Fact]
    public void VariableBufferQuery接受預期的ERROR_INSUFFICIENT_BUFFER()
    {
        int calls = 0;
        int observed = 0;
        bool Query(IntPtr _, int __, IntPtr buffer, uint size, out uint needed)
        {
            calls++;
            needed = sizeof(int);
            if (buffer == IntPtr.Zero || size == 0) return false;
            Marshal.WriteInt32(buffer, 0x12345678);
            return true;
        }

        bool read = TokenPrivilegeReader.TryGetVariableTokenInfo(
            IntPtr.Zero, 25, (buffer, length) =>
            {
                Assert.Equal((uint)sizeof(int), length);
                observed = Marshal.ReadInt32(buffer);
            }, Query, () => 122);

        Assert.True(read);
        Assert.Equal(2, calls);
        Assert.Equal(0x12345678, observed);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(122)]
    public void VariableBufferQuery拒絕非預期或零長度失敗(int error)
    {
        bool Query(IntPtr _, int __, IntPtr ___, uint ____, out uint needed)
        {
            needed = error == 122 ? 0u : 8u;
            return false;
        }

        Assert.False(TokenPrivilegeReader.TryGetVariableTokenInfo(
            IntPtr.Zero, 25, (_, _) => throw new InvalidOperationException(), Query, () => error));
    }
}
