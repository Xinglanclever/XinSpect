using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// 外觀切換（深／淺主題與八色強調色）真的要換到已經在畫面上的東西。
///
/// 這一份存在的理由：ThemeService 的做法是「就地改寫共用筆刷的 .Color」，讓整棵已載入的視覺樹
/// 同步換色。但 WPF 從編譯後的 BAML 載入 <c>ResourceDictionary</c> 時會把裡面的 Freezable
/// <b>自動凍結</b>，凍結後改不動——於是 <see cref="ThemeService.ApplyAll"/> 整組 Set 全部靜靜落空，
/// 淺色主題與另外七個強調色從加進來的那天起就沒有生效過（深色＋曦藍剛好等於 Theme.xaml 的字面值，
/// 所以看起來「正常」）。這種失敗不會拋例外、不會有繫結錯誤，只能靠斷言筆刷可改與像素真的變了來守。
/// </summary>
[Collection(WpfCollection.Name)]
public class ThemeSwitchTests
{
    /// <summary>ThemeService 會就地改寫的所有佈景資源鍵。</summary>
    private static readonly string[] BrushKeys =
    [
        "PagePlaneBrush", "SurfaceBrush", "Surface2Brush",
        "PrimaryInkBrush", "SecondaryInkBrush", "MutedInkBrush",
        "HairlineBrush", "BaselineBrush", "AccentBrush", "AccentDimBrush", "AccentInkBrush", "AccentButtonBrush",
        "GoodBrush", "WarningBrush", "SeriousBrush", "CriticalBrush",
        "AccentGradientBrush", "HeaderGradientBrush",
    ];

    [Fact]
    public void BadgeGalleryKeepsReadableInkWhenTheApplicationThemeChanges()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure(); ThemeService.Initialize();
            var original = ThemeService.Theme;
            var originalAccent = ThemeService.Accent;
            // Each WPF test owns an STA. Apply the real resource palette without invoking
            // unrelated controls retained by other tests' already-ended dispatchers.
            var themeField = typeof(ThemeService).GetField("_theme", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var accentField = typeof(ThemeService).GetField("_accent", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            var gallery = new IconGalleryWindow
            {
                SizeToContent = SizeToContent.Manual, Width = 920, Height = 840, MaxHeight = 840,
                Left = -4000, Top = -4000, WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = false, ShowInTaskbar = false,
            };
            try
            {
                gallery.Show();
                foreach (var theme in new[] { AppTheme.Swiss, AppTheme.SwissDark, AppTheme.Light, AppTheme.Dark, AppTheme.ExtremeEdition })
                {
                    themeField.SetValue(null, theme); ThemeService.ApplyAll(); Pump(); gallery.UpdateLayout();
                    var badges = Descendants(gallery).OfType<BrandBadge>().ToArray();
                    Assert.NotEmpty(badges);
                    foreach (var badge in badges)
                    {
                        var name = (TextBlock)badge.FindName("NameText");
                        var model = (TextBlock)badge.FindName("ModelText");
                        var card = Assert.IsType<Border>(badge.Parent);
                        var background = Assert.IsType<SolidColorBrush>(card.Background).Color;
                        foreach (var label in new[] { name, model })
                            Assert.True(Contrast(Assert.IsType<SolidColorBrush>(label.Foreground).Color, background) >= 4.5,
                                theme + " / " + name.Text + " / " + label.Name);
                    }
                    var close = (TextBlock)gallery.FindName("CloseText");
                    Assert.True(Contrast(Assert.IsType<SolidColorBrush>(close.Foreground).Color, Color.FromRgb(0xC7, 0x38, 0x2B)) >= 4.5);
                    string? evidence = Environment.GetEnvironmentVariable("XINSPECT_GALLERY_EVIDENCE");
                    if (!string.IsNullOrWhiteSpace(evidence))
                    {
                        Directory.CreateDirectory(evidence);
                        var bitmap = new RenderTargetBitmap((int)gallery.ActualWidth, (int)gallery.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(gallery);
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(evidence, "gallery-" + theme + ".png")); encoder.Save(file);
                    }
                }
            }
            finally { gallery.Close(); themeField.SetValue(null, original); accentField.SetValue(null, originalAccent); ThemeService.ApplyAll(); }
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static double Contrast(Color first, Color second)
    {
        static double Linear(byte component) { double value = component / 255d; return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    [Fact]
    public void 所有佈景色一律以DynamicResource取用()
    {
        var offenders = new List<string>();
        foreach (string path in Directory.EnumerateFiles(RepoRoot(), "*.xaml", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
                foreach (string key in BrushKeys)
                    if (lines[i].Contains($"StaticResource {key}"))
                        offenders.Add($"{Path.GetFileName(path)}:{i + 1} → {key}");
        }

        Assert.True(offenders.Count == 0,
            "佈景色若以 StaticResource 取用，換主題／強調色時不會更新（換色的做法是整支換掉資源項目，"
            + "而放進資源字典的筆刷會被 WPF 凍結、改不動）。請改為 DynamicResource：\n"
            + string.Join("\n", offenders));
    }

    [Fact]
    public void 切換主題與強調色時筆刷顏色真的改變()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();

            ThemeService.Theme = AppTheme.Dark;
            var darkSurface = ColorOf("SurfaceBrush");
            var darkInk = ColorOf("PrimaryInkBrush");

            ThemeService.Theme = AppTheme.Light;
            Assert.NotEqual(darkSurface, ColorOf("SurfaceBrush"));
            Assert.NotEqual(darkInk, ColorOf("PrimaryInkBrush"));

            ThemeService.Accent = ThemeService.FindAccent("blue");
            var blue = ColorOf("AccentBrush");
            var blueGrad = GradientTopOf("AccentGradientBrush");
            var blueHeader = GradientTopOf("HeaderGradientBrush");

            ThemeService.Accent = ThemeService.FindAccent("crimson");
            Assert.NotEqual(blue, ColorOf("AccentBrush"));
            Assert.NotEqual(blueGrad, GradientTopOf("AccentGradientBrush"));
            Assert.NotEqual(blueHeader, GradientTopOf("HeaderGradientBrush"));
        });
    }

    [Fact]
    public void 瑞士版是直角與大字_離開後圓角與曦藍都回來()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();

            ThemeService.Theme = AppTheme.Dark;
            ThemeService.Accent = ThemeService.FindAccent("blue");
            Assert.Equal(new CornerRadius(10), (CornerRadius)Application.Current.Resources["Radius.Card"]);
            var blueAccent = ColorOf("AccentBrush");

            ThemeService.Theme = AppTheme.Swiss;
            Assert.Equal(new CornerRadius(0), (CornerRadius)Application.Current.Resources["Radius.Card"]);
            Assert.Equal(new CornerRadius(0), (CornerRadius)Application.Current.Resources["Radius.Control"]);
            Assert.True((double)Application.Current.Resources["FontSize.Body"] > 13.5, "瑞士版的字級要比其他主題大一級");
            Assert.Equal("#FFD6001C", ColorOf("AccentBrush").ToString());   // 瑞士紅只在這一版出現

            // 深色瑞士：同一套直角與字級，只是紙面反轉成近黑。
            ThemeService.SwissDarkMode = true;
            Assert.Equal("#FF111111", ColorOf("PagePlaneBrush").ToString());
            Assert.Equal(new CornerRadius(0), (CornerRadius)Application.Current.Resources["Radius.Card"]);
            Assert.Equal("#FFD6001C", ColorOf("AccentBrush").ToString());
            ThemeService.SwissDarkMode = false;
            Assert.Equal("#FFFFFFFF", ColorOf("PagePlaneBrush").ToString());

            ThemeService.Theme = AppTheme.Light;
            Assert.Equal(new CornerRadius(10), (CornerRadius)Application.Current.Resources["Radius.Card"]);
            Assert.Equal(13.0, (double)Application.Current.Resources["FontSize.Body"]);
            Assert.Equal(blueAccent, ColorOf("AccentBrush"));               // 離開瑞士版不再強留瑞士紅

            // 換資源不等於畫面真的變了：把一張真的掛在視窗裡的卡片抓來問，切換後它的圓角有沒有跟著改。
            // （使用者回報過「其他主題也變直角」——那正是這條要防的回歸。）
            var card = new Border { Style = (Style)Application.Current.Resources["Card"], Width = 40, Height = 20 };
            var win = new Window
            {
                Content = card, Width = 120, Height = 80,
                Left = -4000, Top = -4000, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            win.Show();
            try
            {
                ThemeService.Theme = AppTheme.Dark;
                Pump();
                Assert.Equal(10, card.CornerRadius.TopLeft);
                ThemeService.Theme = AppTheme.Swiss;
                Pump();
                Assert.Equal(0, card.CornerRadius.TopLeft);
                ThemeService.Theme = AppTheme.Dark;
                Pump();
                Assert.Equal(10, card.CornerRadius.TopLeft);
            }
            finally { win.Close(); }
        });
    }

    /// <summary>
    /// 重開後要回到使用者選過的主題。迴歸點：<c>LoadPrefs</c> 曾經只認得 Light／ExtremeEdition，
    /// Swiss／SwissDark 存得進去卻讀不回來，所以選了瑞士版、重開就變回深色（語言不受影響，因為存在另一個檔）。
    /// 這裡用 <see cref="ThemeService.Initialize"/> 模擬下一次啟動：它只讀檔並套用，不經過 setter。
    /// </summary>
    [Fact]
    public void 重開後仍套用已存主題_包含兩種瑞士版()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();

            foreach (var theme in new[] { AppTheme.Light, AppTheme.ExtremeEdition, AppTheme.Swiss, AppTheme.SwissDark })
            {
                ThemeService.Theme = theme;      // setter 會寫入 %APPDATA%\XinSpect\appearance.json
                ThemeService.Initialize();       // 模擬關閉後重開：只讀檔＋套用
                Assert.Equal(theme, ThemeService.Theme);
            }
        });
    }

    /// <summary>
    /// 設定頁一被打開也不能把已存的「深色瑞士」改掉。下拉選單只有 4 個索引（瑞士版佔一個），
    /// 建構時指派 SelectedIndex 會觸發 SelectionChanged，而 <c>ThemeIndex</c> 的 setter 只會設成
    /// <see cref="AppTheme.Swiss"/>；沒有擋掉的話，光是看設定頁就會把深色瑞士悄悄洗成淺色瑞士。
    /// </summary>
    [Fact]
    public void 設定頁載入時不覆寫已存的深色瑞士版()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();
            ThemeService.Theme = AppTheme.SwissDark;

            var page = PageRegistry.Find("settings")!.Factory();

            Assert.NotNull(page);
            Assert.Equal(AppTheme.SwissDark, ThemeService.Theme);
        });
    }

    /// <summary>
    /// 端到端：<b>同一棵</b>已經顯示中的視覺樹，切換外觀後重繪的像素必須真的不一樣。
    /// 只驗資源項目換掉了不夠——DynamicResource 的失效通知只會送到真的掛在視窗裡的樹，
    /// 所以這裡必須把頁面放進一個（挪到畫面外的）Window 並 Show 出來，才是實際情境。
    /// </summary>
    [Fact]
    public void 已載入的頁面切換外觀後重繪結果不同()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();
            ThemeService.Theme = AppTheme.Dark;
            ThemeService.Accent = ThemeService.FindAccent("blue");

            var page = PageRegistry.Find("about")!.Factory();
            var host = new System.Windows.Controls.Border
            {
                Background = (Brush)Application.Current.Resources["PagePlaneBrush"],
                Child = page, Width = 1000, Height = 700,
            };
            var win = new Window
            {
                Content = host, Width = 1020, Height = 740,
                Left = -4000, Top = -4000,
                ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            };
            try
            {
                win.Show();
                Pump();
                byte[] dark = Snapshot(host);

                ThemeService.Theme = AppTheme.Light;
                ThemeService.Accent = ThemeService.FindAccent("crimson");
                Pump();
                byte[] light = Snapshot(host);

                int diff = 0;
                for (int i = 0; i < dark.Length; i++) if (dark[i] != light[i]) diff++;
                double pct = 100.0 * diff / dark.Length;
                Assert.True(pct > 20,
                    $"切換主題與強調色後，同一棵視覺樹重繪只有 {pct:0.0}% 的位元組不同——"
                    + "畫面等於沒換色（預期整片底色與文字都會變，遠超 20%）。");
            }
            finally { win.Close(); }
        });
    }

    /// <summary>
    /// 自繪控制項（<c>OnRender</c> 裡直接拿 <see cref="VizPalette"/> 的筆刷畫）換外觀後必須重畫。
    /// 資源筆刷是凍結的，已經畫進視覺內容的那一支不會自己變色——不重畫的話，
    /// 不動的自繪元件會一直停在舊配色（淺色主題下就成了白底白字）。
    /// 這裡刻意把容器底色設成與佈景無關的固定灰，讓像素差異只可能來自元件本身重畫。
    /// </summary>
    [Fact]
    public void 自繪控制項換外觀後也重畫()
    {
        RunSta(() =>
        {
            WpfEnv.Ensure();
            ThemeService.Initialize();
            ThemeService.Theme = AppTheme.Dark;

            var digits = new OutlineDigits { Text = "0123456789", DigitHeight = 56 };
            var host = new System.Windows.Controls.Border
            {
                Background = Brushes.Gray, Child = digits, Width = 600, Height = 120,
            };
            var win = new Window
            {
                Content = host, Width = 620, Height = 160,
                Left = -4000, Top = -4000,
                ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            };
            try
            {
                win.Show();
                Pump();
                byte[] dark = Snapshot(host);

                ThemeService.Theme = AppTheme.Light;
                Pump();
                byte[] light = Snapshot(host);

                int diff = 0;
                for (int i = 0; i < dark.Length; i++) if (dark[i] != light[i]) diff++;
                double pct = 100.0 * diff / dark.Length;
                Assert.True(pct > 0.5,
                    $"OutlineDigits 在換主題後只有 {pct:0.00}% 的位元組不同——自繪內容沒有重畫，"
                    + "仍停在舊的墨色（應由 ThemeAware 訂閱 ThemeService.Changed 觸發重繪）。");
            }
            finally { win.Close(); }
        });
    }

    /// <summary>讓版面配置、Loaded 事件與資源失效通知真的跑完。</summary>
    private static void Pump()
    {
        for (int i = 0; i < 5; i++)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(40);
        }
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "XinSpect.csproj"))) return d.FullName;
            d = d.Parent;
        }
        throw new DirectoryNotFoundException("找不到原始碼樹（往上找不到 XinSpect.csproj）");
    }

    // ── 工具 ──────────────────────────────────────────────────────────────

    private static Color ColorOf(string key)
        => ((SolidColorBrush)Application.Current.Resources[key]!).Color;

    private static Color GradientTopOf(string key)
        => ((LinearGradientBrush)Application.Current.Resources[key]!).GradientStops[0].Color;

    private static byte[] Snapshot(FrameworkElement el)
    {
        var rtb = new RenderTargetBitmap(
            (int)el.Width, (int)el.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(el);
        int stride = rtb.PixelWidth * 4;
        var buf = new byte[stride * rtb.PixelHeight];
        rtb.CopyPixels(buf, stride, 0);
        return buf;
    }

    /// <summary>
    /// WPF 需要 STA 執行緒。<b>並且</b>：ThemeService 的 setter 會把偏好寫進
    /// %APPDATA%\XinSpect\appearance.json——那是使用者真正的外觀設定，測試不得留下痕跡，
    /// 故備份原檔內容並於結束後原樣寫回。
    /// </summary>
    private static void RunSta(Action body)
    {
        string path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "XinSpect", "appearance.json");
        string? backup = File.Exists(path) ? File.ReadAllText(path) : null;

        Exception? error = null;
        var t = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { error = ex; }
            finally
            {
                try
                {
                    if (backup is not null) File.WriteAllText(path, backup);
                    else if (File.Exists(path)) File.Delete(path);
                }
                catch { /* 還原失敗不該掩蓋測試本身的結果 */ }
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        Assert.True(t.Join(TimeSpan.FromMinutes(2)), "外觀切換測試逾時");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
