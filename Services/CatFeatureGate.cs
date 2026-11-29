using System.Windows;
using System.Windows.Threading;

namespace XinSpect;

/// <summary>Confirms entry into high-risk diagnostic and tuning features.</summary>
public static class CatFeatureGate
{
    /// <summary>Shows the cat confirmation and its language-specific response. Returns false on decline.</summary>
    public static bool Confirm(Window? owner = null)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher ?? owner?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return false;
            try { return dispatcher.Invoke(() => ConfirmOnUiThread(owner), DispatcherPriority.Send); }
            catch (TaskCanceledException) { return false; }
            catch (InvalidOperationException) when (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) { return false; }
        }

        return ConfirmOnUiThread(owner);
    }

    private static bool ConfirmOnUiThread(Window? owner)
    {
        Window? dialogOwner = owner ?? Shell.Main;
        if (!LanguageService.IsCatLanguage)
        {
            var language = LanguageService.IsEnglish ? AppLanguage.English
                : LanguageService.IsSimplified ? AppLanguage.Simplified : AppLanguage.Traditional;
            return EvaluateConsent(() => dialogOwner is null
                ? MessageBox.Show(ConsentPrompt(language), ConsentTitle(language), MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes
                : MessageBox.Show(dialogOwner, ConsentPrompt(language), ConsentTitle(language), MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
        }
        var dialog = new CatFeatureGateWindow();
        if (dialogOwner is not null) dialog.Owner = dialogOwner;
        if (!EvaluateConsent(dialog.ShowDialog)) return false;

        string reaction = ReactionText(LanguageService.IsEnglish ? AppLanguage.English
            : LanguageService.IsSimplified ? AppLanguage.Simplified : AppLanguage.Traditional);
        if (dialogOwner is null)
            MessageBox.Show(reaction, LanguageService.T("喵！"), MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            MessageBox.Show(dialogOwner, reaction, LanguageService.T("喵！"), MessageBoxButton.OK, MessageBoxImage.Warning);
        return true;
    }

    internal static bool EvaluateConsent(Func<bool?> showDialog) => showDialog() == true;

    internal static string ConsentTitle(AppLanguage language) => language switch
    {
        AppLanguage.English => "Confirm advanced hardware access",
        AppLanguage.Simplified => "确认高风险硬件功能",
        _ => "確認高風險硬體功能",
    };

    internal static string ConsentPrompt(AppLanguage language) => language switch
    {
        AppLanguage.English => "This page contains tuning and other high-risk hardware operations. Incorrect settings can cause instability, data loss or hardware damage. Continue to the page? Each operation still requires its own safety checks.",
        AppLanguage.Simplified => "此页面包含超频等高风险硬件操作。错误设置可能造成系统不稳定、数据丢失或硬件损坏。是否继续进入？执行操作时仍须通过各项安全检查。",
        _ => "此頁面包含超頻等高風險硬體操作。錯誤設定可能造成系統不穩定、資料遺失或硬體損壞。是否繼續進入？執行操作時仍須通過各項安全檢查。",
    };

    internal static string ReactionText(AppLanguage language) => language switch
    {
        AppLanguage.Simplified => "哈——！",
        AppLanguage.English => "Hiss—!",
        _ => "嘶——！",
    };
}
