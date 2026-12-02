namespace XinSpect.Tests;

/// <summary>
/// Spec-derived synthetic literal PC Client log bytes, not a captured hardware log.
/// TCG PFP v1.06 r52 §10.1/10.2 and §10.4.5.1; SeparatorBoth is Table 8's literal example.
/// Header offsets: legacy EventSize@28, signature@32, algorithmCount@56, table@60.
/// No production serializer or parser constructs these fixtures.
/// </summary>
internal static class TpmEventLogFixture
{
    internal static byte[] SpecIdBoth() => Convert.FromHexString(
        "00000000" + "03000000" + "0000000000000000000000000000000000000000" + "25000000" +
        "53706563204944204576656E74303300" + "00000000" + "00020002" + "02000000" +
        "04001400" + "0B002000" + "00");

    internal static byte[] SpecIdSha256() => Convert.FromHexString(
        "00000000" + "03000000" + "0000000000000000000000000000000000000000" + "21000000" +
        "53706563204944204576656E74303300" + "00000000" + "00020002" + "01000000" +
        "0B002000" + "00");

    internal static byte[] SeparatorBoth() => Convert.FromHexString(
        "02000000" + "04000000" + "02000000" +
        "0400" + "9069CA78E7450A285173431B3E52C5C25299E473" +
        "0B00" + "DF3F619804A92FDB4057192DC43DD748EA778ADC52BC498CE80524C014B81119" +
        "04000000" + "00000000");

    // Same algorithm set, opposite digest order, PCR7, type0x80000007; one byte payload.
    internal static byte[] EventSeven() => Convert.FromHexString(
        "07000000" + "07000080" + "02000000" +
        "0B00" + "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F" +
        "0400" + "05060708090A0B0C0D0E0F101112131415161718" + "01000000" + "09");

    // PCR1 avoids the separate, known PCR0 startup-model defect. SHA256(zeros32 || AB,zeros31)
    // is independently pinned in consumer tests, without calling TpmReplay to manufacture it.
    internal static byte[] EventOneSha256() => Convert.FromHexString(
        "01000000" + "01000080" + "01000000" + "0B00" +
        "AB00000000000000000000000000000000000000000000000000000000000000" +
        "04000000" + "01020304");

    internal static byte[] CompleteBoth() => SpecIdBoth().Concat(SeparatorBoth()).Concat(EventSeven()).ToArray();
    internal static byte[] CompleteSha256() => SpecIdSha256().Concat(EventOneSha256()).ToArray();
}
