using System.Security.Cryptography;

namespace XinSpect;

public enum PcrReplayFailureKind { None, Unsupported, Malformed }

/// <summary>重放的一顆 PCR；Covered 只在有 extend 且本模型可比較時為 true。</summary>
public sealed record PcrReplayResult(int EventCount, byte[] Expected, bool Covered)
{
    public PcrReplayFailureKind FailureKind { get; init; }
    public string? FailureReason { get; init; }
}

/// <summary>
/// PC Client S-RTM 靜態 PCR0–15 的有限重放模型；不重建 PCR16–23 的 reset／DRTM 生命週期。
/// PCR0 一般 startup locality0 為全零；有效 StartupLocality3 令 seed 末 byte 為3。
/// locality0 marker 可省略。H-CRTM/locality4、缺少保留的 startup metadata 或畸形 marker
/// 使 PCR0 不可比較；其他靜態 PCR 的獨立鏈可保留。這不是完整啟動／resume／平台驗證。
/// </summary>
public static class TpmReplay
{
    private const uint NoAction = 0x00000003;
    private const uint HcrtmEvent = 0x80000010;
    private static readonly byte[] StartupSignature = "StartupLocality\0"u8.ToArray();

    /// <summary>只提供一般 S-RTM 靜態 PCR0–15 的 locality0 起始值；其他模型拒猜。</summary>
    [SpecRef("TCG PC Client PFP 1.06 rev52 §3.3.4.1, §10.4.5.3/Table42: locality0 ordinary seed; "
        + "PCR0 locality3 encoded in final byte. PCR16/23 resettable and PCR17–22 DRTM excluded (§3.3.4).")]
    public static byte[] InitialValue(int index, int digestBytes)
    {
        if (index is < 0 or > 15) throw new ArgumentOutOfRangeException(nameof(index), "只支援靜態 PCR0–15 的一般 startup seed");
        if (digestBytes is not (20 or 32 or 48 or 64)) throw new ArgumentOutOfRangeException(nameof(digestBytes));
        return new byte[digestBytes];
    }

    /// <summary>回指定0–23索引範圍；失效鏈 Expected 為空、Covered=false，原因另外保留。</summary>
    [SpecRef("TCG PC Client PFP 1.06 rev52 §10.4.5.3/Table42: one StartupLocality, EV_NO_ACTION/PCR0, "
        + "before any PCR0 extend; 0 optional, 3 required, 4=H-CRTM unsupported here. "
        + "printed p135 EV_NO_ACTION does not extend. TPM extend=Hash(old||digest).")]
    public static IReadOnlyList<PcrReplayResult> Run(IReadOnlyList<Tpm2.TcgEvent> events, ushort alg, int pcrCount = 24)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (pcrCount is < 1 or > 24) throw new ArgumentOutOfRangeException(nameof(pcrCount));
        int size = Tpm2.DigestSize(alg);
        using HashAlgorithm h = alg switch
        {
            Tpm2.AlgSha1 => SHA1.Create(),
            Tpm2.AlgSha256 => SHA256.Create(),
            Tpm2.AlgSha384 => SHA384.Create(),
            Tpm2.AlgSha512 => SHA512.Create(),
            _ => throw new ArgumentException("未收錄的雜湊演算法——不猜", nameof(alg)),
        };

        var pcrs = new byte[pcrCount][];
        var counts = new int[pcrCount];
        var missingBank = new bool[pcrCount];
        var failures = new PcrReplayFailureKind[pcrCount];
        var reasons = new string?[pcrCount];
        for (int i = 0; i < pcrCount; i++) pcrs[i] = i <= 15 ? InitialValue(i, size) : [];

        void Fail(int index, PcrReplayFailureKind kind, string reason)
        {
            if (failures[index] == PcrReplayFailureKind.None ||
                kind == PcrReplayFailureKind.Malformed && failures[index] == PcrReplayFailureKind.Unsupported)
            { failures[index] = kind; reasons[index] = reason; }
        }

        bool startupSeen = false, pcr0Extended = false;
        byte locality = 0;
        foreach (var e in events)
        {
            if (e.EventType == HcrtmEvent)
                Fail(0, PcrReplayFailureKind.Unsupported, "PCR0 的 H-CRTM 啟動／初始量測不在本 S-RTM 重放模型內");
            var data = e.EventData;
            bool startupLike = data is { Length: > 0 } && data.AsSpan(0, Math.Min(data.Length, 15))
                .SequenceEqual(StartupSignature.AsSpan(0, Math.Min(data.Length, 15)));
            if (startupLike && data!.Length < 15 && e.PcrIndex == 0 && e.EventType == NoAction)
                Fail(0, PcrReplayFailureKind.Unsupported, "短 EV_NO_ACTION payload 與 StartupLocality 前綴相同，啟動 metadata 無法確認");
            else if (startupLike && data!.Length >= 15)
            {
                if (startupSeen || pcr0Extended)
                    Fail(0, PcrReplayFailureKind.Malformed, "StartupLocality 重複或晚於首筆 PCR0 extend，PCR0 重放失效");
                startupSeen = true;
                if (e.PcrIndex != 0 || e.EventType != NoAction || data!.Length != 17 ||
                    !data.AsSpan(0, 16).SequenceEqual(StartupSignature) ||
                    e.Digests.Any(d => d.Digest is null || d.Digest.Length == 0 ||
                        Tpm2.DigestSize(d.Alg) is var knownSize && knownSize > 0 && d.Digest.Length != knownSize ||
                        d.Digest.Any(b => b != 0)))
                    Fail(0, PcrReplayFailureKind.Malformed, "StartupLocality 的 PCR／type／17-byte payload／零 digest 不符規格");
                else if (data[16] is 0 or 3) locality = data[16];
                else if (data[16] == 4)
                    Fail(0, PcrReplayFailureKind.Unsupported, "StartupLocality4 表示 H-CRTM，未支援該 PCR0 啟動模型");
                else
                    Fail(0, PcrReplayFailureKind.Malformed, "StartupLocality 使用此版規格的保留 locality 值");
            }
            else if (e.PcrIndex == 0 && e.EventType == NoAction && data is null)
                Fail(0, PcrReplayFailureKind.Unsupported, "PCR0 EV_NO_ACTION 的 EventData 未保留，無法排除遺失 StartupLocality metadata");
            if (e.PcrIndex == 0 && e.EventType != NoAction) pcr0Extended = true;
        }
        pcrs[0][size - 1] = locality;

        foreach (var e in events)
        {
            if (e.EventType == NoAction || e.PcrIndex >= (uint)pcrCount) continue;
            int index = (int)e.PcrIndex;
            var selected = e.Digests.Where(d => d.Alg == alg).ToArray();
            if (selected.Length == 0)
            {
                missingBank[index] = true;
                if (counts[index] > 0)
                    Fail(index, PcrReplayFailureKind.Malformed, "同一 PCR 的事件缺少已在重放的 bank，不能以部分 extend 鏈比較");
                continue;
            }
            var digest = selected[0].Digest;
            if (selected.Length != 1 || digest is null || digest.Length != size)
            {
                Fail(index, PcrReplayFailureKind.Malformed, "選定 bank 的 digest 重複、缺失或長度不符，重放鏈失效");
                continue;
            }
            counts[index]++;
            if (missingBank[index])
                Fail(index, PcrReplayFailureKind.Malformed, "同一 PCR 的先前事件缺少選定 bank，不能以部分 extend 鏈比較");
            if (index >= 16)
                Fail(index, PcrReplayFailureKind.Unsupported, "PCR16–23 可 reset 或涉及 DRTM；只有事件順序不足以重建初始值／reset 生命週期");
            if (failures[index] != PcrReplayFailureKind.None) continue;
            byte[] old = pcrs[index];
            byte[] input = new byte[old.Length + digest.Length];
            Buffer.BlockCopy(old, 0, input, 0, old.Length);
            Buffer.BlockCopy(digest, 0, input, old.Length, digest.Length);
            pcrs[index] = h.ComputeHash(input);
        }

        return Enumerable.Range(0, pcrCount).Select(i => new PcrReplayResult(counts[i],
            failures[i] == PcrReplayFailureKind.None ? pcrs[i] : [],
            counts[i] > 0 && failures[i] == PcrReplayFailureKind.None)
        { FailureKind = failures[i], FailureReason = reasons[i] }).ToList();
    }

    /// <summary>只供已確認可比較的重放鏈；一致或不一致均不判定成因。</summary>
    [SpecRef("比較＝逐位元組相等；啟動模型／metadata／覆蓋狀態先由 Run 和服務層確認")]
    public static string Judge(byte[] expected, byte[] actual, string algName) =>
        expected.AsSpan().SequenceEqual(actual)
            ? $"{algName} 一致"
            : $"{algName} 不一致：重放 0x{Convert.ToHexStringLower(expected)}／實測 0x{Convert.ToHexStringLower(actual)}";
}
