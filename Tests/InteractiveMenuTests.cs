using XinSpectCli;
using System.IO;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

[Collection(WpfCollection.Name)]
public sealed class InteractiveMenuTests
{
    private static readonly MenuCommand[] Commands =
    [
        new("health", "導覽", "健康摘要：六態分布與對帳矛盾"),
        new("fact <關鍵字>", "導覽", "搜尋靜態事實鍵目錄"),
    ];

    private sealed class Terminal(params ConsoleKey[] keys) : IMenuTerminal
    {
        internal readonly Queue<ConsoleKeyInfo> Keys = new(keys.Select(k => new ConsoleKeyInfo('\0', k, false, false, false)));
        internal readonly List<string[]> Frames = [];
        internal readonly Queue<string?> Input = new();
        internal bool Entered, Left;
        internal string? Initial;
        internal ConsoleKeyInfo? FirstKey;
        internal Func<string, MenuResultInfo?>? Navigation;
        private MenuResultInfo? _result;
        private int _selected;
        internal readonly List<int> Results = [];
        public bool IsInteractive { get; init; } = true;
        public int Width => 80;
        public int Height => 24;
        public void Enter() => Entered = true;
        public void Leave() => Left = true;
        public void Render(IReadOnlyList<string> lines) => Frames.Add(lines.ToArray());
        public ConsoleKeyInfo ReadKey() => Keys.Dequeue();
        public string? ReadCommand(string initial, ConsoleKeyInfo? firstKey = null) { Initial = initial; FirstKey = firstKey; return Input.Dequeue(); }
        public void BeginCommand(string command) { _result = Navigation?.Invoke(command); _selected = 0; }
        public void CommandCompleted(int exitCode) => Results.Add(exitCode);
        public MenuCommand? ResultSelection => _result?.Entries?.ElementAtOrDefault(_selected);
        public string? ResultBackCommand => _result?.ParentCommand;
        public string? ResultPreviousCommand => _result?.PreviousCommand;
        public string? ResultNextCommand => _result?.NextCommand;
        public bool HandleResultKey(ConsoleKeyInfo key)
        {
            _selected = Math.Clamp(_selected + (key.Key == ConsoleKey.DownArrow ? 1 : key.Key == ConsoleKey.UpArrow ? -1 : 0),
                0, Math.Max(0, (_result?.Entries?.Count ?? 0) - 1));
            return true;
        }
    }

    [Theory]
    [InlineData("help [指令]", false, "help")]
    [InlineData("book [部號|節號|關鍵字]", false, "book")]
    [InlineData("keys [字]", false, "keys")]
    [InlineData("safety [status|diagnostics on|off]", false, "safety")]
    [InlineData("sensor-crosscheck [--out <檔案>]", false, "sensor-crosscheck")]
    [InlineData("fact <關鍵字>", true, "fact")]
    [InlineData("surface <C:> [塊尺]", true, "surface")]
    [InlineData("deepbench quick|full [target] --confirm", true, "deepbench")]
    public void OptionalArgumentsRunDefaultsWhileRequiredArgumentsOpenInput(string usage, bool required, string initial)
    {
        var command = new MenuCommand(usage, "", "", usage);
        Assert.Equal(required, command.NeedsInput);
        Assert.Equal(initial, command.InitialCommand);
        if (!required)
        {
            var terminal = new Terminal(ConsoleKey.Enter, ConsoleKey.F2);
            var executed = new List<string>();
            InteractiveMenu.Run([command], terminal, line => { executed.Add(line); return 0; }, () => { });
            Assert.Equal(new[] { initial }, executed);
            Assert.Null(terminal.Initial);
        }
    }

    [Theory]
    [InlineData('h', ConsoleKey.H, false)]
    [InlineData('b', ConsoleKey.B, false)]
    [InlineData('k', ConsoleKey.K, false)]
    [InlineData('\t', ConsoleKey.Tab, false)]
    [InlineData('\t', ConsoleKey.Tab, true)]
    public void TypingAndFirstTabReachTheSharedEditorFromMenuAndResults(char character, ConsoleKey key, bool shift)
    {
        foreach (bool fromResult in new[] { false, true })
        {
            var terminal = fromResult ? new Terminal(ConsoleKey.Enter) : new Terminal();
            terminal.Keys.Enqueue(new(character, key, shift, false, false));
            terminal.Keys.Enqueue(new('\0', ConsoleKey.F2, false, false, false));
            terminal.Input.Enqueue("help");
            var executed = new List<string>();
            InteractiveMenu.Run(Commands, terminal, line => { executed.Add(line); return 0; }, () => throw new Exception("plain typing changed language"));
            Assert.Equal(fromResult ? new[] { "health", "help" } : new[] { "help" }, executed);
            Assert.Equal(key == ConsoleKey.Tab ? "" : character.ToString(), terminal.Initial);
            if (key == ConsoleKey.Tab) { Assert.Equal(ConsoleKey.Tab, terminal.FirstKey?.Key); Assert.Equal(shift, terminal.FirstKey?.Modifiers.HasFlag(ConsoleModifiers.Shift)); }
            else Assert.Null(terminal.FirstKey);
        }
    }

    [Fact]
    public void HelpSelectionOnlyOpensUsageAndEscapeReturnsToTheCommandList()
    {
        var terminal = new Terminal(ConsoleKey.Enter, ConsoleKey.DownArrow, ConsoleKey.DownArrow, ConsoleKey.Enter, ConsoleKey.Escape, ConsoleKey.F2)
            { Navigation = CommandBook.ResultInfo };
        var executed = new List<string>();
        InteractiveMenu.Run([new("help [指令]", "", "")], terminal, line => { executed.Add(line); return 0; }, () => { });
        Assert.Equal(new[] { "help", "help facts", "help" }, executed);
        Assert.Null(terminal.Initial);
        Assert.All(CommandBook.ResultInfo("help")!.Entries!, entry => Assert.StartsWith("help ", entry.InitialCommand));
    }

    [Fact]
    public void BookDrillsDownChangesSectionAndReturnsThroughBothParents()
    {
        var toc = CommandBook.ResultInfo("book")!;
        string part = toc.Entries![0].InitialCommand;
        var sectionList = CommandBook.ResultInfo(part)!;
        string section = sectionList.Entries![0].InitialCommand;
        string next = CommandBook.ResultInfo(section)!.NextCommand!;
        Assert.NotNull(next);
        var terminal = new Terminal(ConsoleKey.Enter, ConsoleKey.Enter, ConsoleKey.Enter, ConsoleKey.RightArrow, ConsoleKey.LeftArrow, ConsoleKey.Escape, ConsoleKey.Escape, ConsoleKey.F2)
            { Navigation = CommandBook.ResultInfo };
        var executed = new List<string>();
        InteractiveMenu.Run([new("book [部號|節號|關鍵字]", "", "")], terminal, line => { executed.Add(line); return 0; }, () => { });
        Assert.Equal(new[] { "book", part, section, next, section, part, "book" }, executed);
        var all = toc.Entries.SelectMany(p => CommandBook.ResultInfo(p.InitialCommand)!.Entries!).ToArray();
        Assert.Equal(all.Length, all.Select(e => e.InitialCommand).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var entry in all)
        {
            var leaf = CommandBook.ResultInfo(entry.InitialCommand)!;
            Assert.Null(leaf.Entries);
            Assert.StartsWith("book ", leaf.ParentCommand);
        }
        Assert.Contains(all, e => e.InitialCommand == "book F-2");
        var original = Console.Out; using var output = new StringWriter();
        try { Console.SetOut(output); Book.Run("F-2"); Assert.Contains("動態家族", output.ToString()); Assert.DoesNotContain("節標題命中", output.ToString()); }
        finally { Console.SetOut(original); }
    }

    [Theory]
    [InlineData("he", "help")]
    [InlineData("help bo", "help book")]
    [InlineData("? saf", "? safety")]
    [InlineData("book 6.", "book 6.3")]
    [InlineData("百科 F", "百科 F-2")]
    [InlineData("lang z", "lang zh-T")]
    [InlineData("language e", "language en")]
    [InlineData("page cp", "page cpu")]
    [InlineData("safety diagnostics o", "safety diagnostics off")]
    public void CompletionUsesRealCommandsAndContextualArguments(string input, string expected)
    {
        var matches = CommandBook.Complete(input);
        Assert.Contains(expected, matches);
        Assert.All(matches, match => Assert.StartsWith(input, match, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(matches.Count, matches.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void TabCyclesBothDirectionsResetsOnEditAndLeavesUnknownArgumentsIntact()
    {
        var session = new CommandCompletionSession();
        var first = session.Next("help bo", false, text => CommandBook.Complete(text));
        Assert.Equal("help book", first.Text); Assert.Contains("Tab 1/", first.Hint);
        session.Reset();
        var expected = CommandBook.Complete("");
        var next = session.Next("", false, text => CommandBook.Complete(text));
        Assert.Equal(expected[0], next.Text);
        next = session.Next(next.Text, false, text => CommandBook.Complete(text)); Assert.Equal(expected[1], next.Text);
        next = session.Next(next.Text, true, text => CommandBook.Complete(text)); Assert.Equal(expected[0], next.Text);
        next = session.Next(next.Text, true, text => CommandBook.Complete(text)); Assert.Equal(expected[^1], next.Text);
        session.Reset(); next = session.Next("", true, text => CommandBook.Complete(text)); Assert.Equal(expected[^1], next.Text);
        next = session.Next("book 6.", false, text => CommandBook.Complete(text)); Assert.StartsWith("book 6.", next.Text);
        string path = @"redfish C:\evidence folder\";
        next = session.Next(path, false, text => CommandBook.Complete(text)); Assert.Equal(path, next.Text);
    }

    [Theory]
    [InlineData(15, 4)]
    [InlineData(40, 15)]
    [InlineData(80, 24)]
    [InlineData(110, 32)]
    [InlineData(160, 250)]
    public void EveryResultFrameHasAVisiblePromptAndSelectionWithinTerminalBounds(int width, int height)
    {
        try
        {
            foreach (string language in new[] { "zh-T", "zh-S", "en" })
            foreach (bool color in new[] { false, true })
            foreach (string command in new[] { "help", "book", "book 6", "book 6.3", "ver" })
            {
                CliLocalization.TrySet(language);
                var navigation = CommandBook.ResultInfo(command);
                int selected = (navigation?.Entries?.Count ?? 1) - 1;
                var lines = InteractiveMenu.BuildResultLines(command, "one\ntwo\nthree", 0, 0.1, navigation, selected, 9000, width, height, color);
                Assert.True(lines.Count < height);
                Assert.All(lines, line => Assert.True(Tui.VisibleLength(line) < width, line));
                string plain = System.Text.RegularExpressions.Regex.Replace(lines[^1], @"\x1b\[[0-?]*[ -/]*[@-~]", "");
                Assert.StartsWith("> ", plain);
                if (width >= 40 && height >= 10 && navigation?.Entries is { Count: > 0 } entries)
                    Assert.Contains(lines, line => line.Contains("> " + entries[^1].Name, StringComparison.Ordinal));
                // The encyclopedia is the original Chinese reference, not an English edition.
                // Check translated interface chrome separately from that source content.
                if (language == "en") Assert.DoesNotMatch("[\u3400-\u9fff]", string.Join("\n",
                    command.StartsWith("book", StringComparison.Ordinal) ? lines.Take(4).Concat(lines.TakeLast(3)) : lines));
            }
        }
        finally { CliLocalization.TrySet("zh-T"); }
    }

    [Theory]
    [InlineData("help", 4, 12)]
    [InlineData("book 中文測試關鍵字", 10, 12)]
    [InlineData("book 🙂🙂🙂🙂🙂🙂🙂🙂", 19, 12)]
    [InlineData("book abcdefghijklmnopqrstuvwxyz", 30, 12)]
    [InlineData("book abcdefghijklmnopqrstuvwxyz", 3, 12)]
    [InlineData("x", 1, 1)]
    [InlineData("x", 1, 2)]
    public void InlineInputScrollsToTheCaretWithoutSplittingRunes(string input, int caret, int width)
    {
        var line = InteractiveMenu.InputLine(input, caret, width);
        Assert.InRange(line.Column, 0, width - 1);
        Assert.InRange(Tui.VisibleLength(line.Text), 0, width);
        Assert.DoesNotContain('\uFFFD', line.Text);
        Assert.All(line.Text.EnumerateRunes(), rune => Assert.NotEqual(System.Text.Rune.ReplacementChar, rune));
        if (caret == input.Length && width > 3) Assert.Equal(Tui.VisibleLength(line.Text), line.Column);
    }

    [Fact]
    public void CommandBookWritesThePledgeOnceAndKeepsPlainKAvailable()
    {
        var original = Console.Out; using var output = new StringWriter();
        bool captured = Tui.IsOutputCaptured;
        try
        {
            CliLocalization.TrySet("zh-T"); Tui.IsOutputCaptured = true; Console.SetOut(output);
            CommandBook.ShowMenu();
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(output.ToString(), "承諾：唯讀"));
            Assert.False(InteractiveMenu.IsLanguageKey(new('k', ConsoleKey.K, false, false, false)));
            Assert.True(InteractiveMenu.IsLanguageKey(new('\0', ConsoleKey.F6, false, false, false)));
            foreach (string language in new[] { "en", "zh-S" })
            {
                CliLocalization.TrySet(language);
                foreach (var command in CommandBook.Commands)
                {
                    output.GetStringBuilder().Clear();
                    string name = command.Name.StartsWith("pci ", StringComparison.Ordinal) ? string.Join(' ', command.Name.Split(' ').Take(2)) : command.Name.Split(' ')[0];
                    CommandBook.ShowCommand(name);
                    string rendered = output.ToString();
                    if (language == "en") Assert.DoesNotMatch("[\u3400-\u9fff]", rendered);
                    else Assert.Equal(XinSpect.LanguageService.ToSimplified(rendered), rendered);
                }
            }
            var render = CommandBook.ResultInfo("help book")!.RenderText!;
            var stdout = Console.Out; var stderr = Console.Error;
            Tui.IsOutputCaptured = false;
            foreach (string language in new[] { "en", "zh-T", "zh-S", "en" })
            {
                CliLocalization.TrySet(language);
                string rendered = render(); // Same open help page, fresh current-language presentation.
                if (language == "en") Assert.DoesNotMatch("[\u3400-\u9fff]", rendered);
                else
                {
                    Assert.Contains(CliLocalization.Text("用法", "Usage"), rendered);
                    if (language == "zh-S") Assert.Equal(XinSpect.LanguageService.ToSimplified(rendered), rendered);
                }
                Assert.Same(stdout, Console.Out); Assert.Same(stderr, Console.Error);
                Assert.False(Tui.IsOutputCaptured);
            }
            Assert.Null(CommandBook.ResultInfo("facts")); // No hardware execution callback exists.
            Assert.Throws<InvalidOperationException>(() => MenuOutputBuffer.CapturePresentation(
                () => throw new InvalidOperationException("presentation failure")));
            Assert.Same(stdout, Console.Out); Assert.Same(stderr, Console.Error); Assert.False(Tui.IsOutputCaptured);
        }
        finally { Console.SetOut(original); Tui.IsOutputCaptured = captured; CliLocalization.TrySet("zh-T"); }
    }

    [Theory]
    [InlineData(ConsoleKey.F2)]
    [InlineData(ConsoleKey.Escape)]
    public void ReturningToCliDoesNotExecuteOrCollect(ConsoleKey key)
    {
        var terminal = new Terminal(key);
        Assert.Equal(0, InteractiveMenu.Run(Commands, terminal, _ => throw new Exception("unexpected command"), () => { }));
        Assert.True(terminal.Entered && terminal.Left);
    }

    [Fact]
    public void CommandsUseTheSameExecutorAndRetainSessionState()
    {
        var terminal = new Terminal(ConsoleKey.Enter, ConsoleKey.Escape, ConsoleKey.Enter, ConsoleKey.Enter, ConsoleKey.F2);
        int count = 0;
        Assert.Equal(0, InteractiveMenu.Run(Commands, terminal, command => { Assert.Equal("health", command); return ++count; }, () => { }));
        Assert.Equal(2, count);
        Assert.Equal(new[] { 1, 2 }, terminal.Results);
        Assert.True(terminal.Left);
    }

    [Fact]
    public void ParameterCommandsRequireInputAndCliReturnsWithoutDispatch()
    {
        var terminal = new Terminal(ConsoleKey.DownArrow, ConsoleKey.Enter);
        terminal.Input.Enqueue("cli");
        Assert.Equal(0, InteractiveMenu.Run(Commands, terminal, _ => throw new Exception("unexpected"), () => { }));
        Assert.Equal("fact ", terminal.Initial);
    }

    [Fact]
    public void ExitPropagatesAndFailuresRestoreTheTerminal()
    {
        var terminal = new Terminal(ConsoleKey.Enter);
        Assert.Equal(-1, InteractiveMenu.Run(Commands, terminal, _ => -1, () => { }));
        Assert.True(terminal.Left);
        terminal = new Terminal(ConsoleKey.Enter);
        Assert.Throws<IOException>(() => InteractiveMenu.Run(Commands, terminal, _ => throw new IOException("test"), () => { }));
        Assert.True(terminal.Left);
    }

    [Fact]
    public void RedirectedStreamsNeverEnterTheMenu()
    {
        var terminal = new Terminal { IsInteractive = false };
        Assert.Equal(1, InteractiveMenu.Run(Commands, terminal, _ => throw new Exception("unexpected"), () => { }));
        Assert.False(terminal.Entered);
    }

    [Theory]
    [InlineData(30, 8)]
    [InlineData(80, 24)]
    [InlineData(160, 40)]
    [InlineData(15, 4)]
    public void MenuFitsTerminalCells(int width, int height)
    {
        try
        {
            foreach (string language in new[] { "zh-T", "zh-S", "en" })
            {
                CliLocalization.TrySet(language);
                var lines = InteractiveMenu.BuildLines(Commands, 1, width, height);
                Assert.True(lines.Count < height);
                Assert.All(lines, line => Assert.True(Tui.VisibleLength(line) < width, line));
                if (width >= 40 && height >= 15)
                    Assert.Contains(lines, line => line.Contains(CliLocalization.LanguageLabel, StringComparison.Ordinal));
            }
        }
        finally { CliLocalization.TrySet("zh-T"); }
    }

    [Fact]
    public void AnsiWidthCountsCharactersImmediatelyAfterEscape()
    {
        Assert.Equal(4, Tui.VisibleLength("\x1b[31mAB\x1b[0mCD"));
        Assert.Equal(5, Tui.VisibleLength("A\x1b[31m中\x1b[0mBC"));
    }

    [Fact]
    public void SearchRequiresASeparateRunAndEscapeRestoresThePriorFilter()
    {
        var terminal = new Terminal(ConsoleKey.F3);
        foreach (char c in "health") terminal.Keys.Enqueue(new(c, ConsoleKey.A, false, false, false));
        foreach (var k in new[] { ConsoleKey.Enter, ConsoleKey.F3 }) terminal.Keys.Enqueue(new('\0', k, false, false, false));
        terminal.Keys.Enqueue(new('z', ConsoleKey.Z, false, false, false));
        foreach (var k in new[] { ConsoleKey.Escape, ConsoleKey.Enter, ConsoleKey.Escape, ConsoleKey.F2 })
            terminal.Keys.Enqueue(new('\0', k, false, false, false));
        var executed = new List<string>();
        Assert.Equal(0, InteractiveMenu.Run(Commands, terminal, command => { executed.Add(command); return 0; }, () => { }));
        Assert.Equal(new[] { "health" }, executed);
        Assert.Contains(terminal.Frames, f => string.Join("\n", f).Contains("healthz"));
    }

    [Fact]
    public void EmptySearchAndCategoryNavigationNeverDispatch()
    {
        var matches = InteractiveMenu.Filter([new("drivers", "system", "version"), new("ver", "system", "version")],
            new MenuState { Query = "ver" }, new MenuSession());
        Assert.Equal("ver", matches[0].Name);
        var terminal = new Terminal(ConsoleKey.RightArrow, ConsoleKey.F3);
        foreach (char c in "zzzzz") terminal.Keys.Enqueue(new(c, ConsoleKey.Z, false, false, false));
        foreach (var k in new[] { ConsoleKey.Enter, ConsoleKey.Enter, ConsoleKey.DownArrow, ConsoleKey.F2 })
            terminal.Keys.Enqueue(new('\0', k, false, false, false));
        Assert.Equal(0, InteractiveMenu.Run(Commands, terminal, _ => throw new Exception("empty filter dispatched"), () => { }));
    }

    [Fact]
    public void RecentParameterizedCommandsReplayThroughTheExecutor()
    {
        var terminal = new Terminal(ConsoleKey.F4, ConsoleKey.Enter, ConsoleKey.Enter, ConsoleKey.F2);
        string? executed = null;
        InteractiveMenu.Run(Commands, terminal, line => { executed = line; return 0; }, () => { },
            () => new MenuSession(Recent: ["health", "fact cpu"]));
        Assert.Equal("fact cpu", executed);
        Assert.Null(terminal.Initial);
    }

    [Theory]
    [InlineData(40, 15)]
    [InlineData(70, 24)]
    [InlineData(110, 32)]
    [InlineData(160, 250)]
    public void ColoredEndSelectionFitsAndRemainsVisible(int width, int height)
    {
        var commands = Enumerable.Range(0, 180).Select(i => new MenuCommand($"command{i:D3}", "導覽", "說明")).ToArray();
        var lines = InteractiveMenu.BuildLines(commands, new MenuState { Selected = 179 }, new MenuSession(), width, height, true);
        Assert.True(lines.Count < height);
        Assert.All(lines, line => Assert.True(Tui.VisibleLength(line) < width, line));
        Assert.Contains(lines, line => line.Contains("command179"));
        Assert.Contains(lines, line => line.Contains("38;2;255;255;255"));
    }

    [Fact]
    public void ResultCaptureBoundsLargeWritesAndPreservesTheirTail()
    {
        using var buffer = new MenuOutputBuffer();
        buffer.Write(new string('a', MenuOutputBuffer.Capacity + 8));
        buffer.Write("tail".AsSpan());
        Assert.Equal(MenuOutputBuffer.Capacity, buffer.ToString().Length);
        Assert.EndsWith("tail", buffer.ToString());
        Assert.Equal(12, buffer.Dropped);
        foreach (string command in new[] { "usb", "pcie", "drivers", "net", "fact cpu", "safety", "help", "USB" })
            Assert.True(ConsoleMenuTerminal.CapturesSnapshot(command), command);
        foreach (string command in new[] { "top 2", "dash", "surface", "mascot", "elevate" })
            Assert.False(ConsoleMenuTerminal.CapturesSnapshot(command), command);
        foreach (var command in CommandBook.Commands)
            Assert.Equal(command.Name.Split(' ')[0] is not ("top" or "dash" or "surface" or "elevate" or "mascot"),
                ConsoleMenuTerminal.CapturesSnapshot(command.Name));
        using var visible = new StringWriter();
        using (var captured = new MenuOutputBuffer(visible))
        {
            string rewritten = "\x1b[31mloading\r\x1b[2Kdone\r\nUSB row\n";
            captured.Write(rewritten);
            Assert.Equal(rewritten, visible.ToString());
            Assert.Equal("done\nUSB row\n", captured.PlainText());
            var result = InteractiveMenu.BuildResultLines("usb", captured.PlainText(), 0, 0.03,
                null, 0, 0, 100, 24, false);
            Assert.Contains(result, line => line.Contains("USB row", StringComparison.Ordinal));
            Assert.Contains(result, line => line.StartsWith("> ", StringComparison.Ordinal));
            captured.Write(new string('x', MenuOutputBuffer.Capacity + 8));
            Assert.EndsWith(new string('x', MenuOutputBuffer.Capacity + 8), visible.ToString());
            Assert.Equal(MenuOutputBuffer.Capacity, captured.ToString().Length);
            captured.BeginFrame();
            captured.Write("last dashboard frame");
            Assert.Equal("last dashboard frame", captured.PlainText());
            Assert.Equal(0, captured.Dropped);
            Assert.Contains(new string('x', MenuOutputBuffer.Capacity + 8), visible.ToString());
        }
        visible.Write("still open");
        Assert.EndsWith("still open", visible.ToString());
        bool previous = Tui.IsOutputCaptured;
        try
        {
            Tui.IsOutputCaptured = true;
            Assert.Equal("Version", Tui.BoxTop(78, "Version"));
            Assert.Equal("Value", Tui.BoxRow(78, "Value"));
            Assert.Equal("", Tui.BoxBot(78));
            string device = "USB controller / " + new string('長', 90) + " / full device name";
            string verdict = "Negotiated link is slower than the maximum supported link; inspect the upstream port.";
            Assert.Equal(device, Tui.ReportValue(device, 8));
            string table = MenuOutputBuffer.CapturePresentation(() =>
                Tui.Table(["Device", "Verdict"], [[Tui.ReportValue(device, 8), verdict]]));
            Assert.Contains(device, table);
            Assert.Contains(verdict, table);
            Assert.DoesNotContain("…", table);
            var wrapped = InteractiveMenu.Wrap(table, 35);
            Assert.All(wrapped, line => Assert.InRange(Tui.VisibleLength(line), 0, 35));
            Assert.Contains("full device name", string.Join("", wrapped));
            CliLocalization.TrySet("en");
            var product = new List<string> { "控制器 2／埠 1／埠 4" };
            foreach (byte speed in new byte[] { 0, 1, 2, 3, 255 })
            {
                product.Add(XinSpect.UsbLinkDecoder.OperatingText(speed, 0, false));
                product.Add(XinSpect.UsbLinkDecoder.Judge(speed, 0, 0, false).Text);
            }
            foreach (uint flags in new uint[] { 0, 2, 8, 15 })
                product.Add(XinSpect.UsbLinkDecoder.Judge(3, flags, 4, true).Text);
            foreach (var pair in new[] { (0, 0, 0, 0), (0, 0, 3, 4), (3, 2, 3, 4), (2, 4, 3, 4), (3, 4, 3, 4) })
                product.Add(XinSpect.PcieLinkDecoder.Judge(pair.Item1, pair.Item2, pair.Item3, pair.Item4).Text);
            product.Add(XinSpect.PcieLinkDecoder.Judge(2, 4, 3, 4).Text + "（"
                + XinSpect.PcieNegotiationGap.PowerSavingCapabilityEvidence(0) + "）");
            foreach (string source in product)
                Assert.DoesNotMatch("[\u3400-\u9fff]", CliLocalization.ReportProductText(source));
            string englishTable = MenuOutputBuffer.CapturePresentation(() =>
                Tui.Table(["裝置", "位置", "判定"], [[device, "06:00.0", CliLocalization.ReportProductText(product[^1])]]));
            Assert.Contains(device, englishTable); // Raw provider identity is not translated.
            Assert.DoesNotMatch("[\u3400-\u9fff]", englishTable.Replace(device, "RAW_DEVICE", StringComparison.Ordinal));
        }
        finally { Tui.IsOutputCaptured = previous; CliLocalization.TrySet("zh-T"); }
    }

    [Fact]
    public void SpinnerRowsNeverWrapOrMoveUpAcrossLanguagesSamplesAndResize()
    {
        try
        {
            foreach (string language in new[] { "zh-T", "zh-S", "en" })
            foreach (bool legacy in new[] { false, true })
            {
                CliLocalization.TrySet(language);
                int width = 160;
                var writes = new List<string>();
                var row = new Tui.SpinnerAnimation(legacy, true, writes.Add, () => width);
                Assert.Equal("", row.Clear()); // no frame cannot erase a previous command
                foreach (int next in new[] { 160, 80, 40, 20, 8, 1, 120, 200, 40 })
                {
                    width = next;
                    foreach (double? cpu in new double?[] { null, 25, null, 99, double.NaN })
                    {
                        string label = CliLocalization.Text("採集全機硬體快照", "Collecting full hardware snapshot");
                        string line = Tui.SpinnerLine(label + new string('長', 120) + "\r\n\x1b[31m", 12345.6,
                            next, cpu, Enumerable.Range(0, 24).Select(i => (double)i * 4).ToArray(), width, legacy);
                        Assert.InRange(Tui.VisibleLength(line), 0, width - 1);
                        Assert.DoesNotContain("\n", line);
                        Assert.DoesNotContain("\r", line);
                        Assert.Equal(!legacy && double.IsFinite(cpu ?? double.NaN) && width >= 105,
                            line.Contains("CPU", StringComparison.Ordinal));
                        row.Draw(line);
                        Assert.DoesNotContain("\n", writes[^1]);
                    }
                }
                row.Clear();
                Assert.All(writes, value => Assert.DoesNotContain("[1F", value));
                Assert.Equal("", row.Clear());
            }
        }
        finally { CliLocalization.TrySet("zh-T"); }
    }

    [Fact]
    public async Task StoppedSpinnerCannotPublishLateFramesOrClaimSuccess()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var returned = new ManualResetEventSlim();
        using var nextFrame = new ManualResetEventSlim();
        var old = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var next = new System.Collections.Concurrent.ConcurrentQueue<string>();
        try
        {
            CliLocalization.TrySet("en");
            Task oldTask = Tui.SpinnerStartCore("old", () =>
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
                returned.Set();
                return 42;
            }, old.Enqueue, () => 150, true, false);
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)), "sampler not reached");
            Tui.SpinnerFail("failed"); // must return while the sampler still owns its work
            Assert.DoesNotContain("100.0%", string.Concat(old));
            Assert.Contains("Stopped", string.Concat(old));
            Assert.EndsWith("\x1b[?25h", old.Last());
            int oldCount = old.Count;
            Task nextTask = Tui.SpinnerStartCore("next", () => null, value => { next.Enqueue(value); if (value.Contains("next")) nextFrame.Set(); }, () => 80, true, false);
            Assert.True(nextFrame.Wait(TimeSpan.FromSeconds(5)));
            release.Set();
            Assert.True(returned.Wait(TimeSpan.FromSeconds(5)));
            await oldTask.WaitAsync(TimeSpan.FromSeconds(5));
            Tui.SpinnerStop("complete");
            await nextTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(oldCount, old.Count);
            Assert.Contains("100.0%", string.Concat(next));
            Assert.DoesNotContain("[1F", string.Concat(old) + string.Concat(next));
            int stopped = next.Count;
            Tui.SpinnerStop("duplicate");
            Assert.Equal(stopped, next.Count);
            var redirected = new List<string>();
            Task redirectedTask = Tui.SpinnerStartCore("redirected", () => throw new Exception("must not sample redirected output"), redirected.Add, () => 80, false, false);
            Tui.SpinnerStop("plain result");
            await redirectedTask.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Single(redirected);
            Assert.Equal("⏺ plain result" + Environment.NewLine,
                System.Text.RegularExpressions.Regex.Replace(redirected[0], @"\x1b\[[0-?]*[ -/]*[@-~]", ""));
        }
        finally { release.Set(); Tui.SpinnerFail(); CliLocalization.TrySet("zh-T"); }
    }

}
