using System.Reflection;
using System.Text.RegularExpressions;
using XinSpectCli;
using Xunit;

namespace XinSpect.Tests;

[Collection(WpfCollection.Name)]
public sealed class UserGuideTests
{
    private static string Resource(string filename)
    {
        var asm = Assembly.GetExecutingAssembly();
        string name = Assert.Single(asm.GetManifestResourceNames(), n => n.EndsWith(filename, StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new System.IO.StreamReader(stream);
        return reader.ReadToEnd();
    }
    private static string Capture(Action action)
    {
        var original = Console.Out; using var output = new System.IO.StringWriter();
        try { Console.SetOut(output); action(); return output.ToString(); }
        finally { Console.SetOut(original); }
    }
    private static void Language(string language, Action action)
    {
        string before = CliLocalization.Current switch { CliLanguage.English => "en", CliLanguage.Simplified => "zh-S", _ => "zh-T" };
        try { CliLocalization.TrySet(language); action(); }
        finally { CliLocalization.TrySet(before); }
    }

    [Fact]
    public void BothEditionsShipWithUniqueMatchingChaptersAndRealCommandCoverage()
    {
        string zh = Resource("XINSPECT-USER-GUIDE.zh-TW.md"), en = Resource("XINSPECT-USER-GUIDE.en.md");
        string[] Ids(string text) => Regex.Matches(text, @"^### (U\d+\.\d+) ", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        var ids = Ids(zh);
        Assert.True(ids.Length >= 60);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(ids, Ids(en));
        foreach (var command in CommandBook.Commands)
            Assert.Contains(command.Name.Split(' ')[0], en, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TUI is in beta", en);
        Assert.Contains("does not mark them complete", en);
    }

    [Theory]
    [InlineData("zh-T")]
    [InlineData("en")]
    public void GuideLinksNavigateToRealBodiesAndParents(string language) => Language(language, () =>
    {
        var guide = Book.ResultInfo("guide");
        Assert.NotEmpty(guide.Entries!);
        Assert.All(guide.Entries!, part =>
        {
            string id = part.InitialCommand[5..];
            Assert.StartsWith("U", id);
            var sections = Book.ResultInfo(id);
            Assert.NotEmpty(sections.Entries!);
            foreach (var section in sections.Entries!)
            {
                string number = section.InitialCommand[5..];
                var nav = Book.ResultInfo(number);
                Assert.Equal("book " + id, nav.ParentCommand);
                string body = Capture(() => Book.Run(number));
                Assert.Contains(number, body);
                Assert.DoesNotContain("No section", body);
                if (language == "en") Assert.DoesNotMatch("[\u3400-\u9fff]", body);
            }
        });
    });

    [Fact]
    public void FullTextSearchFindsBodyTermsAndRetainsSelectableLinks() => Language("en", () =>
    {
        var result = Book.ResultInfo("search TokenGroups");
        Assert.Contains(result.Entries!, e => e.InitialCommand == "book U2.1");
        Assert.Contains("U2.1", Capture(() => Book.Run("search TokenGroups")));
        Assert.Empty(Book.ResultInfo("search TokenGroups this-word-is-not-in-the-guide-7981").Entries!);
        Assert.Contains("U4.5", Book.CompletionArguments("U4."));
        Assert.Contains(Book.ResultInfo("reference").Entries!, e => e.InitialCommand == "book 6");
        Assert.Contains("動態家族", Capture(() => Book.Run("F-2")));
    });

    [Theory]
    [InlineData(40, 15)]
    [InlineData(80, 24)]
    [InlineData(120, 32)]
    public void StatusDoesNotPushCommandLineOutsideTui(int width, int height) => Language("en", () =>
    {
        const string status = "Administrator [elevated] · WinRing0.sys: registered/running";
        var main = InteractiveMenu.BuildLines([new("fan", "Live", "Fans")], new MenuState(), new MenuSession(RuntimeStatus: status), width, height, false);
        var result = InteractiveMenu.BuildResultLines("fan", "CPU Fan #1 1007 RPM", 0, 0.1, null, 0, 0, width, height, false, status);
        Assert.True(main.Count <= height - 1); Assert.True(result.Count <= height - 1);
        Assert.Contains(main, l => l.Contains("Administrator")); Assert.Contains(result, l => l.Contains("Administrator"));
        Assert.Contains("> Type", main[^1]); Assert.Contains("> Type", result[^1]);
        Assert.All(main.Concat(result), line => Assert.True(Tui.VisibleLength(line) <= width - 1));
    });

    [Fact]
    public void CompleteValueTableDoesNotClipLongSensorOrDeviceNames() => Language("en", () =>
    {
        const string sensor = "Controller with a long and specific identity / Chassis fan channel #12";
        const string device = "Motherboard / nested controller / nested fan hub with a long unique path";
        bool previous = Tui.IsOutputCaptured;
        try
        {
            Tui.IsOutputCaptured = false;
            string output = Capture(() => Tui.Table(["Sensor", "RPM", "Device"], [[sensor, "0 RPM", device]], preserveValues: true));
            Assert.Contains(sensor, output);
            Assert.Contains(device, output);
            Assert.Contains("0 RPM", output);
        }
        finally { Tui.IsOutputCaptured = previous; }
    });
}
