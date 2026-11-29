using XinSpect;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace XinSpectCli;

internal sealed record MenuCommand(string Name, string Category, string Summary,
    string Usage = "", IReadOnlyList<string>? Examples = null, string? Replay = null)
{
    internal string Head => Name.Split(' ')[0];
    internal bool NeedsInput
    {
        get
        {
            if (Replay is not null) return false;
            int optional = 0;
            foreach (char c in string.IsNullOrEmpty(Usage) ? Name : Usage)
            {
                if (c == '[') optional++;
                else if (c == ']') optional = Math.Max(0, optional - 1);
                else if (optional == 0 && c is '<' or '|') return true;
            }
            return false;
        }
    }
    internal string InitialCommand
    {
        get
        {
            if (Replay is not null) return Replay;
            if (NeedsInput && Name.Contains('|')) return Head;
            int marker = Name.IndexOfAny(['<', '[']);
            return marker < 0 ? Name : Name[..marker].TrimEnd();
        }
    }
}
internal sealed record MenuSession(int? CachedFacts = null, int HistoryCount = 0,
    bool Diagnostics = false, bool HardwareRisk = false, IReadOnlyList<string>? Recent = null, string RuntimeStatus = "");
internal sealed record MenuResultInfo(string Title, IReadOnlyList<MenuCommand>? Entries = null,
    string? ParentCommand = null, string? PreviousCommand = null, string? NextCommand = null,
    Func<string>? RenderText = null);
internal sealed class MenuState
{
    internal int Selected, Category;
    internal string Query = "", PreviousQuery = "";
    internal bool Searching, Help, Recent;
    internal string? LastCommand;
    internal int? LastExit;
    internal double LastSeconds;
}
internal interface IMenuTerminal
{
    bool IsInteractive { get; }
    bool SupportsColor => false;
    int Width { get; }
    int Height { get; }
    void Enter();
    void Leave();
    void Render(IReadOnlyList<string> lines);
    ConsoleKeyInfo ReadKey();
    string? ReadCommand(string initial, ConsoleKeyInfo? firstKey = null);
    void BeginCommand(string command);
    void CommandCompleted(int exitCode);
    bool HandleResultKey(ConsoleKeyInfo key) => false;
    MenuCommand? ResultSelection => null;
    string? ResultBackCommand => null;
    string? ResultPreviousCommand => null;
    string? ResultNextCommand => null;
}

/// <summary>Presentation only: the command catalog, executor, history and safety policy belong to the REPL.</summary>
internal static class InteractiveMenu
{
    internal static string Text(string traditional, string english) => CliLocalization.Text(traditional, english);
    internal static string MenuText(string text) => CliLocalization.Current == CliLanguage.English
        ? EnglishStrings.TranslateUi(CliLocalization.Translate(text)) : CliLocalization.Translate(text);

    internal static int Run(IReadOnlyList<MenuCommand> commands, IMenuTerminal terminal,
        Func<string, int> execute, Action toggleLanguage, Func<MenuSession>? session = null)
    {
        if (!terminal.IsInteractive) return 1;
        var state = new MenuState();
        try
        {
            terminal.Enter();
            while (true)
            {
                var info = session?.Invoke() ?? new MenuSession();
                var entries = Filter(commands, state, info);
                state.Selected = Math.Clamp(state.Selected, 0, Math.Max(0, entries.Count - 1));
                terminal.Render(BuildLines(commands, state, info, terminal.Width, terminal.Height, terminal.SupportsColor));
                var key = terminal.ReadKey();
                if (key.Key == ConsoleKey.F2 || IsControlC(key)) return 0;
                if (key.Key == ConsoleKey.F10) return -1;
                if (state.Searching)
                {
                    if (key.Key == ConsoleKey.Escape) { state.Query = state.PreviousQuery; state.Searching = false; }
                    else if (key.Key == ConsoleKey.Enter) state.Searching = false;
                    else if (key.Key == ConsoleKey.Backspace && state.Query.Length > 0)
                        state.Query = state.Query[..(state.Query.Length - (char.IsLowSurrogate(state.Query[^1]) && state.Query.Length > 1 ? 2 : 1))];
                    else if (key.Key == ConsoleKey.U && key.Modifiers.HasFlag(ConsoleModifiers.Control)) state.Query = "";
                    else if (!char.IsControl(key.KeyChar) && state.Query.Length < 120) state.Query += key.KeyChar;
                    state.Selected = 0;
                    continue;
                }
                if (key.Key == ConsoleKey.Escape)
                {
                    if (state.Help) state.Help = false;
                    else if (state.Query.Length > 0) { state.Query = ""; state.Selected = 0; }
                    else if (state.Recent) { state.Recent = false; state.Selected = 0; }
                    else return 0;
                    continue;
                }
                if (key.Key == ConsoleKey.F1) { state.Help = !state.Help; continue; }
                if (IsLanguageKey(key)) { toggleLanguage(); continue; }
                if (state.Help && !IsCommandKey(key)) continue;
                if (key.Key == ConsoleKey.F3 || key.KeyChar == '/')
                { state.PreviousQuery = state.Query; state.Searching = true; continue; }
                if (key.Key == ConsoleKey.F4)
                { state.Recent = !state.Recent; state.Selected = 0; state.Query = ""; continue; }
                if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow)
                {
                    int count = Categories(commands).Count;
                    state.Category = (state.Category + (key.Key == ConsoleKey.LeftArrow ? -1 : 1) + count) % count;
                    state.Recent = false; state.Selected = 0; continue;
                }
                int page = PageSize(terminal.Width, terminal.Height);
                if (key.Key == ConsoleKey.UpArrow) { state.Selected = Math.Max(0, state.Selected - 1); continue; }
                if (key.Key == ConsoleKey.DownArrow) { state.Selected = Math.Min(entries.Count - 1, state.Selected + 1); continue; }
                if (key.Key == ConsoleKey.PageUp) { state.Selected = Math.Max(0, state.Selected - page); continue; }
                if (key.Key == ConsoleKey.PageDown) { state.Selected = Math.Min(entries.Count - 1, state.Selected + page); continue; }
                if (key.Key == ConsoleKey.Home) { state.Selected = 0; continue; }
                if (key.Key == ConsoleKey.End) { state.Selected = Math.Max(0, entries.Count - 1); continue; }
                string? command;
                if (IsCommandKey(key)) command = terminal.ReadCommand(CommandSeed(key), key.Key == ConsoleKey.Tab ? key : null);
                else if (key.Key == ConsoleKey.Enter && entries.Count > 0)
                {
                    var entry = entries[state.Selected];
                    command = entry.NeedsInput ? terminal.ReadCommand(entry.InitialCommand + " ") : entry.InitialCommand;
                }
                else continue;
                while (!string.IsNullOrWhiteSpace(command))
                {
                    command = command.Trim();
                    if (command.Equals("cli", StringComparison.OrdinalIgnoreCase)) return 0;
                    if (command.Equals("tui", StringComparison.OrdinalIgnoreCase)) break;
                    terminal.BeginCommand(command);
                    var elapsed = Stopwatch.StartNew();
                    int result = execute(command);
                    if (result == -1) return -1;
                    state.LastCommand = command; state.LastExit = result; state.LastSeconds = elapsed.Elapsed.TotalSeconds;
                    terminal.CommandCompleted(result);
                    command = null;
                    while (true)
                    {
                        var after = terminal.ReadKey();
                        if (after.Key == ConsoleKey.F2 || IsControlC(after)) return 0;
                        if (after.Key == ConsoleKey.F10) return -1;
                        if (after.Key == ConsoleKey.Escape || after.Key == ConsoleKey.Backspace)
                        { command = terminal.ResultBackCommand; break; }
                        if (after.Key == ConsoleKey.Enter)
                        {
                            if (terminal.ResultSelection is { } selected) command = selected.NeedsInput
                                ? terminal.ReadCommand(selected.InitialCommand + " ") : selected.InitialCommand;
                            break;
                        }
                        if (after.Key == ConsoleKey.F1) { command = "help"; break; }
                        if (after.Key == ConsoleKey.LeftArrow && terminal.ResultPreviousCommand is { } previous) { command = previous; break; }
                        if (after.Key == ConsoleKey.RightArrow && terminal.ResultNextCommand is { } next) { command = next; break; }
                        if (IsLanguageKey(after)) { toggleLanguage(); terminal.HandleResultKey(default); continue; }
                        if (IsCommandKey(after))
                        {
                            string? input = terminal.ReadCommand(CommandSeed(after), after.Key == ConsoleKey.Tab ? after : null);
                            if (string.IsNullOrWhiteSpace(input)) { terminal.HandleResultKey(default); continue; }
                            command = input; break;
                        }
                        terminal.HandleResultKey(after);
                    }
                }
            }
        }
        finally { terminal.Leave(); }
    }
    private static bool IsControlC(ConsoleKeyInfo key) => key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control);
    internal static bool IsLanguageKey(ConsoleKeyInfo key) => key.Key == ConsoleKey.F6 || CliLocalization.IsLanguageToggle(key, 0);
    internal static bool IsCommandKey(ConsoleKeyInfo key) => key.Key == ConsoleKey.Tab
        || (!char.IsControl(key.KeyChar) && !key.Modifiers.HasFlag(ConsoleModifiers.Control)
            && !key.Modifiers.HasFlag(ConsoleModifiers.Alt));
    private static string CommandSeed(ConsoleKeyInfo key) => key.Key == ConsoleKey.Tab || key.KeyChar == ':' ? "" : key.KeyChar.ToString();
    internal static IReadOnlyList<string> Categories(IReadOnlyList<MenuCommand> commands)
        => new[] { "" }.Concat(commands.Select(c => c.Category).Distinct()).ToArray();
    internal static IReadOnlyList<MenuCommand> Filter(IReadOnlyList<MenuCommand> commands, MenuState state, MenuSession session)
    {
        IEnumerable<MenuCommand> entries = commands;
        if (state.Recent)
            entries = (session.Recent ?? []).Reverse().Distinct(StringComparer.OrdinalIgnoreCase).Take(40).Select(line =>
            {
                var original = commands.FirstOrDefault(c => c.Head.Equals(line.Split(' ')[0], StringComparison.OrdinalIgnoreCase));
                return new MenuCommand(line, original?.Category ?? "系統", original?.Summary ?? Text("本次會話的命令", "Command from this session"),
                    line, original?.Examples, Replay: line);
            });
        else
        {
            var categories = Categories(commands);
            string category = categories[Math.Clamp(state.Category, 0, categories.Count - 1)];
            if (category.Length > 0) entries = entries.Where(c => c.Category == category);
        }
        string[] words = state.Query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return entries.Where(c => words.All(word => (MenuText(c.Name) + " " + MenuText(c.Category) + " " + MenuText(c.Summary))
            .Contains(word, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.Head.Equals(state.Query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    internal static int PageSize(int width, int height) => Math.Max(1, Math.Min(height, 161) - (width >= 110 ? 12 : width >= 70 ? 18 : 15));
    internal static IReadOnlyList<string> BuildLines(IReadOnlyList<MenuCommand> commands, int selected, int width, int height)
        => BuildLines(commands, new MenuState { Selected = selected }, new MenuSession(), width, height, false);
    internal static IReadOnlyList<string> BuildLines(IReadOnlyList<MenuCommand> commands, MenuState state,
        MenuSession info, int width, int height, bool color)
    {
        int w = Math.Clamp(width - 1, 0, 500), h = Math.Clamp(height - 1, 0, 160);
        if (w == 0 || h == 0) return [];
        if (width < 40 || height < 15) return new[] { Clip(Text("請放大終端（40×15） / F2: CLI", "Resize terminal (40x15) / F2: CLI"), w), Clip(CommandPrompt, w) }.Take(h).ToArray();
        var paint = new MenuPalette(color);
        string Row(string content, MenuTone tone = MenuTone.Normal) => paint.Cell(content, w, tone);
        var lines = new List<string>
        {
            Row("  " + CliLocalization.DisplayName + " [TUI BETA]  /  " + Text("命令工作台", "COMMAND WORKSPACE") + "   v" + AppInfo.ShortVersion, MenuTone.Brand),
            Row("  Advancements — " + CliLocalization.Translate(AppInfo.Motto), MenuTone.Muted),
            Row("  " + info.RuntimeStatus, MenuTone.Muted),
            Row("  " + Text("診斷", "Diagnostics") + ": " + (info.Diagnostics ? "ON" : "OFF")
                + "  " + Text("高風險", "High risk") + ": " + (info.HardwareRisk ? "ON" : "OFF")
                + "  |  " + Text("快取", "Cache") + ": " + (info.CachedFacts is int count ? $"{count:N0}" : "—")
                + "  |  " + Text("歷史", "History") + $": {info.HistoryCount}", MenuTone.Muted),
            Row(new string('─', w), MenuTone.Rule),
        };
        if (state.Help)
        {
            foreach (string line in HelpLines()) foreach (string wrapped in Wrap(line, w - 4)) lines.Add(Row("  " + wrapped));
        }
        else
        {
            var categories = Categories(commands); var entries = Filter(commands, state, info);
            int selected = Math.Clamp(state.Selected, 0, Math.Max(0, entries.Count - 1));
            var entry = entries.Count > 0 ? entries[selected] : null;
            string title = state.Recent ? Text("最近命令", "Recent commands") : state.Category == 0 ? Text("全部命令", "All commands")
                : MenuText(categories[Math.Clamp(state.Category, 0, categories.Count - 1)]);
            lines.Add(Row("  " + title + $"  {entries.Count}/{commands.Count}   "
                + (state.Searching ? Text("搜尋 > ", "Search > ") + state.Query + "_" : state.Query.Length > 0 ? "/ " + state.Query + "   [Esc: " + Text("清除", "clear") + "]"
                    : Text("/ 搜尋命令   左右鍵切換分類", "/ Search commands   Left/Right: categories")), state.Searching ? MenuTone.Focus : MenuTone.Normal));
            int bodyHeight = PageSize(width, height), start = selected / bodyHeight * bodyHeight;
            bool wide = width >= 110; int navWidth = wide ? 22 : 0, detailWidth = wide ? Math.Clamp(w / 3, 32, 52) : 0;
            int commandWidth = wide ? w - navWidth - detailWidth - 4 : w;
            var detail = DetailLines(entry, wide ? detailWidth - 2 : w - 4);
            lines.Add(wide ? paint.Cell(" " + Text("分類", "CATEGORIES"), navWidth, MenuTone.Muted) + "  "
                + paint.Cell(" " + Text("命令", "COMMANDS"), commandWidth, MenuTone.Muted) + "  " + paint.Cell(" " + Text("用法預覽", "PREVIEW"), detailWidth, MenuTone.Muted)
                : Row("  " + Text("命令", "COMMANDS") + "       " + Text("Enter 執行 / Tab 輸入", "Enter: run / Tab: command"), MenuTone.Muted));
            for (int row = 0; row < bodyHeight; row++)
            {
                int index = start + row;
                string commandLine = index < entries.Count ? (index == selected ? "> " : "  ") + MenuText(entries[index].Name) : "";
                if (commandWidth >= 68 && index < entries.Count) commandLine = Pad(Clip(commandLine, 29), 30) + MenuText(entries[index].Summary);
                if (entries.Count == 0 && row == 0) commandLine = "  " + Text("沒有符合的命令", "No matching commands");
                string commandCell = paint.Cell(commandLine, commandWidth, index == selected && entries.Count > 0 ? MenuTone.Selected : MenuTone.Normal);
                if (wide)
                {
                    string category = row < categories.Count ? (row == state.Category && !state.Recent ? "> " : "  ")
                        + (row == 0 ? Text("全部命令", "All commands") : MenuText(categories[row])) : "";
                    if (row == categories.Count + 1) category = "F4 " + Text("最近命令", "Recent commands");
                    if (row == bodyHeight - 2) category = Text("左右鍵切換分類", "Left/Right: category");
                    if (row == bodyHeight - 1) category = $"{Math.Min(start + 1, entries.Count)}-{Math.Min(start + bodyHeight, entries.Count)} / {entries.Count}";
                    lines.Add(paint.Cell(category, navWidth, row == state.Category && !state.Recent ? MenuTone.Focus : MenuTone.Muted)
                        + "  " + commandCell + "  " + paint.Cell(row < detail.Count ? detail[row] : "", detailWidth, MenuTone.Panel));
                }
                else lines.Add(commandCell);
            }
            if (!wide)
            {
                lines.Add(Row(new string('─', w), MenuTone.Rule));
                foreach (string line in detail.Take(width >= 70 ? 5 : 2)) lines.Add(Row("  " + line, MenuTone.Panel));
            }
        }
        if (lines.Count > h - 4) lines.RemoveRange(h - 4, lines.Count - (h - 4));
        while (lines.Count < h - 4) lines.Add(Row(""));
        string last = state.LastCommand is null ? Text("準備就緒；選擇命令後才執行。", "Ready. Commands run only when you choose them.")
            : $"{Text("上次", "Last")}: {state.LastCommand}   exit {state.LastExit}   {state.LastSeconds:0.00}s";
        lines.Add(Row("  " + last, state.LastExit is > 0 ? MenuTone.Warning : MenuTone.Muted));
        lines.Add(Row("  " + (width < 70 ? "F1 ?  F2 CLI  F6: " + CliLocalization.LanguageLabel
            : Text("F1 說明  F2 CLI  / 搜尋  F4 最近  F6 語言", "F1 Help  F2 CLI  / Search  F4 Recent  F6 Language") + " · " + CliLocalization.LanguageLabel), MenuTone.Keybar));
        lines.Add(Row("  " + Text("Enter 執行  Tab/: 命令  Esc 返回  F10 離開", "Enter Run  Tab/: Command  Esc Back  F10 Quit"), MenuTone.Keybar));
        lines.Add(Row(CommandPrompt, MenuTone.Keybar));
        return lines;
    }
    private static IReadOnlyList<string> DetailLines(MenuCommand? entry, int width)
    {
        if (entry is null) return Wrap(Text("調整搜尋或分類；Esc 清除搜尋。", "Try another search or category. Esc clears the filter."), width);
        var result = new List<string>(); void Add(string text) => result.AddRange(Wrap(text, width));
        Add(MenuText(entry.Summary)); Add(""); Add(Text("用法", "USAGE"));
        Add(MenuText(string.IsNullOrEmpty(entry.Usage) ? entry.Name : entry.Usage));
        if (entry.Examples is { Count: > 0 }) { Add(""); Add(Text("範例", "EXAMPLE")); foreach (string example in entry.Examples.Take(2)) Add(MenuText(example)); }
        Add(""); Add(Text("執行方式", "EXECUTION"));
        Add(entry.NeedsInput ? Text("先編輯參數，再按 Enter 執行。", "Edit the arguments, then press Enter to run.") : Text("Enter 立即執行這個命令。", "Enter runs this command."));
        if (entry.Head is "safety" or "deepbench" or "elevate" or "ipc") Add(Text("保留原命令的權限、風險閘門與逐項確認。", "The original permission, risk and consent checks apply."));
        else if (entry.Head is "facts" or "refresh" or "health" or "domain" or "page" or "fact") Add(Text("共用會話快取；首次查詢可能需要採集。", "Uses the session cache. The first query may collect data."));
        else if (entry.Head is "top" or "dash" or "surface") Add(Text("即時輸出保留原控制方式；依畫面提示停止。", "Live output keeps its original controls; follow its stop hint."));
        else Add(Text("與 CLI 使用同一個命令執行器。", "Uses the same executor as the CLI."));
        return result;
    }
    private static IEnumerable<string> HelpLines()
    {
        yield return CliLocalization.TuiStatus;
        yield return Text("鍵盤操作", "KEYBOARD GUIDE"); yield return "";
        yield return Text("上下 / PgUp / PgDn / Home / End：選擇命令", "Up/Down / PgUp / PgDn / Home / End: select commands");
        yield return Text("左右鍵：切換命令分類", "Left/Right: switch command categories");
        yield return Text("/ 或 F3：搜尋；Enter 保留篩選，Esc 撤銷，Ctrl+U 清空", "/ or F3: search; Enter keeps the filter, Esc cancels, Ctrl+U clears");
        yield return Text("Enter：執行；有參數的命令先進入輸入器", "Enter: run; commands with arguments open the editor first");
        yield return Text("直接打字或 Tab：底部命令列；Tab 補全，Shift+Tab 反向，Esc 返回", "Type or Tab: bottom command line; Tab completes, Shift+Tab reverses, Esc returns");
        yield return Text("F4：本次會話最近命令；Enter 再次執行", "F4: recent commands; Enter runs the selected command again");
        yield return Text("help／book：上下選取、Enter 開啟、Esc 上層；全文左右換節，Enter 返回選單", "help/book: Up/Down select, Enter opens, Esc goes back; Left/Right changes sections");
        yield return Text("F2 或 cli：返回 CLI；tui 再次進入選單", "F2 or cli: CLI; tui opens the menu again");
        yield return Text("F6 或空命令列 Alt+K：繁體中文 → 簡體中文 → English；普通 k 可輸入", "F6 or Alt+K at an empty prompt: Traditional > Simplified > English; plain k types normally");
        yield return Text("F10 或 exit：結束；F1 / Esc 關閉說明", "F10 or exit: quit; F1 / Esc closes this guide");
        yield return ""; yield return Text("導覽與搜尋不採集硬體，也不改變風險開關。", "Browsing and searching do not collect hardware data or change risk controls.");
    }
    internal static string CommandPrompt => Text("> 直接輸入命令 · Tab 補全 · 例如 help、book", "> Type a command · Tab completes · e.g. help, book");
    internal static int ResultPageSize(int height) => Math.Max(1, Math.Min(height, 161) - 9);
    internal static IReadOnlyList<string> BuildResultLines(string command, string result, int exitCode, double seconds,
        MenuResultInfo? navigation, int selected, int offset, int width, int height, bool color, string runtimeStatus = "")
    {
        int w = Math.Clamp(width - 1, 0, 500), h = Math.Clamp(height - 1, 0, 160);
        if (w == 0 || h == 0) return [];
        if (width < 40 || height < 10) return new[] { Clip("F2 CLI / Esc", w), Clip(CommandPrompt, w) }.Take(h).ToArray();
        var paint = new MenuPalette(color);
        string Row(string value, MenuTone tone = MenuTone.Normal) => paint.Cell(value, w, tone);
        var entries = exitCode == 0 ? navigation?.Entries : null;
        bool selectable = entries is { Count: > 0 };
        int page = ResultPageSize(height);
        var body = selectable ? Array.Empty<string>() : Wrap(result, Math.Max(1, w - 4));
        int total = selectable ? entries!.Count : body.Count;
        selected = Math.Clamp(selected, 0, Math.Max(0, total - 1));
        int start = selectable ? selected / page * page : Math.Clamp(offset, 0, Math.Max(0, total - page));
        string title = navigation?.Title ?? Text("命令結果", "COMMAND RESULT");
        var lines = new List<string>
        {
            Row("  " + CliLocalization.DisplayName + " [TUI BETA]  /  " + MenuText(title), MenuTone.Brand),
            Row("  " + runtimeStatus, MenuTone.Muted),
            Row("  " + command + $"  ·  exit {exitCode} / {seconds:0.00}s", exitCode == 0 ? MenuTone.Muted : MenuTone.Warning),
            Row("  " + (selectable ? Text("可選項", "SELECTABLE") : Text("內容", "CONTENT"))
                + $"  {Math.Min(start + 1, total)}-{Math.Min(start + page, total)} / {total}"
                + (selectable ? Text("  ·  上下選取，Enter 開啟", "  ·  Up/Down selects, Enter opens") : ""), MenuTone.Muted),
            Row(new string('─', w), MenuTone.Rule),
        };
        for (int row = 0; row < page; row++)
        {
            int index = start + row;
            if (selectable && index < total)
            {
                var entry = entries![index];
                int nameWidth = Math.Clamp(w / 3, 15, 36);
                string label = Pad(Clip(MenuText(entry.Name), nameWidth - 1), nameWidth) + MenuText(entry.Summary);
                lines.Add(Row((index == selected ? "> " : "  ") + label, index == selected ? MenuTone.Selected : MenuTone.Normal));
            }
            else lines.Add(Row("  " + (!selectable && index < total ? body[index] : "")));
        }
        string controls = selectable ? Text("上下 選取  PgUp/PgDn 翻頁  Enter 開啟", "Up/Down Select  PgUp/PgDn Page  Enter Open")
            : Text("上下/PgUp/PgDn 捲動  Home/End 首尾  Enter 選單", "Up/Down/PgUp/PgDn Scroll  Home/End  Enter Menu");
        if (navigation?.PreviousCommand is not null || navigation?.NextCommand is not null)
            controls = Text("上下/PgUp/PgDn 捲動  左右 上/下一節", "Up/Down/PgUp/PgDn Scroll  Left/Right Previous/Next");
        lines.Add(Row("  " + controls, MenuTone.Keybar));
        lines.Add(Row("  " + Text("Esc 返回  F1 指令書  F2 CLI  F6 語言", "Esc Back  F1 Commands  F2 CLI  F6 Language") + " · " + CliLocalization.LanguageLabel, MenuTone.Keybar));
        lines.Add(Row(CommandPrompt, MenuTone.Keybar));
        return lines.Take(h).ToArray();
    }
    internal static (string Text, int Column) InputLine(string text, int caret, int width)
    {
        width = Math.Max(1, width);
        caret = Math.Clamp(caret, 0, text.Length);
        if (caret > 0 && caret < text.Length && char.IsLowSurrogate(text[caret])) caret--;
        int available = Math.Max(1, width - 3), start = 0;
        while (start < caret && Tui.VisibleLength(text[start..caret]) >= available)
            start += char.IsHighSurrogate(text[start]) && start + 1 < text.Length ? 2 : 1;
        string prefix = width >= 3 ? (start > 0 ? ">‹" : "> ") : ">";
        string visible = Clip(text[start..], Math.Max(0, width - prefix.Length));
        return (Clip(prefix + visible, width), Math.Min(width - 1, prefix.Length + Tui.VisibleLength(text[start..caret])));
    }
    internal static IReadOnlyList<string> Wrap(string text, int width)
    {
        width = Math.Max(1, width); var lines = new List<string>();
        foreach (string paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = new StringBuilder(); int cells = 0;
            foreach (var rune in paragraph.EnumerateRunes())
            {
                string value = rune.ToString(); int size = Tui.VisibleLength(value);
                if (cells + size > width && cells > 0) { lines.Add(line.ToString()); line.Clear(); cells = 0; }
                if (size <= width) { line.Append(value); cells += size; }
            }
            lines.Add(line.ToString());
        }
        return lines;
    }
    private static string Pad(string text, int width) => text + new string(' ', Math.Max(0, width - Tui.VisibleLength(text)));
    internal static string Clip(string text, int width)
    {
        if (width <= 0) return "";
        if (Tui.VisibleLength(text) <= width) return text;
        var result = new StringBuilder(); int used = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            string part = rune.ToString(); int cells = Tui.VisibleLength(part);
            if (used + cells > width - 1) break;
            result.Append(part); used += cells;
        }
        return result.Append('…').ToString();
    }
}
internal enum MenuTone { Normal, Muted, Rule, Brand, Focus, Selected, Panel, Warning, Keybar }
/// <summary>Swiss red / white / charcoal, independent of the user's terminal palette.</summary>
internal sealed class MenuPalette(bool color)
{
    internal const string Base = "\x1b[0m\x1b[38;2;239;239;242m\x1b[48;2;17;17;20m";
    internal string Cell(string text, int width, MenuTone tone = MenuTone.Normal)
    {
        text = InteractiveMenu.Clip(text.Replace('\r', ' ').Replace('\n', ' '), width);
        text += new string(' ', Math.Max(0, width - Tui.VisibleLength(text)));
        if (!color) return text;
        string style = tone switch
        {
            MenuTone.Brand => "\x1b[1m\x1b[38;2;255;255;255m\x1b[48;2;175;5;17m",
            MenuTone.Muted => "\x1b[38;2;173;173;184m", MenuTone.Rule => "\x1b[38;2;89;89;101m",
            MenuTone.Focus => "\x1b[1m\x1b[38;2;255;100;109m",
            MenuTone.Selected => "\x1b[1m\x1b[38;2;255;255;255m\x1b[48;2;102;21;31m",
            MenuTone.Panel => "\x1b[48;2;27;27;32m", MenuTone.Warning => "\x1b[38;2;255;190;99m",
            MenuTone.Keybar => "\x1b[38;2;222;222;230m\x1b[48;2;36;36;43m", _ => "",
        };
        return Base + style + text + Base;
    }
}
internal sealed class MenuOutputBuffer(TextWriter? passthrough = null) : TextWriter
{
    internal const int Capacity = 1_048_576;
    private readonly StringBuilder _text = new(); private readonly object _gate = new();
    internal long Dropped { get; private set; }
    public override Encoding Encoding => Encoding.UTF8;
    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));
    public override void Write(ReadOnlySpan<char> buffer) => Write(buffer.ToString());
    public override void Write(char value) => Write(value.ToString());
    public override void Write(string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        lock (_gate)
        {
            passthrough?.Write(value);
            int overflow = Math.Max(0, _text.Length + value.Length - Capacity);
            if (overflow > 0)
            {
                int remove = Math.Min(overflow, _text.Length); _text.Remove(0, remove); Dropped += remove;
                if (overflow > remove) { int skip = overflow - remove; Dropped += skip; value = value[skip..]; }
            }
            _text.Append(value);
        }
    }
    public override string ToString() { lock (_gate) return _text.ToString(); }
    internal void BeginFrame() { lock (_gate) { _text.Clear(); Dropped = 0; } }
    internal string PlainText()
    {
        string text = Regex.Replace(ToString(), @"\x1b\[[0-?]*[ -/]*[@-~]|\x1b\][^\a]*(?:\a|\x1b\\)", "");
        // A carriage return rewrites the current terminal row (e.g. spinner frames).
        // Keep the final version of each row rather than replaying every animation tick.
        text = string.Join("\n", text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n').Select(line => line[(line.LastIndexOf('\r') + 1)..]));
        return Dropped == 0 ? text : InteractiveMenu.Text("較早的輸出已省略：", "Earlier output omitted: ") + Dropped + " chars\n" + text;
    }
    // Only offline presentation callbacks may be captured here. Never replay the executor.
    internal static string CapturePresentation(Action render)
    {
        var stdout = Console.Out; var stderr = Console.Error;
        bool captured = Tui.IsOutputCaptured;
        using var buffer = new MenuOutputBuffer();
        try
        {
            Tui.IsOutputCaptured = true;
            Console.SetOut(CliLocalization.WrapWriter(buffer)); Console.SetError(CliLocalization.WrapWriter(buffer));
            render();
            return buffer.PlainText();
        }
        finally
        {
            Console.SetOut(stdout); Console.SetError(stderr); Tui.IsOutputCaptured = captured;
        }
    }
}
internal sealed class ConsoleMenuTerminal(Func<string, Action<string, int, string?>, ConsoleKeyInfo?, string?> readCommand,
    Func<string, MenuResultInfo?>? resultInfo = null) : IMenuTerminal
{
    private bool _cursor, _controlC, _entered, _capture, _pager, _usingAlt, _previousCapture;
    private int _lastWidth, _lastHeight, _offset, _exit, _selected;
    private string _command = "", _result = "";
    private CliLanguage _resultLanguage;
    private TextWriter? _stdout, _stderr; private MenuOutputBuffer? _buffer;
    private Action? _previousFrame;
    private IReadOnlyList<string> _frame = [];
    private MenuResultInfo? _navigation;
    private readonly Stopwatch _elapsed = new();
    public bool IsInteractive => !Console.IsInputRedirected && !Console.IsOutputRedirected;
    public bool SupportsColor => Tui.AnsiEnabled && !Tui.Legacy;
    public int Width { get { try { return Console.WindowWidth; } catch { return 80; } } }
    public int Height { get { try { return Console.WindowHeight; } catch { return 24; } } }
    public MenuCommand? ResultSelection => _exit == 0 && _navigation?.Entries is { Count: > 0 } entries
        ? entries[Math.Clamp(_selected, 0, entries.Count - 1)] : null;
    public string? ResultBackCommand => _navigation?.ParentCommand;
    public string? ResultPreviousCommand => _navigation?.PreviousCommand;
    public string? ResultNextCommand => _navigation?.NextCommand;
    public void Enter()
    {
        _cursor = Console.CursorVisible; _controlC = Console.TreatControlCAsInput; _entered = true;
        EnterScreen(); Console.TreatControlCAsInput = true; Console.CursorVisible = false;
    }
    private void RestoreWriters()
    {
        if (_stdout is not null) Tui.BeginOutputFrame = _previousFrame;
        if (_stdout is not null) Tui.IsOutputCaptured = _previousCapture;
        if (_stdout is not null) Console.SetOut(_stdout);
        if (_stderr is not null) Console.SetError(_stderr);
        _stdout = _stderr = null;
    }
    private void EnterScreen()
    {
        if (!SupportsColor || _usingAlt) return;
        Console.Write("\x1b[?1049h" + MenuPalette.Base + "\x1b[2J\x1b[H"); _usingAlt = true;
    }
    private void LeaveScreen()
    {
        if (!_usingAlt) return;
        Console.Write("\x1b[0m\x1b[?1049l"); _usingAlt = false;
    }
    public void Leave()
    {
        if (!_entered) return;
        RestoreWriters();
        try { LeaveScreen(); }
        finally { Console.TreatControlCAsInput = _controlC; Console.CursorVisible = _cursor; _entered = false; }
    }
    public void Render(IReadOnlyList<string> lines) { EnterScreen(); _pager = false; Draw(lines); }
    private void Draw(IReadOnlyList<string> lines)
    {
        int width = Width, height = Height;
        _frame = lines.Take(Math.Max(1, height - 1)).ToArray();
        Console.CursorVisible = false;
        if (SupportsColor)
        {
            var frame = new StringBuilder(MenuPalette.Base + "\x1b[H");
            for (int i = 0; i < _frame.Count; i++)
            {
                frame.Append("\x1b[2K").Append(_frame[i]);
                if (i < _frame.Count - 1) frame.Append("\r\n");
            }
            // Clear the reserved final row as well; a prior result or a resize must not leave stale text.
            frame.Append("\x1b[J");
            Console.Write(frame.ToString());
        }
        else { Console.Clear(); foreach (string line in _frame) Console.WriteLine(line); }
        _lastWidth = width; _lastHeight = height;
    }
    public ConsoleKeyInfo ReadKey()
    {
        while (!Console.KeyAvailable)
        {
            if (_lastWidth != Width || _lastHeight != Height) return default;
            Thread.Sleep(40);
        }
        return Console.ReadKey(true);
    }
    public string? ReadCommand(string initial, ConsoleKeyInfo? firstKey = null)
    {
        try { return readCommand(initial, RenderInput, firstKey); }
        finally { Console.CursorVisible = false; }
    }
    private void RenderInput(string text, int caret, string? hint)
    {
        int w = Math.Max(1, Width - 1), h = Math.Max(1, Math.Min(Height - 1, 160));
        var lines = _frame.Take(h).ToList();
        while (lines.Count < h) lines.Add("");
        var paint = new MenuPalette(SupportsColor);
        var input = InteractiveMenu.InputLine(text, caret, w);
        lines[^1] = paint.Cell(input.Text, w, MenuTone.Keybar);
        if (lines.Count > 1) lines[^2] = paint.Cell(hint ?? InteractiveMenu.Text(
            "Tab 補全 · Shift+Tab 反向 · 上下歷史 · Enter 執行 · Esc 返回 · F2 CLI",
            "Tab Complete · Shift+Tab Reverse · Up/Down History · Enter Run · Esc Back · F2 CLI"), w, MenuTone.Focus);
        Draw(lines);
        Console.SetCursorPosition(input.Column, lines.Count - 1); Console.CursorVisible = true;
    }
    public void BeginCommand(string command)
    {
        _command = command; _offset = _selected = 0; _elapsed.Restart();
        _navigation = resultInfo?.Invoke(command);
        _capture = CapturesSnapshot(command);
        if (!_capture) LeaveScreen();
        if (SupportsColor) Console.Write("\x1b[0m");
        if (_capture) Console.Clear();
        Console.CursorVisible = true; Console.TreatControlCAsInput = _controlC;
        Console.WriteLine(InteractiveMenu.Text("執行", "RUNNING") + "  > " + command);
        _previousCapture = Tui.IsOutputCaptured; Tui.IsOutputCaptured = _capture;
        _stdout = Console.Out; _stderr = Console.Error;
        _buffer = new MenuOutputBuffer(_stdout);
        _previousFrame = Tui.BeginOutputFrame; Tui.BeginOutputFrame = _buffer.BeginFrame;
        Console.SetOut(CliLocalization.WrapWriter(_buffer)); Console.SetError(CliLocalization.WrapWriter(_buffer));
    }
    // Snapshot queries belong in the result pager by default; only real terminal
    // interactions need cursor-controlled output. Both paths retain their output.
    internal static bool CapturesSnapshot(string command)
        => command.TrimStart().Split(' ')[0].ToLowerInvariant()
            is not ("top" or "dash" or "surface" or "mascot" or "吉祥物" or "elevate");
    public void CommandCompleted(int exitCode)
    {
        _elapsed.Stop(); RestoreWriters(); _exit = exitCode;
        Console.TreatControlCAsInput = true; Console.CursorVisible = false; _pager = true;
        _result = _buffer!.PlainText();
        _buffer.Dispose(); _buffer = null; _capture = false;
        if (string.IsNullOrWhiteSpace(_result))
            _result = InteractiveMenu.Text("命令沒有輸出文字。", "The command produced no text output.");
        _resultLanguage = CliLocalization.Current;
        EnterScreen(); RenderResult();
    }
    private void RenderResult()
    {
        _navigation = resultInfo?.Invoke(_command);
        if (_resultLanguage != CliLocalization.Current && _exit == 0 && _navigation?.RenderText is { } render)
        {
            _result = render();
            _offset = Math.Clamp(_offset, 0, Math.Max(0, InteractiveMenu.Wrap(_result, Math.Max(1, Width - 5)).Count
                - InteractiveMenu.ResultPageSize(Height)));
        }
        _resultLanguage = CliLocalization.Current;
        Draw(InteractiveMenu.BuildResultLines(_command, _result, _exit, _elapsed.Elapsed.TotalSeconds,
            _navigation, _selected, _offset, Width, Height, SupportsColor, SessionStatus.Summary()));
    }
    public bool HandleResultKey(ConsoleKeyInfo key)
    {
        if (!_pager) return false;
        int page = InteractiveMenu.ResultPageSize(Height);
        bool select = _exit == 0 && _navigation?.Entries is { Count: > 0 };
        int count = select ? _navigation!.Entries!.Count : InteractiveMenu.Wrap(_result, Math.Max(1, Width - 5)).Count;
        int current = select ? _selected : _offset;
        int value = key.Key switch
        {
            ConsoleKey.UpArrow => current - 1, ConsoleKey.DownArrow => current + 1,
            ConsoleKey.PageUp => current - page, ConsoleKey.PageDown => current + page,
            ConsoleKey.Home => 0, ConsoleKey.End => int.MaxValue / 2, _ => current,
        };
        value = Math.Clamp(value, 0, Math.Max(0, count - (select ? 1 : page)));
        if (select) _selected = value; else _offset = value;
        RenderResult(); return true;
    }
}
