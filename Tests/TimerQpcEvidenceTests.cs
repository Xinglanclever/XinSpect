using System.Reflection;
using Xunit;

namespace XinSpect.Tests;

public sealed class TimerQpcEvidenceTests
{
    [Fact]
    public void ActualSourcePublicationDoesNotCertifyHardwareOrAccuracyFromRegistry()
    {
        // The original service had no injectable source reader. Its private QpcSource
        // only reads two registry values; no registry, BCD or hardware setting is written.
        // On the fixed service exercise the actual QPC publication seam with missing values.
        var service = typeof(TimerFoundationService);
        var current = service.GetMethod("ReadQpcRows", BindingFlags.Static | BindingFlags.NonPublic);
        string value, note;
        if (current is null)
        {
            var legacy = service.GetMethod("QpcSource", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(legacy);
            (value, note) = ((string, string))legacy!.Invoke(new TimerFoundationService(), null)!;
        }
        else
        {
            Func<(bool Success, long Frequency)> query = () => (true, 10_000_000L);
            Func<string, object?> read = _ => null;
            var rows = (List<TimerFoundationRow>)current.Invoke(null, new object[] { query, read })!;
            var source = Assert.Single(rows, row => row.Key == "QPC 時間源");
            (value, note) = (source.Value, source.Note);
        }
        Assert.Contains("未核實", value);
        Assert.DoesNotContain("降級", value + note);
        Assert.DoesNotContain("精度較差", value + note);
        Assert.DoesNotContain("建議移除", value + note);
    }
}
