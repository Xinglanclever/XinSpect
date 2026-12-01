using System.Text.RegularExpressions;
using XinSpectCli;
using Xunit;

namespace XinSpect.Tests;

public sealed class UiTextTranslationTests
{
    [Fact]
    public void MatchSafelyReturnsNullWhenMatcherTimesOut()
    {
        var expression = new Regex("value");
        const string input = "value";

        Match? result = UiTextTranslation.MatchSafely(expression, input, static (_, _) =>
            throw new RegexMatchTimeoutException(input, "value", TimeSpan.FromMilliseconds(1)));

        Assert.Null(result);
    }

    [Fact]
    public void EnglishProductSummariesTranslateThroughTheCliProjection()
    {
        try
        {
            Assert.True(CliLocalization.TrySet("en"));
            var at = DateTimeOffset.UtcNow;
            var edid = FinalInventoryFactsService.EdidFact(at, () => new(4, 4, 1, 1));
            var icc = InventoryGovernanceFactsService.IccFact(at, () => new(0, 0, 0));

            Assert.Equal(
                "Displays: 4 (deduplicated by EDID); valid 128-byte checksums: 4; HDR static-metadata declarations: 1; CTA-861 extensions: 1. Descriptor and CTA block counts only; serial numbers are omitted. See edid.cta.* for block details.",
                CliLocalization.ReportFactValue(edid));
            Assert.Equal(
                "Color-profile associations: 0; available profiles: 0; display profiles: 0. Counts and bindings only; file contents are not read.",
                CliLocalization.ReportFactValue(icc));
        }
        finally { CliLocalization.TrySet("zh-TW"); }
    }

    [Fact]
    public void OversizedCataloguedProductTextRemainsOpaque()
    {
        const string uncatalogued = "使用者提供的未收錄文字";
        // `來源：{0}` is a catalogued template; the payload is otherwise matchable.
        // The total length is above the bounded matcher input, so the whole product
        // string must remain opaque instead of being split into translatable pieces.
        string oversized = "來源：" + new string('字', 16_382);

        Assert.Equal(uncatalogued, EnglishStrings.TranslateProductText(uncatalogued));
        Assert.Equal(oversized, EnglishStrings.TranslateProductText(oversized));
    }
}
