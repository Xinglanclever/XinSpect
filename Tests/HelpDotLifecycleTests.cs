using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace XinSpect.Tests;

public sealed class HelpDotLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForeignPresentationCallbackReturnsBeforeOwnerPumpsAndUpdatesTooltipOnOwner(bool language)
        => OnSta((dot, _) =>
        {
            var callback = Subscriber(dot, language);
            var tip = (TextBlock)dot.FindName("TipTitle");
            string original = tip.Text;
            Assert.False(string.IsNullOrWhiteSpace(original));
            tip.Text = "pending presentation";
            if (language) LanguageService.SetEnglishForTests(true);
            var changes = new List<int>();
            var descriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))!;
            EventHandler changed = (_, _) => changes.Add(Environment.CurrentManagedThreadId);
            descriptor.AddValueChanged(tip, changed);
            try
            {
                FireOnWorker(callback);
                // The owner is deliberately blocked in Join above: synchronous Invoke deadlocks.
                Assert.Equal("pending presentation", tip.Text);
                Pump();
                Assert.NotEqual("pending presentation", tip.Text);
                Assert.NotEmpty(changes);
                Assert.All(changes, id => Assert.Equal(Environment.CurrentManagedThreadId, id));
                if (language) Assert.Equal("Processor", tip.Text);
                else Assert.Equal(original, tip.Text);
            }
            finally { descriptor.RemoveValueChanged(tip, changed); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerPresentationCallbackStillAppliesSynchronously(bool language) => OnSta((dot, _) =>
    {
        var tip = (TextBlock)dot.FindName("TipTitle");
        string original = tip.Text;
        tip.Text = "pending presentation";
        Subscriber(dot, language)();
        Assert.Equal(original, tip.Text);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PublisherSnapshotDeliveredAfterUnloadDoesNotUpdateDetachedTooltip(bool language) => OnSta((dot, window) =>
    {
        var callback = Subscriber(dot, language);
        window.Content = null;
        Pump();
        Assert.False(dot.IsLoaded);
        Assert.Empty(Subscribers(dot, language));
        var tip = (TextBlock)dot.FindName("TipTitle");
        tip.Text = "detached presentation";
        FireOnWorker(callback);
        Pump();
        Assert.Equal("detached presentation", tip.Text);
    });

    [Fact]
    public void ReloadCatchesUpLanguageChangesWhileUnsubscribed() => OnSta((dot, window) =>
    {
        var tip = (TextBlock)dot.FindName("TipTitle");
        string traditional = tip.Text;
        window.Content = null;
        Pump();
        Assert.False(dot.IsLoaded);
        LanguageService.SetEnglishForTests(true);
        Assert.Equal(traditional, tip.Text);
        window.Content = dot;
        Pump();
        Assert.True(dot.IsLoaded);
        Assert.Equal("Processor", tip.Text);
        Assert.Single(Subscribers(dot, false));
        Assert.Single(Subscribers(dot, true));
    });

    [Fact]
    public void DispatcherShutdownDetachesBothGlobalSubscriptions() => OnSta((dot, _) =>
    {
        Assert.Single(Subscribers(dot, false));
        Assert.Single(Subscribers(dot, true));
        Dispatcher.CurrentDispatcher.InvokeShutdown();
        Assert.Empty(Subscribers(dot, false));
        Assert.Empty(Subscribers(dot, true));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppedOwnerDoesNotReceiveUpdatesOrRemainGloballySubscribed(bool language)
    {
        HelpDot? stopped = null;
        Action? callback = null;
        OnSta((dot, _) =>
        {
            stopped = dot;
            callback = Subscriber(dot, language);
        }, leaveLoaded: true);
        Assert.NotNull(stopped);
        try
        {
            Assert.False(stopped.Dispatcher.Thread.IsAlive);
            FireOnWorker(callback!);
            Assert.Empty(Subscribers(stopped, false));
            Assert.Empty(Subscribers(stopped, true));
        }
        finally
        {
            // Keep the intentionally leaked old-product fixture out of subsequent tests.
            foreach (var handler in Subscribers(stopped, false)) ThemeService.Changed -= handler;
            foreach (var handler in Subscribers(stopped, true)) LanguageService.Changed -= handler;
        }
    }

    private static Action Subscriber(HelpDot dot, bool language) => Assert.Single(Subscribers(dot, language));

    private static Action[] Subscribers(HelpDot dot, bool language)
    {
        var service = language ? typeof(LanguageService) : typeof(ThemeService);
        var field = service.GetField("Changed", BindingFlags.Static | BindingFlags.NonPublic)!;
        return ((Action?)field.GetValue(null))?.GetInvocationList().Cast<Action>()
            .Where(handler => ReferenceEquals(handler.Target, dot)).ToArray() ?? [];
    }

    private static void FireOnWorker(Action callback)
    {
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try { callback(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        worker.Start();
        Assert.True(worker.Join(TimeSpan.FromSeconds(5)), "HelpDot callback blocked waiting for its owner dispatcher.");
        Assert.Null(failure);
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void OnSta(Action<HelpDot, Window> body, bool leaveLoaded = false)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Window? window = null;
            bool simplified = LanguageService.IsSimplified, english = LanguageService.IsEnglish, cat = LanguageService.IsCatLanguage;
            try
            {
                WpfEnv.Ensure();
                LanguageService.Initialize(false, false, false);
                var dot = new HelpDot { HelpKey = "cpu/處理器" };
                window = new Window
                {
                    Content = dot, Width = 120, Height = 80, Left = -5000, Top = -5000,
                    ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
                };
                window.Show();
                Pump();
                Assert.True(dot.IsLoaded);
                body(dot, window);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                if (!leaveLoaded)
                {
                    window?.Close();
                    if (!Dispatcher.CurrentDispatcher.HasShutdownStarted) Pump();
                }
                LanguageService.Initialize(simplified, english, cat);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "HelpDot lifecycle regression timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
