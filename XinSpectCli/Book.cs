using System.Reflection;
using System.IO;
using System.Text;

using static XinSpectCli.Tui;

namespace XinSpectCli;

/// <summary>
/// Offline operational guide plus the retained technical reference. U-prefixed IDs
/// identify the new bilingual guide; original numeric and appendix IDs remain valid.
/// </summary>
internal static class Book
{
    private sealed record Section(string Number, string Title, string PartTitle, int StartLine, int EndLine);

    private static string[] Markdown = [];
    private static readonly List<Section> Sections = [];
    private static bool _english;

    static Book()
    { Load(); }

    private static string LoadDocument(Assembly asm, string filename)
    {
        string? resource = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(filename, StringComparison.OrdinalIgnoreCase));
        if (resource is not null)
        {
            using var stream = asm.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        foreach (string path in new[] { Path.Combine(AppContext.BaseDirectory, "docs", filename), Path.Combine(AppContext.BaseDirectory, filename) })
            if (File.Exists(path)) return File.ReadAllText(path, Encoding.UTF8);
        throw new FileNotFoundException("Offline book document missing: " + filename);
    }

    private static void EnsureLanguage()
    { if (_english != (CliLocalization.Current == CliLanguage.English)) Load(); }

    private static void Load()
    {
        _english = CliLocalization.Current == CliLanguage.English;
        Sections.Clear();
        var asm = Assembly.GetExecutingAssembly();
        // P4-28：資源名與嵌入物對齊——v3.18 把嵌入物由 README.md 換成 docs/百科-v3.17.md 時
        // 沒同步這裡的查找名，book 一直以「找不到嵌入的百科資源」收場。查找順序：
        // 本組件嵌入（按尾名匹配，防命名慣例漂移）→ exe 旁 docs\ → exe 旁根目錄。
        // （Legacy 版已改為內容檔隨行、不再雙嵌；單檔發佈時 IncludeAllContentForSelfExtract
        // 會把內容檔打進 bundle、執行時解到 BaseDirectory，查找照樣命中。）
        string? markdown = null;
        string[] names = asm.GetManifestResourceNames();
        string? resName = names.FirstOrDefault(n => n.EndsWith("百科-v3.17.md", StringComparison.OrdinalIgnoreCase))
                       ?? names.FirstOrDefault(n => n.EndsWith("README.md", StringComparison.OrdinalIgnoreCase));
        if (resName is not null)
        {
            using var stream = asm.GetManifestResourceStream(resName)
                ?? throw new InvalidOperationException($"嵌入資源 {resName} 存在但無法開啟");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            markdown = reader.ReadToEnd();
        }
        else
        {
            string exeDir = AppContext.BaseDirectory;
            string[] candidates =
            [
                Path.Combine(exeDir, "docs", "百科-v3.17.md"),
                Path.Combine(exeDir, "百科-v3.17.md"),
            ];
            string? path = candidates.FirstOrDefault(File.Exists)
                ?? throw new InvalidOperationException(
                    "找不到百科：本組件未嵌入，且程式目錄（含 docs\\）也沒有 百科-v3.17.md——請隨 exe 發佈 docs\\百科-v3.17.md。");
            markdown = File.ReadAllText(path, Encoding.UTF8);
        }
        string guide = LoadDocument(asm, _english ? "XINSPECT-USER-GUIDE.en.md" : "XINSPECT-USER-GUIDE.zh-TW.md");
        Markdown = (guide + "\n\n## Reference encyclopedia\n\n" + markdown).Replace("\r\n", "\n").Split('\n');

        // 解析結構：## ＝ 部邊界（同時是節的結束），### ＝ 節起點
        string part = "（前言）";
        Section? current = null;
        bool fenced = false;
        for (int i = 0; i < Markdown.Length; i++)
        {
            string line = Markdown[i];
            if (line.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            if (fenced) continue;
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                if (current is not null) Sections[^1] = current with { EndLine = i - 1 };
                string head = line[4..].Trim();
                int sp = head.IndexOf(' ');
                string number = sp > 0 ? head[..sp] : "";
                string title = sp > 0 ? head[(sp + 1)..] : head;
                var appendix = System.Text.RegularExpressions.Regex.Match(head, @"^附錄\s+([A-Z](?:-\d+)?)\s+(.+)$");
                if (appendix.Success) { number = appendix.Groups[1].Value; title = appendix.Groups[2].Value; }
                current = new Section(number, title, part, i, Markdown.Length - 1);
                Sections.Add(current);
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (current is not null) Sections[^1] = current with { EndLine = i - 1 };
                part = line[3..].Trim();
                current = null;
            }
        }
    }

    /// <summary>書的總覽：部清單＋各部節數。</summary>
    public static void ShowToc(bool reference = false)
    {
        EnsureLanguage();
        var parts = Sections.GroupBy(s => s.PartTitle).Where(g => PartKey(g.Key) is string key && key.StartsWith('U') != reference).ToList();
        Console.WriteLine(Bold + CliLocalization.Text(reference ? "技術參考百科（保留原章號）" : "XinSpect 使用說明書・操作與診斷新版",
            reference ? "Technical encyclopedia (original Chinese reference)" : "XinSpect User Guide / Operations and Diagnostics") + Reset);
        Console.WriteLine(CliLocalization.Text("book U1 看操作；book U2 看權限；book U4 看風扇；book search <文字> 搜全文。",
            "book U1: controls; book U2: permissions; book U4: fans; book search <text>: full-text search."));
        Console.WriteLine();
        var rows = parts.Select(g => new[]
        {
            PartKey(g.Key) ?? "—",
            Bold + g.Key + Reset,
            g.Count().ToString(),
        }).ToArray();
        Tui.Table(["#", CliLocalization.Text("部", "Part"), CliLocalization.Text("節數", "Sections")], rows);
        Console.WriteLine();
        Console.WriteLine(CliLocalization.Text("book＝新版說明書；book reference＝技術參考百科；舊的 book 0–15 與附錄編號仍可直達。",
            "book opens the new guide; book reference opens the technical encyclopedia. Original book 0–15 and appendix IDs still work."));
    }
    private static string? PartKey(string title)
    {
        var m = System.Text.RegularExpressions.Regex.Match(title, @"^(?:第\s*([A-Z]?\d+)\s*部|Part\s+([A-Z]?\d+)\b)");
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }

    private static int? PartNumber(string title)
    {
        var match = System.Text.RegularExpressions.Regex.Match(title, @"^第\s*(\d+)\s*部");
        return match.Success && int.TryParse(match.Groups[1].Value, out int number) ? number : null;
    }

    /// <summary>依文件標題的實際部號列出所有節，包含第 0 部。</summary>
    public static void ShowPart(int partNumber) => ShowPart(partNumber.ToString());
    private static void ShowPart(string partNumber)
    {
        EnsureLanguage();
        var parts = Sections.GroupBy(s => s.PartTitle).ToList();
        var g = parts.FirstOrDefault(p => string.Equals(PartKey(p.Key), partNumber, StringComparison.OrdinalIgnoreCase));
        if (g is null)
        {
            Console.WriteLine(CliLocalization.Text($"沒有第 {partNumber} 部。", $"No part {partNumber}."));
            return;
        }
        Console.WriteLine($"{Bold}{g.Key}{Reset}");
        Console.WriteLine();
        var rows = g.Select(s => new[] { s.Number, s.Title }).ToArray();
        Tui.Table([CliLocalization.Text("節號", "Section"), CliLocalization.Text("標題", "Title")], rows);
        Console.WriteLine();
        Console.WriteLine(CliLocalization.Text($"book <節號> 讀全文（如 book {g.First().Number}）。", $"Use book <section>, for example book {g.First().Number}."));
    }

    /// <summary>顯示某一節全文（markdown 輕量轉純文字）。</summary>
    public static void ShowSection(string number)
    {
        EnsureLanguage();
        var sec = Sections.FirstOrDefault(s =>
            s.Number.Equals(number, StringComparison.OrdinalIgnoreCase));
        if (sec is null)
        {
            Console.WriteLine(CliLocalization.Text($"沒有節號 {number}。book 看目錄。", $"No section {number}. Use book for contents."));
            return;
        }
        Console.WriteLine($"{Bold}{sec.Number} {sec.Title}{Reset}");
        Console.WriteLine($"{Dim}（{sec.PartTitle}）{Reset}");
        Console.WriteLine();

        int width;
        try { width = Math.Max(12, Tui.CurrentWidth() - (Tui.IsOutputCaptured ? 5 : 2)); }
        catch { width = 100; }   // 重定向輸出時 WindowWidth 會丟 IOException，退回 100 欄
        for (int i = sec.StartLine + 1; i <= sec.EndLine; i++)
        {
            // 連續表格列整組交給 Tui.Table（對齊）；單行照舊渲染折行
            if (Markdown[i].TrimStart().StartsWith("|"))
            {
                var tableLines = new List<string>();
                while (i <= sec.EndLine && Markdown[i].TrimStart().StartsWith("|"))
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(Markdown[i], @"^\|[\s:\-|]+\|$"))   // 跳過表頭分隔列
                        tableLines.Add(Markdown[i]);
                    i++;
                }
                i--;
                if (tableLines.Count > 0)
                {
                    var rows = tableLines
                        .Select(t => System.Text.RegularExpressions.Regex.Replace(t, "`|[*]{2}", "")
                            .Trim('|').Split('|').Select(c => c.Trim()).ToArray())
                        .ToList();
                    var headers = rows[0];
                    var body = rows.Skip(1).Select(r => Enumerable.Range(0, headers.Length)
                        .Select(ci => ci < r.Length ? r[ci] : "").ToArray());
                    var overflow = rows.Skip(1).Count(r => r.Length > headers.Length);
                    Tui.Table(headers, body);
                    if (overflow > 0)
                        Console.WriteLine(CliLocalization.Text($"有 {overflow} 列超出表頭欄數；請核對原文。", $"{overflow} rows exceed the header column count; check the source document."));
                    Console.WriteLine();
                }
                continue;
            }
            string line = RenderLine(Markdown[i]);
            if (line.Length == 0) { Console.WriteLine(); continue; }
            // 依可見寬度折行（CJK 2 格）
            foreach (var chunk in Wrap(line, width))
                Console.WriteLine("  " + chunk);
        }
        Console.WriteLine();
        Console.WriteLine(CliLocalization.Text($"book 看目錄 ・ book {NextSectionHint(sec)} 讀下一節", $"book: contents / book {NextSectionHint(sec)}: next section"));
    }

    private static string NextSectionHint(Section sec)
    {
        int idx = Sections.IndexOf(sec);
        return idx >= 0 && idx + 1 < Sections.Count ? Sections[idx + 1].Number : sec.Number;
    }

    /// <summary>依節標題搜關鍵字（含節號與所屬部）。</summary>
    public static void Search(string keyword)
    {
        var hits = Sections
            .Where(s => s.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                     || s.Number.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                     || s.PartTitle.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Take(30)
            .ToList();
        if (hits.Count == 0)
        {
            Console.WriteLine(CliLocalization.Text($"節標題沒有命中「{keyword}」。用 book search <文字> 搜全文。", $"No title matches: {keyword}. Use book search <text> for full text."));
            return;
        }
        Console.WriteLine(CliLocalization.Text($"節標題命中「{keyword}」（最多列出 {hits.Count} 筆）", $"Title matches: {keyword} (showing up to {hits.Count})"));
        Console.WriteLine();
        var rows = hits.Select(s => new[] { s.Number, s.PartTitle, s.Title }).ToArray();
        Tui.Table([CliLocalization.Text("節號", "Section"), CliLocalization.Text("所屬部", "Part"), CliLocalization.Text("標題", "Title")], rows);
        Console.WriteLine();
        Console.WriteLine(CliLocalization.Text("book <節號> 讀全文。", "Use book <section> to read it."));
    }

    /// <summary>book 的分派：無參數＝目錄；純數字 N.M（或 N）＝節（部）；其他＝關鍵字。</summary>
    public static void Run(string? arg)
    {
        EnsureLanguage();
        if (string.IsNullOrWhiteSpace(arg)) { ShowToc(); return; }
        arg = arg.Trim();
        if (arg.Equals("guide", StringComparison.OrdinalIgnoreCase)) { ShowToc(); return; }
        if (arg.Equals("reference", StringComparison.OrdinalIgnoreCase)) { ShowToc(true); return; }
        if (arg.StartsWith("search ", StringComparison.OrdinalIgnoreCase)) { SearchFullText(arg[7..]); return; }
        if (Sections.Any(s => string.Equals(PartKey(s.PartTitle), arg, StringComparison.OrdinalIgnoreCase)))
        { ShowPart(arg); return; }
        if (arg.EndsWith('.'))
            arg = arg[..^1];
        if (Sections.Any(s => s.Number.Equals(arg, StringComparison.OrdinalIgnoreCase)))
        { ShowSection(arg); return; }
        if (int.TryParse(arg, out int part) && !arg.Contains('.'))
        {
            ShowPart(part);
            return;
        }
        if (arg.Contains('.') && arg.Split('.')[0].Length <= 2 && int.TryParse(arg.Split('.')[0], out _))
        {
            ShowSection(arg);
            return;
        }
        Search(arg);
    }

    internal static MenuResultInfo ResultInfo(string? arg)
    {
        EnsureLanguage();
        string title = InteractiveMenu.Text("使用說明書與技術百科", "USER GUIDE AND REFERENCE");
        arg = arg?.Trim().TrimEnd('.') ?? "";
        MenuCommand Link(string number, string label) => new("book " + number, "", label, Replay: "book " + number);
        if (arg.Length == 0 || arg is "guide" or "reference") return new MenuResultInfo(title, Sections.GroupBy(s => s.PartTitle)
            .Where(g => PartKey(g.Key) is string key && (arg.Length == 0 || key.StartsWith('U') != (arg == "reference")))
            .Select(g => Link(PartKey(g.Key)!, _english && !PartKey(g.Key)!.StartsWith('U')
                ? "Reference part " + PartKey(g.Key) + " (Chinese)" : g.Key)).ToArray());
        if (arg.StartsWith("search ", StringComparison.OrdinalIgnoreCase)) return new MenuResultInfo(title,
            FullTextMatches(arg[7..]).Take(40).Select(s => Link(s.Number, s.Title)).ToArray(), "book");
        if (arg.StartsWith('U') || arg.StartsWith('u'))
        {
            if (!arg.Contains('.')) return new MenuResultInfo(title, Sections.Where(s => string.Equals(PartKey(s.PartTitle), arg, StringComparison.OrdinalIgnoreCase))
                .Select(s => Link(s.Number, s.Title)).ToArray(), "book");
        }
        if (int.TryParse(arg, out int part) && !arg.Contains('.')) return new MenuResultInfo(title,
            Sections.Where(s => PartNumber(s.PartTitle) == part).Select(s => Link(s.Number, s.Title)).ToArray(), "book");
        if (Sections.Any(s => s.Number.Equals(arg, StringComparison.OrdinalIgnoreCase))
            || (arg.Contains('.') && arg.Split('.')[0].Length <= 2 && int.TryParse(arg.Split('.')[0], out _)))
        {
            int index = Sections.FindIndex(s => s.Number.Equals(arg, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? new MenuResultInfo(title, ParentCommand: "book")
                : new MenuResultInfo(title, ParentCommand: "book " + PartKey(Sections[index].PartTitle),
                    PreviousCommand: index > 0 ? "book " + Sections[index - 1].Number : null,
                    NextCommand: index + 1 < Sections.Count ? "book " + Sections[index + 1].Number : null);
        }
        return new MenuResultInfo(title, Sections.Where(s => s.Title.Contains(arg, StringComparison.OrdinalIgnoreCase)
            || s.Number.Contains(arg, StringComparison.OrdinalIgnoreCase) || s.PartTitle.Contains(arg, StringComparison.OrdinalIgnoreCase))
            .Take(30).Select(s => Link(s.Number, s.Title)).ToArray(), "book");
    }

    internal static IReadOnlyList<string> CompletionArguments(string prefix)
    {
        EnsureLanguage();
        return new[] { "guide", "reference", "search " }.Concat(Sections.Select(s => PartKey(s.PartTitle)).OfType<string>())
            .Concat(Sections.Select(s => s.Number)).Where(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();
    }

    private static IEnumerable<Section> FullTextMatches(string query)
    {
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [] : Sections.Where(s =>
        {
            string text = string.Join('\n', Markdown.Skip(s.StartLine).Take(s.EndLine - s.StartLine + 1));
            return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
        });
    }
    private static void SearchFullText(string query)
    {
        var hits = FullTextMatches(query).ToArray();
        Console.WriteLine(CliLocalization.Text($"全文搜尋：{query}；命中 {hits.Length} 節，最多列出 40 節。",
            $"Full-text search: {query}; {hits.Length} sections matched, showing up to 40."));
        Tui.Table([CliLocalization.Text("節號", "Section"), CliLocalization.Text("標題", "Title")], hits.Take(40).Select(s => new[] { s.Number, s.Title }));
    }

    // ── markdown 輕量渲染 ────────────────────────────────────────────────

    private static string RenderLine(string line)
    {
        if (line.StartsWith("```", StringComparison.Ordinal))
            return line.Length > 3 ? $"{Dim}{line[3..]}{Reset}" : "";
        if (line.StartsWith("| ", StringComparison.Ordinal) || line.StartsWith("|-", StringComparison.Ordinal))
        {
            if (line.StartsWith("|--", StringComparison.Ordinal)
                || System.Text.RegularExpressions.Regex.IsMatch(line, @"^\|[\s:\-|]+\|$")) return ""; // 表頭分隔列不印（錨定全行——P4-27：原 Contains("---|") 連含此子串的資料列一起吞）
            var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            return $"{Dim}│{Reset} " + string.Join($" {Dim}│{Reset} ", cells) + $" {Dim}│{Reset}";
        }
        // 標題 → 粗體；連結 → 只留文字；行內代碼反白
        line = System.Text.RegularExpressions.Regex.Replace(line, @"\[([^\]]+)\]\([^)]*\)", "$1");
        line = System.Text.RegularExpressions.Regex.Replace(line, @"\*\*(.+?)\*\*", m => $"{Bold}{m.Groups[1].Value}{Reset}");
        if (line.StartsWith("#### ", StringComparison.Ordinal)) return $"{Bold}{line[5..]}{Reset}";
        if (line.StartsWith("### ", StringComparison.Ordinal)) return $"{SwissRed}{Bold}■ {line[4..]}{Reset}";
        if (line.StartsWith("## ", StringComparison.Ordinal)) return $"{SwissRed}{Bold}■■ {line[3..]}{Reset}";
        if (line.StartsWith("- ", StringComparison.Ordinal)) return $"{Dim}・{Reset}{line[2..]}";
        if (line.StartsWith("> ", StringComparison.Ordinal)) return $"{Dim}▏{line[2..]}{Reset}";
        return line;
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
        var sb = new StringBuilder();
        int w = 0;
        foreach (char c in text)
        {
            int cw = char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.OtherLetter
                  || (c >= '\uFF01' && c <= '\uFF60') ? 2 : 1;
            if (w + cw > width - 2)
            {
                yield return sb.ToString();
                sb.Clear();
                w = 0;
            }
            sb.Append(c);
            w += cw;
        }
        if (sb.Length > 0) yield return sb.ToString();
    }
}
