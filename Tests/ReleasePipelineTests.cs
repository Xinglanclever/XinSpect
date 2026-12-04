using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// 發版流水線的守門（v2.54）：Tools/release.ps1 把「預檢→全綠→commit→tag→push→publish→
/// 上傳→驗證→位元組數 docs commit」收成一支腳本，取代十一個版本累積下來的手動十二步——
/// 手動流程真的漂移過（v2.53 的 lightweight tag 沒被 --follow-tags 推上去、三份 README
/// 徽章漏同步一次）。這裡釘住的是腳本的<b>存在與關鍵閘門</b>：刪掉任何一道閘門就紅，
/// 因為那正是歷史上出過事的地方。
/// </summary>
public class ReleasePipelineTests
{
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(dir.FullName + "/XinSpect.csproj"))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, Path.Combine(parts));
    }

    private static string ReadAll(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
            return System.Text.Encoding.UTF8.GetString(b, 3, b.Length - 3);
        return System.Text.Encoding.UTF8.GetString(b);
    }

    [Fact]
    public void release腳本存在且帶BOM且每一道歷史出過事的閘門都在()
    {
        string p = RepoFile("Tools", "release.ps1");
        Assert.True(File.Exists(p), "Tools/release.ps1 不見了——發版回到手動十二步等於回到會漏 tag 的狀態");

        byte[] head = File.ReadAllBytes(p)[..3];
        Assert.True(head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF,
            "release.ps1 必須是 UTF-8 BOM（PS 5.1 無 BOM 讀 UTF-8 會炸中文）");

        string s = ReadAll(p);
        // 每一道標記對應一次真實的疏失或教訓：
        Assert.Contains("trx;LogFileName", s, StringComparison.Ordinal);   // 全綠才准發（以 trx 計數器為準）
        Assert.Contains("ls-remote --tags", s, StringComparison.Ordinal);  // v2.53：--follow-tags 不推 lightweight tag
        Assert.Contains("push origin \"v$Version\"", s, StringComparison.Ordinal); // tag 一律顯式推
        Assert.Equal(2, s.Split("push origin HEAD:main", StringSplitOptions.None).Length - 1); // managed worktree 上也推目前 HEAD，而非另一個本機 main
        Assert.Contains("PublishSingleFile=true", s, StringComparison.Ordinal);    // 資產必須是單檔版
        Assert.Contains("publish BlueSquadronBridge failed", s, StringComparison.Ordinal); // Bridge 每版從本源碼重建
        Assert.Contains("$P-bridge\\BlueSquadronBridge.exe", s, StringComparison.Ordinal); // 不得回用舊版固定目錄
        Assert.Contains("& cmd /c $driverBat", s, StringComparison.Ordinal); // XsRegProbe.sys 每版重編
        Assert.Contains("publish_release.py", s, StringComparison.Ordinal);       // gh 已死，走 REST
        Assert.Contains("--publish-when-complete", s, StringComparison.Ordinal); // 所有資產逐一驗完才公開 release
        Assert.Contains("verify-release.ps1", s, StringComparison.Ordinal);       // 發佈後驗證
        Assert.Contains("RELEASE-FAIL", s, StringComparison.Ordinal);      // 任一步失敗立即中止
    }

    [Theory]
    [InlineData("none", true, 3, false)]
    [InlineData("add", true, 1, true)]
    [InlineData("commit", true, 2, true)]
    [InlineData("push", true, 3, true)]
    [InlineData("none", false, 0, false)]
    public async Task ReleaseDocsCommandsStopAfterFirstFailure(string failedCommand, bool changed, int expectedCalls, bool expectedError)
    {
        string directory = Path.Combine(Path.GetTempPath(), "XinSpect-release-docs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string harness = Path.Combine(directory, "docs-gates.ps1");
            File.WriteAllText(harness, """
                param([string]$ReleasePath, [string]$FailedCommand, [int]$ChangeCount)
                $ErrorActionPreference = 'Stop'
                $tokens = $null; $parseErrors = $null
                $tree = [System.Management.Automation.Language.Parser]::ParseFile($ReleasePath, [ref]$tokens, [ref]$parseErrors)
                if ($parseErrors.Count -gt 0) { throw 'release.ps1 parse failed' }
                # Run only the production docs-commit conditional, never the release entrypoint.
                $blocks = @($tree.FindAll({ param($node)
                    $node -is [System.Management.Automation.Language.IfStatementAst] -and
                    $node.Clauses[0].Item1.Extent.Text -eq '$changed.Count -gt 0'
                }, $true))
                if ($blocks.Count -ne 1) { throw 'docs conditional is missing or ambiguous' }
                $script:calls = New-Object 'System.Collections.Generic.List[string]'
                function git {
                    # Functions consume the -- terminator; flatten the remaining path array.
                    $script:calls.Add((@($args | ForEach-Object { $_ }) -join '|'))
                    $command = if ($args[0] -eq 'add') { 'add' } elseif ($args[0] -eq 'commit') { 'commit' }
                               elseif ($args -contains 'push') { 'push' } else { throw 'unexpected git operation' }
                    $global:LASTEXITCODE = if ($command -eq $FailedCommand) { 17 } else { 0 }
                }
                function Fail([string]$message) { throw $message }
                function Ok([string]$message) { }
                $Version = 'fixture-version'
                $changed = if ($ChangeCount -gt 0) { @('fixture-manifest.txt', 'fixture-encyclopedia.html') } else { @() }
                $caught = $null
                try { & ([scriptblock]::Create($blocks[0].Extent.Text)) } catch { $caught = $_.Exception.Message }
                [pscustomobject]@{ Calls = @($script:calls.ToArray()); Error = $caught } | ConvertTo-Json -Depth 5 -Compress
                """, new UTF8Encoding(true));
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                WorkingDirectory = directory,
            };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", harness,
                         "-ReleasePath", RepoFile("Tools", "release.ps1"), "-FailedCommand", failedCommand,
                         "-ChangeCount", changed ? "2" : "0" }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { await process.WaitForExitAsync(timeout.Token); }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
            Assert.Equal(0, process.ExitCode);
            string errorText = await errors;
            Assert.True(string.IsNullOrWhiteSpace(errorText), errorText);
            string json = (await output).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Last();
            using var result = JsonDocument.Parse(json);
            var calls = result.RootElement.GetProperty("Calls").EnumerateArray().Select(value => value.GetString()!).ToArray();
            Assert.Equal(expectedCalls, calls.Length);
            Assert.Equal(expectedError, result.RootElement.GetProperty("Error").ValueKind != JsonValueKind.Null);
            if (calls.Length > 0) Assert.Equal("add|fixture-manifest.txt|fixture-encyclopedia.html", calls[0]);
            if (calls.Length > 1) Assert.StartsWith("commit|-m|", calls[1], StringComparison.Ordinal);
            if (calls.Length > 2) Assert.Equal("-c|http.version=HTTP/1.1|push|origin|HEAD:main", calls[2]);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void 上傳腳本入庫且token不回顯且逐資產驗證大小()
    {
        string p = RepoFile("Tools", "publish_release.py");
        Assert.True(File.Exists(p), "Tools/publish_release.py 不見了——上傳退回手工 curl 等於回到會漏傳的狀態");
        string s = ReadAll(p);
        Assert.Contains("git\", \"credential", s, StringComparison.Ordinal);        // token 來自 GCM
        Assert.Contains("capture_output=True", s, StringComparison.Ordinal);        // token 走記憶體管道
        Assert.DoesNotContain("print(token", s, StringComparison.Ordinal);          // 而且絕不回顯
        Assert.Contains("uploads.github.com", s, StringComparison.Ordinal);       // 資產上傳走 uploads 主機
        Assert.Contains("up[\"size\"] == len(blob)", s, StringComparison.Ordinal); // 逐資產大小對帳（曾發生靜默漏傳）
        Assert.Contains("--tag", s, StringComparison.Ordinal);
    }

    [Fact]
    public void 三份README的主程式列都是腳本正則能命中的形狀()
    {
        // Extract the production expression so this guard cannot silently test a different regex.
        string script = ReadAll(RepoFile("Tools", "release.ps1"));
        var rules = System.Text.RegularExpressions.Regex.Matches(script,
            @"^\s*\$new = \[regex\]::Replace\(\$new, '(?<prefix>[^']*)' \+ \[regex\]::Escape\(\$a\[0\]\) \+ '(?<suffix>[^']*)', \('(?<replacement>[^']*)' \+ \$disp\)\)\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline);
        var rule = Assert.Single(rules.Cast<System.Text.RegularExpressions.Match>());
        var regex = new System.Text.RegularExpressions.Regex(rule.Groups["prefix"].Value
            + System.Text.RegularExpressions.Regex.Escape("XinSpect.exe") + rule.Groups["suffix"].Value);
        Assert.Equal("${1}", rule.Groups["replacement"].Value);

        foreach (string name in new[] { "README.md", "README.zh-CN.md", "README.en.md" })
        {
            string text = ReadAll(RepoFile(name));
            var match = Assert.Single(regex.Matches(text).Cast<System.Text.RegularExpressions.Match>());
            var row = text.Split('\n').Single(l => l.Contains("/XinSpect.exe) |", StringComparison.Ordinal));
            Assert.Matches(@"XinSpect\.exe\)\s*\|\s*\d{1,3}(?:,\d{3})+\s+bytes\s*\|", row);
            const string newSize = "123,456,789,012";
            Assert.DoesNotContain(newSize, match.Value, StringComparison.Ordinal);
            string updated = regex.Replace(text, rule.Groups["replacement"].Value + newSize);
            int numberStart = match.Index + match.Groups[1].Length;
            string expected = text[..numberStart] + newSize + text[(match.Index + match.Length)..];
            Assert.Equal(expected, updated);
            Assert.NotEqual(text, updated);
            Assert.Single(regex.Matches(updated).Cast<System.Text.RegularExpressions.Match>());
        }
    }

    [Fact]
    public void 桌面百科以獨立資產加入Release雜湊與鏡像清單()
    {
        string release = ReadAll(RepoFile("Tools", "release.ps1"));
        Assert.Contains("XinSpect-Encyclopedia.html", release, StringComparison.Ordinal);
        Assert.Contains("百科.html", release, StringComparison.Ordinal);
        Assert.Contains("thirteen assets + SHA256SUMS.txt", release, StringComparison.Ordinal);
        Assert.Contains("@('XinSpectDeploy-zh-TC.exe', $zhExe)", release, StringComparison.Ordinal);
        Assert.Contains("XinSpect-User-Guide.zh-TC.md", release, StringComparison.Ordinal);
        Assert.Contains("XinSpect-User-Guide.en.md", release, StringComparison.Ordinal);
        Assert.DoesNotContain("XinSpectDeploy-zh.zip", release, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateEntryFromFile", release, StringComparison.Ordinal);

        string mirrors = ReadAll(RepoFile("Tools", "sync-mirrors.py"));
        Assert.Contains("XinSpect-Encyclopedia.html", mirrors, StringComparison.Ordinal);
        Assert.Contains("XinSpectDeploy-zh-TC.exe", mirrors, StringComparison.Ordinal);
        Assert.Contains("publish-%s", mirrors, StringComparison.Ordinal);
        Assert.Contains("SHA256SUMS.txt", mirrors, StringComparison.Ordinal);
    }

    [Fact]
    public void 部署器百科下載沿用所選鏡像並保留GitHub備援()
    {
        string installer = ReadAll(RepoFile("Installer", "Install.cs"));
        Assert.Contains("Mirror source = SelectEncyclopediaSource(chosen)", installer, StringComparison.Ordinal);
        Assert.Contains("if (chosen != null && chosen.Direct) return chosen", installer, StringComparison.Ordinal);
        Assert.Contains("DownloadFileWithFallback(official, EncyclopediaAsset", installer, StringComparison.Ordinal);
        Assert.Contains("RequireHash(officialHashes, official, EncyclopediaAsset)", installer, StringComparison.Ordinal);
    }
}
