using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Managed fake-channel fixtures only: never creates RawDeviceChannel or opens hardware.</summary>
public sealed class DriverResponseValidationTests
{
    private const string PrivateMarker = "private-driver-fixture-C:/secret/11111111-2222-3333-4444-555555555555";
    private const ulong Address = 0xFED10004;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QueryInfoRequiresExactlyTheCompleteContractReply(bool mmio)
    {
        foreach (int bytes in new[] { -1, 0, 12, 23, 25, int.MaxValue })
        {
            var channel = new FakeChannel { QueryBytes = bytes };
            using var reader = new ReaderHarness(mmio, () => channel);
            Assert.False(reader.Available);
            Assert.Contains("QUERY_INFO", reader.Reason);
            Assert.Contains("長度不符", reader.Reason);
            Assert.Null(reader.Read());
            Assert.False(reader.Available);
            Assert.Equal(1, channel.OpenCalls);
            Assert.Equal(1, channel.QueryCalls);
            Assert.Equal(0, channel.DataCalls);
            Assert.Equal(1, channel.DisposeCalls);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FactoryOpenAndQueryExceptionsBecomeCachedFailureWithoutLosingOwnedChannels(bool mmio)
    {
        foreach (string stage in new[] { "factory", "null-factory", "open", "query" })
        {
            var channel = new FakeChannel { ThrowAt = stage };
            int factories = 0;
            using var reader = new ReaderHarness(mmio, () =>
            {
                factories++;
                if (stage == "factory") throw new Win32Exception(5, PrivateMarker);
                return stage == "null-factory" ? null! : channel;
            });
            Assert.False(reader.Available);
            string? reason = reader.Reason;
            Assert.False(string.IsNullOrWhiteSpace(reason));
            Assert.Contains("握手失敗", reason);
            Assert.DoesNotContain(PrivateMarker, reason);
            Assert.False(reader.Available);
            Assert.Null(reader.Read());
            Assert.Equal(reason, reader.LastFailure);
            Assert.Equal(reason, reader.Reason);
            Assert.Equal(1, factories);
            Assert.Equal(stage is "factory" or "null-factory" ? 0 : 1, channel.DisposeCalls);
            Assert.Equal(0, channel.DataCalls);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedOpenQueryAndContractChecksReleaseOnceAndKeepPrimaryAndCleanupReasons(bool mmio)
    {
        foreach (string failure in new[] { "open-false", "query-false", "magic", "feature", "counts" })
        {
            var channel = new FakeChannel
            {
                OpenResult = failure != "open-false", OpenError = 5,
                QueryResult = failure != "query-false", QueryError = 87,
                Magic = failure == "magic" ? 0u : XsRegProbeContract.Magic,
                Features = failure == "feature" ? 0u : 3u,
                MsrExact = failure == "counts" ? 1u : (uint)XsRegProbeContract.MsrAllow.Count,
                DisposeThrows = true,
            };
            using var reader = new ReaderHarness(mmio, () => channel);
            Assert.False(reader.Available);
            string? reason = reader.Reason;
            string primary = failure switch
            {
                "open-false" => "管理員", "query-false" => "QUERY_INFO", "magic" => "握手不符",
                "feature" => "未提供", _ => "允許清單筆數",
            };
            Assert.Contains(primary, reason);
            Assert.Contains("關閉未接管通道失敗", reason);
            Assert.Contains(nameof(IOException), reason);
            Assert.DoesNotContain(PrivateMarker, reason);
            Assert.Null(reader.Read());
            Assert.Equal(reason, reader.LastFailure);
            reader.Dispose();
            Assert.Equal(1, channel.DisposeCalls);
            Assert.Equal(0, channel.DataCalls);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessfulOwnershipAndDisposeAreTerminalIncludingThrowingDispose(bool mmio)
    {
        foreach (bool disposeThrows in new[] { false, true })
        {
            var channel = new FakeChannel { DisposeThrows = disposeThrows };
            int factories = 0;
            using var reader = new ReaderHarness(mmio, () => { factories++; return channel; });
            Assert.True(reader.Available);
            Assert.True(reader.Available);
            Assert.Null(reader.Reason);
            Assert.NotNull(reader.Read()); // A complete all-zero result remains legitimate.
            Assert.Equal(0, channel.DisposeCalls);
            if (disposeThrows) Assert.Throws<IOException>(() => reader.Dispose());
            else reader.Dispose();
            reader.Dispose();
            Assert.False(reader.Available);
            Assert.Contains("已釋放", reader.Reason);
            Assert.Null(reader.Read());
            Assert.Equal(1, factories);
            Assert.Equal(1, channel.QueryCalls);
            Assert.Equal(1, channel.DataCalls);
            Assert.Equal(1, channel.DisposeCalls);
        }

        int unopenedFactories = 0;
        using var unopened = new ReaderHarness(mmio, () => { unopenedFactories++; return new FakeChannel(); });
        unopened.Dispose();
        Assert.False(unopened.Available);
        Assert.Null(unopened.Read());
        Assert.Equal(0, unopenedFactories);
    }

    [Fact]
    public void MsrTruncationRejectsTheWholeBatchAndPreservesRequestedIdentities()
    {
        uint[] requested = [0xCE, 0x3A];
        foreach (int bytes in new[] { -1, 0, 8, 24, 39, 41 })
        {
            var channel = new FakeChannel { DataBytes = bytes };
            using var reader = new DriverMsrReader(() => channel);
            var results = reader.ReadMsrList(requested);
            Assert.Equal(requested, results.Select(r => r.Msr).ToArray());
            Assert.All(results, r =>
            {
                Assert.False(r.IsSuccess);
                Assert.Null(r.Value);
                Assert.Equal(DriverMsrResult.StatusInvalidParameter, r.Status);
                Assert.Contains("回應長度不符", r.FailReason);
            });
            Assert.Contains("READ_MSR_LIST", reader.LastFailReason);
            Assert.Equal(1, channel.DataCalls);
        }
    }

    [Fact]
    public void MsrIdentityMismatchRejectsOnlyThatSlotAndNeverReassignsReturnedValues()
    {
        var channel = new FakeChannel { ReturnedMsr = (slot, msr) => slot == 0 ? 0x3Au : msr };
        using var reader = new DriverMsrReader(() => channel);
        var results = reader.ReadMsrList(0xCE, 0x3A);
        Assert.Equal(0xCEu, results[0].Msr);
        Assert.False(results[0].IsSuccess);
        Assert.Null(results[0].Value);
        Assert.Equal(DriverMsrResult.StatusInvalidParameter, results[0].Status);
        Assert.Contains("MSR 不符", results[0].FailReason);
        Assert.Equal(0x3Au, results[1].Msr);
        Assert.True(results[1].IsSuccess);
        Assert.Equal(0ul, results[1].Value);
        Assert.Null(reader.ReadMsr(0xCE));
        Assert.Contains("MSR 不符", reader.LastFailReason);

        using var swapped = new DriverMsrReader(() => new FakeChannel
        {
            ReturnedMsr = (slot, _) => slot == 0 ? 0x3Au : 0xCEu,
        });
        Assert.All(swapped.ReadMsrList(0xCE, 0x3A), r => { Assert.False(r.IsSuccess); Assert.Null(r.Value); });
    }

    [Fact]
    public void CompleteMsrZeroStatusFailureDuplicatesAndAutomaticChunkingRemainValid()
    {
        var channel = new FakeChannel();
        using var reader = new DriverMsrReader(() => channel);
        var mixed = reader.ReadMsrList(0xCE, 0xCE, 0x3B);
        Assert.Equal(new uint[] { 0xCE, 0xCE, 0x3B }, mixed.Select(r => r.Msr).ToArray());
        Assert.All(mixed.Take(2), r => { Assert.True(r.IsSuccess); Assert.Equal(0ul, r.Value); });
        Assert.False(mixed[2].IsSuccess);
        Assert.Null(mixed[2].Value);
        Assert.Equal(DriverMsrResult.StatusAccessDenied, mixed[2].Status);
        uint[] requested = Enumerable.Range(0, 65).Select(i => (uint)(0x400 + i)).ToArray();
        var chunked = reader.ReadMsrList(requested);
        Assert.Equal(requested, chunked.Select(r => r.Msr).ToArray());
        Assert.All(chunked, r => { Assert.True(r.IsSuccess); Assert.Equal(0ul, r.Value); });
        Assert.Equal(new[] { 3, 64, 1 }, channel.MsrRequests.Select(a => a.Length).ToArray());
    }

    [Fact]
    public void PlatformSecurityFactsDoNotPublishTruncatedOrMismatchedMsrBytes()
    {
        foreach (var channel in new[]
        {
            new FakeChannel { DataBytes = 0 },
            new FakeChannel { ReturnedMsr = (_, _) => 0u },
        })
        {
            using var reader = new DriverMsrReader(() => channel);
            var facts = PlatformSecurityMsrService.Collect(reader, DateTimeOffset.UnixEpoch);
            Assert.All(facts, fact =>
            {
                Assert.Equal(FactAvailability.ReadError, fact.Availability);
                Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
                Assert.Null(fact.NumericValue);
                Assert.Contains("READ_MSR_LIST", fact.UnavailableReason);
            });
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(13)]
    public void MmioRejectsMissingHeaderOrPayloadEvenWhenTheAllocatedBufferLooksComplete(int bytes)
    {
        var channel = new FakeChannel { DataBytes = bytes };
        using var reader = new DriverMmioReader(() => channel);
        Assert.Null(reader.ReadBlock(Address, 4));
        Assert.Contains("READ_MMIO", reader.LastFailReason);
        Assert.Equal(1, channel.DataCalls);
        Assert.True(reader.Available); // A failed read does not silently replace the backend.
    }

    [Fact]
    public void CompleteMmioZeroAndExistingNtStatusAndDeclaredLengthPoliciesArePreserved()
    {
        using (var zero = new DriverMmioReader(() => new FakeChannel()))
            Assert.Equal(new byte[4], zero.ReadBlock(Address, 4));
        using (var informational = new DriverMmioReader(() => new FakeChannel { MmioStatus = 0x40000000 }))
            Assert.Equal(new byte[4], informational.ReadBlock(Address, 4));
        using (var denied = new DriverMmioReader(() => new FakeChannel { MmioStatus = 0xC0000022, DataBytes = 8 }))
        {
            Assert.Null(denied.ReadBlock(Address, 4));
            Assert.Contains("C0000022", denied.LastFailReason);
        }
        foreach (uint got in new[] { 0u, 3u, 5u, uint.MaxValue })
        {
            using var mismatch = new DriverMmioReader(() => new FakeChannel { MmioGot = got });
            Assert.Null(mismatch.ReadBlock(Address, 4));
            Assert.Contains("取回", mismatch.LastFailReason);
        }
    }

    [Fact]
    public void TruncatedPrimaryStillFallsBackWithinTheSameAuthorizedSourceRegion()
    {
        var channel = new FakeChannel { DataBytes = 11 };
        var primary = new DriverMmioReader(() => channel);
        var backup = new BackupMmio();
        var selected = MmioBackendSelector.Select(() => primary, () => backup,
            readMode: () => KernelBackendMode.UniversalAllowed);
        using var lifetime = Assert.IsAssignableFrom<IDisposable>(selected);
        var bounded = MmioRegionAccess.Bind(selected, 0xFED10000, 0x88, "PCI SPIBAR fixture");
        Assert.Equal(new byte[] { 0x5A, 0x5A, 0x5A, 0x5A }, bounded.ReadBlock(Address, 4));
        Assert.Equal((Address, 4), Assert.Single(backup.Reads));
        Assert.Equal(1, channel.DataCalls);
        Assert.Null(bounded.ReadBlock(0xFED10088, 4));
        Assert.Single(backup.Reads);
        Assert.Equal(1, channel.DataCalls);
    }

    private sealed class ReaderHarness : IDisposable
    {
        private readonly DriverMsrReader? _msr;
        private readonly DriverMmioReader? _mmio;
        public ReaderHarness(bool mmio, Func<IRawDeviceChannel> factory)
        {
            if (mmio) _mmio = new DriverMmioReader(factory);
            else _msr = new DriverMsrReader(factory);
        }
        public bool Available => _msr?.Available ?? _mmio!.Available;
        public string? Reason => _msr is not null ? _msr.UnavailableReason : _mmio!.UnavailableReason;
        public string? LastFailure => _msr is not null ? _msr.LastFailReason : _mmio!.LastFailReason;
        public object? Read() => _msr is not null ? (object?)_msr.ReadMsr(0xCE) : _mmio!.ReadBlock(Address, 4);
        public void Dispose() { _msr?.Dispose(); _mmio?.Dispose(); }
    }

    private sealed class FakeChannel : IRawDeviceChannel
    {
        public bool OpenResult { get; init; } = true;
        public int OpenError { get; init; }
        public bool QueryResult { get; init; } = true;
        public int QueryError { get; init; }
        public int? QueryBytes { get; init; }
        public int? DataBytes { get; init; }
        public uint Magic { get; init; } = XsRegProbeContract.Magic;
        public uint Features { get; init; } = XsRegProbeContract.FeatureMsrRead | XsRegProbeContract.FeatureMmioRead;
        public uint MsrExact { get; init; } = (uint)XsRegProbeContract.MsrAllow.Count;
        public uint MmioStatus { get; init; }
        public uint? MmioGot { get; init; }
        public Func<int, uint, uint>? ReturnedMsr { get; init; }
        public string? ThrowAt { get; init; }
        public bool DisposeThrows { get; init; }
        public int OpenCalls { get; private set; }
        public int QueryCalls { get; private set; }
        public int DataCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public List<uint[]> MsrRequests { get; } = new();

        public bool TryOpen(string path, out int error)
        {
            OpenCalls++;
            Assert.Equal(XsRegProbeContract.DevicePath, path);
            if (ThrowAt == "open") throw new InvalidOperationException(PrivateMarker);
            error = OpenError;
            return OpenResult;
        }

        public bool TryIoctl(uint code, byte[]? input, byte[] output, out int bytes, out int error)
        {
            error = 0;
            if (code == XsRegProbeContract.IoctlQueryInfo)
            {
                QueryCalls++;
                if (ThrowAt == "query") throw new OperationCanceledException(PrivateMarker);
                BitConverter.GetBytes(Magic).CopyTo(output, 0);
                BitConverter.GetBytes(XsRegProbeContract.IoctlVersion).CopyTo(output, 4);
                BitConverter.GetBytes(Features).CopyTo(output, 8);
                BitConverter.GetBytes(MsrExact).CopyTo(output, 12);
                BitConverter.GetBytes(1u).CopyTo(output, 16);
                BitConverter.GetBytes((uint)XsRegProbeContract.MmioAllow.Length).CopyTo(output, 20);
                bytes = QueryBytes ?? 24;
                error = QueryError;
                return QueryResult;
            }
            DataCalls++;
            if (code == XsRegProbeContract.IoctlReadMsrList)
            {
                input!.CopyTo(output, 0);
                int count = BitConverter.ToInt32(input, 0);
                var requested = new uint[count];
                for (int i = 0; i < count; i++)
                {
                    int slot = 8 + i * 16;
                    uint msr = requested[i] = BitConverter.ToUInt32(input, slot);
                    BitConverter.GetBytes(ReturnedMsr?.Invoke(i, msr) ?? msr).CopyTo(output, slot);
                    BitConverter.GetBytes(XsRegProbeContract.MsrAllowed(msr) ? 0u : DriverMsrResult.StatusAccessDenied).CopyTo(output, slot + 4);
                    BitConverter.GetBytes(0ul).CopyTo(output, slot + 8);
                }
                MsrRequests.Add(requested);
            }
            else
            {
                Assert.Equal(XsRegProbeContract.IoctlReadMmio, code);
                BitConverter.GetBytes(MmioStatus).CopyTo(output, 0);
                BitConverter.GetBytes(MmioGot ?? (uint)BitConverter.ToInt32(input!, 8)).CopyTo(output, 4);
            }
            bytes = DataBytes ?? output.Length;
            return true;
        }

        public void Dispose()
        {
            DisposeCalls++;
            if (DisposeThrows) throw new IOException(PrivateMarker);
        }
    }

    private sealed class BackupMmio : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public List<(ulong Address, int Length)> Reads { get; } = new();
        public byte[]? ReadBlock(ulong address, int length)
        {
            Reads.Add((address, length));
            return Enumerable.Repeat((byte)0x5A, length).ToArray();
        }
    }
}
