using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace XinSpect;

/// <summary>Explicit opt-in for application-owned prose, including nested product labels.
/// Never use on provider identifiers, user content, or raw evidence.</summary>
public sealed class ProductTextConverter : IValueConverter
{
    public static readonly ProductTextConverter Instance = new();
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string text) return value ?? "";
        return (parameter as string) switch
        {
            "Known" => ProductTextProjection.LocalizeKnown(text),
            "Composite" => string.Join(" ・ ", text.Split(" ・ ").Select(LanguageService.ProductText)),
            _ => LanguageService.ProductText(text),
        };
    }
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>true → Collapsed，false → Visible（用於空狀態訊息）。</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>非 null → Visible，null → Collapsed。</summary>
public sealed class NullToCollapsedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>數量 &gt; 0 → Visible，否則 Collapsed（用於清單有內容時才顯示）。</summary>
public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int n && n > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>非空字串 → Visible，空字串或 null → Collapsed（用於有文字才顯示的區塊）。</summary>
public sealed class TextToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s && s.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>Severity → 前景色（對應 dataviz status 配色）。數值標籤永遠可見，故顏色非唯一線索。</summary>
/// <remarks>
/// 四階狀態色是主題資源（<c>GoodBrush</c> 等），淺色主題會換成加深的一組以保持對比度，
/// 所以這裡回傳的是<b>活的</b>共用筆刷而非凍結副本——換主題時已經畫在畫面上的徽章會自己跟著變。
/// 因此呼叫端不可改它的 <c>Color</c>／<c>Opacity</c>。
/// </remarks>
public sealed class SeverityToBrushConverter : IValueConverter
{
    public static SolidColorBrush Good => VizPalette.Of("GoodBrush", "#0ca30c");
    public static SolidColorBrush Warning => VizPalette.Of("WarningBrush", "#fab219");
    public static SolidColorBrush Serious => VizPalette.Of("SeriousBrush", "#ec835a");
    public static SolidColorBrush Critical => VizPalette.Of("CriticalBrush", "#d03b3b");

    /// <summary>非 Severity 或 <see cref="Severity.Neutral"/>：走次要文字色，不強調。</summary>
    public static SolidColorBrush Neutral => VizPalette.Of("SecondaryInkBrush", "#c3c2b7");

    /// <remarks>
    /// 同時吃兩種列舉：硬體事實用的 <see cref="Severity"/>，以及安全模組的
    /// <see cref="SecuritySeverity"/>。兩者成員不同（後者有 Advisory、沒有 Serious／Neutral），
    /// 若只認前者，防護頁那八條色帶會全部落回中性灰——顏色語意整組失效而且不會報錯。
    /// </remarks>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            Severity s => Brush(s),
            SecuritySeverity s => FromSecurity(s),
            _ => Neutral,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;

    public static SolidColorBrush Brush(Severity s) => s switch
    {
        Severity.Good => Good,
        Severity.Warning => Warning,
        Severity.Serious => Serious,
        Severity.Critical => Critical,
        _ => Neutral,
    };

    /// <summary>安全模組的嚴重度 → 同一套四階色（綠 → 黃 → 橘 → 紅）。</summary>
    public static SolidColorBrush FromSecurity(SecuritySeverity s) => s switch
    {
        SecuritySeverity.Good => Good,
        SecuritySeverity.Advisory => Warning,
        SecuritySeverity.Warning => Serious,
        SecuritySeverity.Critical => Critical,
        _ => Neutral,
    };
}

/// <summary>百分比數值（0–100）→ 指標條寬度（雙精度像素，100% 對應 400）。
/// null 或非數值 → 0：讀不到就畫零長條，條框本身還在，語意是「等待讀值」而非「滿格」。</summary>
public sealed class PercentToWidthConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        const double maxPx = 400;
        double v = value switch
        {
            double d => d,
            int i => i,
            _ => 0,
        };
        // 溫度等讀值可能超過 100（如 0–127°C 感測），Clamp 到條長；負值同樣收斂
        return Math.Clamp(v, 0, 100) / 100 * maxPx;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>終端機執行狀態 → 指示燈顏色（執行中綠、停止灰）。與狀態徽章同一套主題色。</summary>
public sealed class BoolToRunBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? SeverityToBrushConverter.Good : VizPalette.Muted;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>終端機執行狀態 → 文字（執行中／已停止）。</summary>
public sealed class BoolToRunTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "執行中" : "已停止";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>是否 PowerShell → 輸入提示字元（PS&gt; 或 &gt;）。</summary>
public sealed class BoolToPromptConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "PS>" : ">";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>是否置頂 → 圖釘字符（置頂時實心，取消時空心）。</summary>
public sealed class BoolToPinGlyphConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "📌" : "○";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>是否精簡 → 展開／收起箭頭（精簡時朝下＝可展開，展開時朝上＝可收起）。</summary>
public sealed class BoolToCompactGlyphConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "▾" : "▴";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>USB 拓樸深度 → 左邊的縮排（每經過一層外接集線器往右一格）。</summary>
/// <remarks>USB 規格最多 7 層，深度封在 6 格：資料異常（或負數）時寧可不縮排，也不把裝置名稱推出畫面。</remarks>
public sealed class DepthToIndentConverter : IValueConverter
{
    private const double Step = 14;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => new Thickness(value is int d ? Math.Clamp(d, 0, 6) * Step : 0, 0, 0, 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>總覽磁貼 → 對應的版面樣板（以資源鍵 <c>Tile.{識別碼}</c> 查找）。</summary>
/// <remarks>
/// 磁貼順序是資料、外觀是宣告：把七塊卡片各包成一個 <c>DataTemplate</c> 放在
/// <c>OverviewView.xaml</c> 的資源裡，這裡只做「識別碼 → 樣板」的查表，
/// 新增磁貼時不必動到任何 C#。查不到樣板就回傳 <c>null</c>（該格空白），不丟例外。
/// </remarks>
public sealed class DashboardTileTemplateSelector : System.Windows.Controls.DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object? item, DependencyObject container)
        => item is DashboardTile t && container is FrameworkElement fe
            ? fe.TryFindResource("Tile." + t.Id) as DataTemplate
            : null;
}

/// <summary>通電小時 → 「N 小時（全天候運轉約 M 年）」。換算規則只寫在 MachineAgeDecoder 裡一份。</summary>
public sealed class HoursToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => MachineAgeDecoder.HoursText(value is long h ? h : 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>
/// 把 <c>{Binding …, StringFormat=中文模板}</c> 換成可翻譯的版本：模板以 <c>ConverterParameter</c> 傳入，
/// 轉換時先翻譯模板（英語查表／簡體轉字），再套 <see cref="string.Format(string,object)"/>。
/// </summary>
/// <remarks>
/// <para>
/// 為什麼需要這個：WPF 的 <c>StringFormat</c> 在 <see cref="IValueConverter"/> <b>之後</b>才執行，
/// 所以 <see cref="ChineseConverter"/> 與視覺樹轉換都看不到最終字串——綁定產生的中文以前在
/// 簡體與英語模式下<b>都不會轉</b>（2026-10-07 修的缺口）。把模板搬到 ConverterParameter 之後，
/// 轉換器就拿得到它了。
/// </para>
/// <para>
/// 模板未收錄時如實回退原文模板，不猜、不留空。
/// </para>
/// </remarks>
public sealed class LangFormatConverter : IValueConverter
{
    public static readonly LangFormatConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string template = parameter as string ?? "{0}";
        string localized = LanguageService.T(template);
        if (value is null) return "";
        try { return string.Format(culture, localized, value); }
        catch (FormatException) { return localized; }   // 模板壞掉時給模板本身，不吞成空白
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
