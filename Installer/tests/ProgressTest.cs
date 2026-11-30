// 進度列的驗證程式：用反射把 XinSpectDeploy.exe 裡的 ProgressBar 叫出來跑一遍。
//
// 為什麼不重寫一份同樣的邏輯來測：重寫的那份再怎麼測都測不到出貨的那一份。
// 這裡直接載入編譯後的 exe、取得私有的巢狀類別、餵它一串假的位元組數，
// 然後檢查每一行印出來的寬度與內容。
//
// 用法（在 repo 根，改完 Install.cs 先跑 Tools\build-installer.ps1）：
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /out:%TEMP%\progtest.exe Installer\tests\ProgressTest.cs
//   %TEMP%\progtest.exe Installer\XinSpectDeploy.exe
//
// 它載入的是「編譯後的那支 exe」，不是原始碼：所以它同時在驗「出貨的版本」與
// 「Install.cs 改了有沒有重編」。全程用反射，不需要把安裝器的程式碼編進測試專案
// （那會多一個 Main，和 xunit 的進入點打架）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

internal static class ProgressTest
{
    private static int failures;

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what);
        if (!ok) failures++;
    }

    private static void CheckPanelWrapping(Type uiType)
    {
        MethodInfo wrap = uiType.GetMethod("WrapText", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo visible = uiType.GetMethod("VisibleLength", BindingFlags.Static | BindingFlags.Public);
        Check(wrap != null && visible != null, "Panel 有可見欄寬折行器");
        if (wrap == null || visible == null) return;

        string english = "Tip: Drive uc?id= links target files; folder-sharing pages open in a browser instead of pretending to be direct downloads.";
        string[] englishLines = (string[])wrap.Invoke(null, new object[] { english, 50 });
        Check(englishLines.Length > 1, "長英文提示會換行");
        bool englishFits = true;
        for (int i = 0; i < englishLines.Length; i++)
            if ((int)visible.Invoke(null, new object[] { englishLines[i] }) > 50) englishFits = false;
        Check(englishFits, "英文提示每列不超過 50 個可見欄");
        Check(string.Join(" ", englishLines) == english, "英文換行保留全部文字與詞間空格");

        string[] mixedWidth = (string[])wrap.Invoke(null, new object[] { " bbb界", 4 });
        bool mixedFits = true;
        for (int i = 0; i < mixedWidth.Length; i++)
            if ((int)visible.Invoke(null, new object[] { mixedWidth[i] }) > 4) mixedFits = false;
        Check(mixedFits && string.Concat(mixedWidth).Replace(" ", "") == "bbb界",
              "空格回退後仍重新檢查全形字寬");

        string chinese = "小知識：Drive 資料夾分享頁請使用瀏覽器，不要假裝是直接下載。";
        string[] chineseLines = (string[])wrap.Invoke(null, new object[] { chinese, 24 });
        Check(chineseLines.Length > 1, "長中文提示會換行");
        bool chineseFits = true;
        for (int i = 0; i < chineseLines.Length; i++)
            if ((int)visible.Invoke(null, new object[] { chineseLines[i] }) > 24) chineseFits = false;
        Check(chineseFits, "中文提示每列不超過 24 個可見欄");
        Check(string.Concat(chineseLines).Replace(" ", "") == chinese.Replace(" ", ""),
              "中文換行不遺失非空白字元");

        string styled = "\x1b[90m" + english + "\x1b[0m";
        FieldInfo fancy = uiType.GetField("Fancy", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        bool previousFancy = fancy != null && (bool)fancy.GetValue(null);
        if (fancy != null) fancy.SetValue(null, true);
        string[] styledLines = (string[])wrap.Invoke(null, new object[] { styled, 50 });
        Check(styledLines.Length > 1 && styledLines[0].EndsWith("\x1b[0m")
              && styledLines[1].StartsWith("\x1b[90m"), "ANSI 樣式在折行後延續並於每列重設");
        if (fancy != null) fancy.SetValue(null, previousFancy);

        MethodInfo panel = uiType.GetMethod("Panel", BindingFlags.Static | BindingFlags.Public);
        if (panel != null)
        {
            if (fancy != null) fancy.SetValue(null, true);
            TextWriter panelOut = Console.Out;
            StringWriter panelCapture = new StringWriter();
            try
            {
                Console.SetOut(panelCapture);
                panel.Invoke(null, new object[] { 96, "Deployment options · Enter a code and press Enter",
                    new[] { "[A] Desktop app", "[B] CLI terminal (embedded encyclopedia)", "[AC] Desktop + standalone encyclopedia", "[BC] CLI + standalone encyclopedia", "[C] Download encyclopedia only" }, english });
            }
            finally
            {
                Console.SetOut(panelOut);
                panelCapture.Dispose();
                if (fancy != null) fancy.SetValue(null, previousFancy);
            }
            string[] wideLines = panelCapture.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            bool wideFits = true;
            bool tipStart = false, tipContinuation = false, tipEnd = false;
            for (int i = 0; i < wideLines.Length; i++)
            {
                // BoxTop deliberately overlays the title on the border using CHA, so its
                // raw string length includes both the line and overprinted title. Check
                // actual content rows and the bottom border; their visible glyphs are linear.
                if (wideLines[i].IndexOf('│') >= 0 || wideLines[i].IndexOf('╰') >= 0)
                    if ((int)visible.Invoke(null, new object[] { wideLines[i] }) > 96) wideFits = false;
                if (wideLines[i].IndexOf("Tip:", StringComparison.Ordinal) >= 0) tipStart = true;
                if (wideLines[i].IndexOf("pretending to be direct downloads.", StringComparison.Ordinal) >= 0) tipContinuation = true;
                if (wideLines[i].IndexOf("downloads.", StringComparison.Ordinal) >= 0) tipEnd = true;
            }
            Check(wideFits && tipStart && tipContinuation && tipEnd, "截圖同款長提示在 96 欄紅框內折行且保留尾句");

            if (fancy != null) fancy.SetValue(null, false);
            TextWriter plainOut = Console.Out;
            StringWriter plainCapture = new StringWriter();
            try
            {
                Console.SetOut(plainCapture);
                panel.Invoke(null, new object[] { 20, "123456789012345", new string[0], "" });
            }
            finally
            {
                Console.SetOut(plainOut);
                plainCapture.Dispose();
                if (fancy != null) fancy.SetValue(null, previousFancy);
            }
            string[] plainLines = plainCapture.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            bool plainFits = plainLines.Length > 0;
            for (int i = 0; i < plainLines.Length; i++)
                if ((int)visible.Invoke(null, new object[] { plainLines[i] }) > 20) plainFits = false;
            Check(plainFits, "純文字模式邊界標題不超過 20 欄");

            TextWriter previousOut = Console.Out;
            StringWriter capture = new StringWriter();
            try
            {
                Console.SetOut(capture);
                panel.Invoke(null, new object[] { 16, "這是一個很長的標題內容", new[] { "這是一段會自動換行的部署器提示內容" }, "底部說明也會在狹窄視窗中自動換行" });
            }
            finally
            {
                Console.SetOut(previousOut);
                capture.Dispose();
            }
            string[] compactLines = capture.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            bool compactFits = true;
            for (int i = 0; i < compactLines.Length; i++)
                if ((int)visible.Invoke(null, new object[] { compactLines[i] }) > 16) compactFits = false;
            Check(compactLines.Length > 3 && compactFits, "窄於 20 欄時面板移除框線並包住標題／內容／說明");
        }
    }

    private static void CheckExecutableLanguage(Type installType)
    {
        MethodInfo choose = installType.GetMethod("UsesChineseInterface", BindingFlags.Static | BindingFlags.NonPublic);
        Check(choose != null, "下載檔名共用中文介面判斷");
        if (choose == null) return;
        string[] chinese = { "XinSpect部署器.exe", "XinSpectDeploy-zh-TC.exe",
            @"C:\Downloads\XINSPECTDEPLOY-ZH-TC.EXE", "XinSpectDeploy-zh-TW.exe",
            @"C:\Downloads\XINSPECTDEPLOY-ZH-TW.EXE" };
        for (int i = 0; i < chinese.Length; i++)
            Check((bool)choose.Invoke(null, new object[] { chinese[i] }), "中文下載名：" + chinese[i]);
        string[] english = { "XinSpectDeploy.exe", "XinSpect.exe",
            "XinSpectDeploy-zh-TC-extra.exe", "XinSpectDeploy-zh-TW-extra.exe", null, "" };
        for (int i = 0; i < english.Length; i++)
            Check(!(bool)choose.Invoke(null, new object[] { english[i] }), "不誤判英文或未知名稱：" + (english[i] ?? "null"));
    }

    private static int Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : @"Installer\XinSpectDeploy.exe";
        Assembly asm = Assembly.LoadFrom(Path.GetFullPath(exe));
        Type barType = asm.GetType("Install+ProgressBar", true);
        Type installType = asm.GetType("Install", true);
        Type uiType = asm.GetType("Install+Ui", true);

        Console.WriteLine("== 形態 ==");
        Check(barType != null, "找得到 Install+ProgressBar");
        Check(installType != null, "找得到 Install");
        Check(uiType != null, "找得到 Install+Ui（畫面件，Fancy 開關在這裡）");
        if (uiType != null) CheckPanelWrapping(uiType);
        CheckExecutableLanguage(installType);

        Console.WriteLine();
        Console.WriteLine("== 產品代碼與百科內容檢查 ==");
        CheckProductChoices(installType);
        CheckEncyclopediaValidation(installType);

        // ── 以反射呼叫私有的 Report / Line ──────────────────────────────
        object bar = Activator.CreateInstance(barType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { 1, 4 }, null);
        MethodInfo report = barType.GetMethod("Report", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo line = barType.GetMethod("Line", BindingFlags.Instance | BindingFlags.NonPublic);
        Check(report != null, "有 Report(long,long)");
        Check(line != null, "有 Line(long,long)");

        // 把視窗釘成 80 欄，讓「不得折行」這條斷言有固定基準。不釘的話，
        // 在 120 欄的終端上量到 82 字不是 bug，是我們量錯了對象——進度列本來就會
        // 跟著視窗長大。輸出被重導向時 SetWindowSize 會丟例外，那時 ProgressBar
        // 自己也會退回 80，兩條路都落在同一個基準上。
        try { Console.SetWindowSize(80, Math.Min(Console.WindowHeight, 25)); } catch { }

        Console.WriteLine();
        Console.WriteLine("== 行寬（模擬 80 欄主控台・純文字模式）==");

        long total = 38000000;   // 約 36 MB，和實際 XinSpect.exe 同級
        long[] marks = { 0, 1000000, 9500000, 19000000, 37999999, 38000000 };
        int maxLen = 0;
        foreach (long got in marks)
        {
            string text = Strip((string)line.Invoke(bar, new object[] { got, total }));
            maxLen = Math.Max(maxLen, text.Length);
            Console.WriteLine("  " + text);
            if (text.Length > 80)
                Check(false, "行寬 " + text.Length + " > 80（會折行，\\r 只能回到最後一行）");
        }
        Check(maxLen <= 80, "最寬一行 = " + maxLen + " 欄（<= 80）");

        // ── 沒有 Content-Length 的情況 ────────────────────────────────
        Console.WriteLine();
        Console.WriteLine("== 沒有 Content-Length ==");
        string unknown = Strip((string)line.Invoke(bar, new object[] { 12345678L, 0L }));
        Console.WriteLine("  " + unknown);
        Check(unknown.IndexOf("--:--") >= 0, "ETA 誠實寫 --:--");
        Check(unknown.IndexOf("%") < 0, "沒有分母時不編百分比");

        // ── Report 不應該爆；而且跑一段真的時間之後，速度與 ETA 要出現 ──────
        // 注意：這裡刻意讓它真的跑掉一些時間（不是全部塞在同一個毫秒），因為
        // 速度是「取樣區間內的位元組 ÷ 區間時間」，時間沒動就永遠除不出東西。
        Console.WriteLine();
        Console.WriteLine("== Report：速度與 ETA ==");
        object bar2 = Activator.CreateInstance(barType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new object[] { 2, 4 }, null);
        MethodInfo report2 = barType.GetMethod("Report", BindingFlags.Instance | BindingFlags.Public);

        long chunk = 512 * 1024;             // 模擬每 512 KB 回呼一次
        long sent = 0;
        bool threw = false;
        try
        {
            while (sent < total)
            {
                sent += chunk;
                report2.Invoke(bar2, new object[] { Math.Min(sent, total), total });
                // 每個 512 KB 停 20 ms ≈ 25 MB/s，整段約 1.5 秒。一定要跨過
                // ProgressBar 的 400 ms 取樣窗：它寧可先寫「--」也不拿 1 毫秒的
                // 區間去乘出一個好看的速度，所以餵太快就永遠看不到速度。
                System.Threading.Thread.Sleep(20);
            }
        }
        catch (Exception)
        {
            threw = true;
        }
        Check(!threw, "Report 全程沒有例外");

        // 跑完之後把最後那一行抓出來：此時應該已經有速度與 ETA
        string last = Strip((string)line.Invoke(bar2, new object[] { total / 2, total }));
        Console.WriteLine("  " + last);
        Check(last.IndexOf("-- MB/s") < 0, "有速度值（不是 --）");
        Check(last.IndexOf("ETA --:--") < 0, "有 ETA（不是 --:--）");
        Check(last.Length <= 80, "有速度/ETA 時行寬仍 <= 80（實際 " + last.Length + "）");

        // ── Fancy（ANSI 帶色）模式：同樣不得折行 ──────────────────────
        // 新版進度列在 Fancy 模式會給 ▓░ 填充條上品牌紅色碼——那些序列不佔顯示
        // 寬度，所以要剝掉再量。這裡翻 Ui.Fancy 開關，把同一組 marks 重量一遍。
        Console.WriteLine();
        Console.WriteLine("== 行寬（Fancy・ANSI 帶色模式）==");
        FieldInfo fancy = uiType != null
            ? uiType.GetField("Fancy", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            : null;
        Check(fancy != null, "找得到 Ui.Fancy 開關");
        if (fancy != null)
        {
            fancy.SetValue(null, true);
            maxLen = 0;
            foreach (long got in marks)
            {
                string text = Strip((string)line.Invoke(bar, new object[] { got, total }));
                maxLen = Math.Max(maxLen, text.Length);
            }
            Check(maxLen <= 80, "Fancy 模式最寬一行 = " + maxLen + " 欄（剝掉色碼後 <= 80）");
            string unknownFancy = Strip((string)line.Invoke(bar, new object[] { 12345678L, 0L }));
            Check(unknownFancy.IndexOf("--:--") >= 0 && unknownFancy.IndexOf("%") < 0,
                  "Fancy 模式同樣誠實：ETA --:--、不編百分比");
            fancy.SetValue(null, false);
        }

        Console.WriteLine();
        Console.WriteLine("== 真下載：RunDownload ==");
        RunDownloadChecks(installType, barType);

        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURE(S)");
        return failures == 0 ? 0 : 1;
    }

    private static void CheckProductChoices(Type installType)
    {
        MethodInfo parse = installType.GetMethod("ParseProductChoice", BindingFlags.Static | BindingFlags.NonPublic);
        Check(parse != null, "找得到產品代碼解析器");
        if (parse == null) return;

        CheckChoice(parse, "A", false, false, false);
        CheckChoice(parse, "B", true, false, false);
        CheckChoice(parse, "AC", false, true, false);
        CheckChoice(parse, "BC", true, true, false);
        CheckChoice(parse, "C", false, true, true);
        object[] invalid = { "AB", false, false, false };
        bool accepted = (bool)parse.Invoke(null, invalid);
        Check(!accepted, "拒絕未定義的產品代碼");
    }

    private static void CheckChoice(MethodInfo parse, string code, bool cli, bool encyclopedia, bool onlyEncyclopedia)
    {
        object[] args = { code, false, false, false };
        bool accepted = (bool)parse.Invoke(null, args);
        Check(accepted && (bool)args[1] == cli && (bool)args[2] == encyclopedia && (bool)args[3] == onlyEncyclopedia,
            code + " 對應正確下載內容");
    }

    private static void CheckEncyclopediaValidation(Type installType)
    {
        Type validationType = installType.GetNestedType("DownloadValidation", BindingFlags.NonPublic);
        MethodInfo looksLikeDownload = installType.GetMethod("LooksLikeDownload", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo asset = installType.GetField("EncyclopediaAsset", BindingFlags.Static | BindingFlags.NonPublic);
        Check(validationType != null && looksLikeDownload != null && asset != null, "百科驗證入口與資產名稱存在");
        if (validationType == null || looksLikeDownload == null || asset == null) return;

        string name = (string)asset.GetRawConstantValue();
        Check(name == "XinSpect-Encyclopedia.html", "百科資產名和發行資產契約一致");
        object htmlMode = Enum.Parse(validationType, "EncyclopediaHtml");
        string dir = Path.Combine(Path.GetTempPath(), "xinspect-installer-html-test");
        Directory.CreateDirectory(dir);
        string valid = Path.Combine(dir, "valid.html");
        string invalid = Path.Combine(dir, "invalid.html");
        string oversized = Path.Combine(dir, "oversized.html");
        try
        {
            File.WriteAllText(valid, "<!DOCTYPE html>\n<html lang=\"zh-Hant\"><head></head><body>" + new string('x', 256) + "</body></html>", new System.Text.UTF8Encoding(false));
            File.WriteAllText(invalid, "<!DOCTYPE html><html><body>not closed" + new string('x', 256), new System.Text.UTF8Encoding(false));
            using (FileStream fs = File.Create(oversized)) fs.SetLength(20L * 1024L * 1024L + 1L);

            Check((bool)looksLikeDownload.Invoke(null, new object[] { valid, htmlMode }), "接受 UTF-8 完整百科 HTML");
            Check(!(bool)looksLikeDownload.Invoke(null, new object[] { invalid, htmlMode }), "拒絕沒有閉合根標籤的 HTML");
            Check(!(bool)looksLikeDownload.Invoke(null, new object[] { oversized, htmlMode }), "拒絕超過 20 MiB 的 HTML");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    // 剝掉 ANSI CSI 序列（ESC [ … 終止位元組）：Fancy 模式的行裡有品牌紅色碼，
    // 序列不佔顯示寬度——「不得折行」斷言量的必須是剝完之後的可見寬度。
    // 這裡的實作與部署器 Ui.VisibleLength 的剝法同一口徑（ECMA-48 CSI）。
    private static string Strip(string s)
    {
        // 用 while 而不是 for：for 的 continue 會再跑一次 i++，每個 escape 後面
        // 多吃一個字元——部署器 Ui.VisibleLength 的註解裡記了這個陷阱。
        var sb = new System.Text.StringBuilder();
        int i = 0;
        while (i < s.Length)
        {
            if (s[i] == '\x1b')
            {
                i++;
                if (i < s.Length && s[i] == '[')
                {
                    i++;
                    while (i < s.Length && s[i] >= '\u0020' && s[i] <= '\u003f') i++;
                    if (i < s.Length && s[i] >= '\u0040' && s[i] <= '\u007e') i++;
                }
                continue;
            }
            sb.Append(s[i]);
            i++;
        }
        return sb.ToString();
    }

    // ── 真的起一個 HTTP 伺服器，讓 RunDownload 跑完整條路 ───────────────
    // 這一節要驗的是三件事，全部都不能只靠讀程式碼相信：
    //   1. 進度列真的會被畫出來（上一版栽在 WebClient 的同步下載根本不回呼進度）；
    //   2. Content-Length 對得上時不會誤判；
    //   3. 伺服器中途斷線時會丟例外並刪掉半截檔案——否則截減的 exe 有 MZ 頭、
    //      會過 LooksLikeProgram，那是比「下載失敗」更難查的假成功。
    private static void RunDownloadChecks(Type installType, Type barType)
    {
        MethodInfo run = installType.GetMethod("RunDownload",
            BindingFlags.Static | BindingFlags.NonPublic);
        Check(run != null, "找得到 RunDownload");
        if (run == null) return;

        int port = StartServer();
        Check(port > 0, "本地測試伺服器已啟動");
        if (port <= 0) return;

        string tmp = Path.Combine(Path.GetTempPath(), "xinspect-progress-test");
        Directory.CreateDirectory(tmp);

        // ① 完整下載
        string full = Path.Combine(tmp, "full.bin");
        try
        {
            object b = run.Invoke(null, new object[] {
                "http://127.0.0.1:" + port + "/full", full, 1, 4 });
        }
        catch (Exception e)
        {
            Check(false, "完整下載丟了例外：" + Inner(e));
        }
        Check(File.Exists(full), "完整下載留下檔案");
        if (File.Exists(full))
            Check(new FileInfo(full).Length == 6000000,
                  "大小 = 6,000,000（實際 " + new FileInfo(full).Length + "）");

        // ② 伺服器只回一半：必須丟例外，而且不能留檔
        string half = Path.Combine(tmp, "half.bin");
        string error = null;
        try
        {
            run.Invoke(null, new object[] {
                "http://127.0.0.1:" + port + "/half", half, 2, 4 });
        }
        catch (TargetInvocationException tie)
        {
            error = tie.InnerException.GetType().Name + ": " + tie.InnerException.Message;
        }
        catch (Exception e)
        {
            error = e.GetType().Name + ": " + e.Message;
        }
        Check(error != null, "斷線有丟例外（" + (error ?? "沒丟") + "）");
        Check(!File.Exists(half), "斷線後不留半截檔案");

        // ③ 沒有 Content-Length：要能收完，不能因為沒分母就當失敗
        string chunked = Path.Combine(tmp, "chunked.bin");
        try
        {
            run.Invoke(null, new object[] {
                "http://127.0.0.1:" + port + "/chunked", chunked, 3, 4 });
            Check(File.Exists(chunked), "無 Content-Length 也收得到檔");
        }
        catch (Exception e)
        {
            Check(false, "無 Content-Length 下載失敗：" + Inner(e));
        }

        try { Directory.Delete(tmp, true); } catch { }
    }

    private static string Inner(Exception e)
    {
        Exception t = e is TargetInvocationException && e.InnerException != null
            ? e.InnerException : e;
        return t.GetType().Name + ": " + t.Message;
    }

    private static int StartServer()
    {
        // 用 .NET 的 HttpListener 起一個本機測試伺服器。比再拉一個 Python 行程好控制，
        // 也才能精確做出「只回一半就斷線」這種真實世界最常見的壞情況。
        for (int p = 18080; p < 18120; p++)
        {
            try
            {
                var srv = new TestServer(p);
                srv.Start();
                return p;
            }
            catch
            {
                // 這個 port 被佔用，試下一個
            }
        }
        return 0;
    }

    /// <summary>三個端點：/full 正常、/half 回一半就斷、/chunked 不給 Content-Length。</summary>
    private sealed class TestServer
    {
        private const int Size = 6000000;
        private readonly System.Net.HttpListener _l;
        private readonly int _port;

        public TestServer(int port)
        {
            _port = port;
            _l = new System.Net.HttpListener();
            _l.Prefixes.Add("http://127.0.0.1:" + port + "/");
        }

        public void Start()
        {
            _l.Start();
            System.Threading.Thread t = new System.Threading.Thread(Loop);
            t.IsBackground = true;
            t.Start();
        }

        private void Loop()
        {
            while (_l.IsListening)
            {
                System.Net.HttpListenerContext ctx;
                try { ctx = _l.GetContext(); }
                catch { return; }

                try
                {
                    string path = ctx.Request.Url.AbsolutePath;
                    byte[] buf = new byte[65536];
                    for (int i = 0; i < buf.Length; i++) buf[i] = (byte)(i & 0xFF);

                    if (path == "/chunked")
                    {
                        // 不設 ContentLength64：HttpListener 會用 chunked，client 收不到長度
                        ctx.Response.SendChunked = true;
                    }
                    else
                    {
                        ctx.Response.ContentLength64 = Size;
                    }

                    System.IO.Stream os = ctx.Response.OutputStream;
                    long sent = 0;
                    long limit = path == "/half" ? Size / 2 : Size;
                    while (sent < limit)
                    {
                        int n = (int)Math.Min(buf.Length, limit - sent);
                        os.Write(buf, 0, n);
                        os.Flush();
                        sent += n;
                    }
                    if (path == "/half")
                    {
                        // 直接關掉連線，模擬傳到一半斷線
                        try { ctx.Response.Abort(); } catch { }
                    }
                    else
                    {
                        os.Close();
                    }
                }
                catch { }
            }
        }
    }
}
