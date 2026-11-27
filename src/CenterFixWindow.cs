using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

internal enum FixStatus { Active, Stock, Stopped, Other }

internal sealed class CenterFixWindow : Window
{
    private readonly Func<FixStatus> readStatus;
    private readonly Action<bool> setEnabled;
    private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    private readonly TextBlock status = new TextBlock { Name = "Status", FontSize = 28, FontWeight = FontWeights.Bold };
    private readonly TextBlock detail = new TextBlock { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock error = new TextBlock {
        TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkRed,
        Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed
    };
    private readonly Button toggle = new Button {
        Name = "Toggle", IsEnabled = false, Content = "Disable fix",
        HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 4, 12, 4),
        Margin = new Thickness(0, 18, 0, 0)
    };
    private bool nextEnabled = true;
    private bool changing;
    private bool reading;
    private bool closing;

    internal CenterFixWindow(Func<FixStatus> readStatus, Action<bool> setEnabled)
    {
        this.readStatus = readStatus;
        this.setEnabled = setEnabled;
        Title = "Tobii Center Fix";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = SystemFonts.MessageFontFamily;
        FontSize = SystemFonts.MessageFontSize;
        Background = SystemColors.WindowBrush;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var layout = new StackPanel { Width = 360, Margin = new Thickness(24) };
        var tracker = new TextBlock { Text = "Tobii Eye Tracker 5", Foreground = SystemColors.GrayTextBrush };
        status.Text = "Applying center fix…";
        status.Margin = new Thickness(0, 6, 0, 8);
        layout.Children.Add(tracker);
        layout.Children.Add(status);
        layout.Children.Add(detail);
        layout.Children.Add(error);
        layout.Children.Add(toggle);
        Content = layout;

        Loaded += ApplyOnLaunch;
        toggle.Click += async delegate { await ChangeAsync(nextEnabled); };
        timer.Tick += async delegate { await PollAsync(); };
    }

    private async void ApplyOnLaunch(object sender, RoutedEventArgs e)
    {
        Loaded -= ApplyOnLaunch;
        await ChangeAsync(true);
    }

    private void ShowStatus(FixStatus value)
    {
        bool active = value == FixStatus.Active;
        status.Text = active ? "Center fix is active" : "Center fix is off";
        status.Foreground = active && !SystemParameters.HighContrast ? Brushes.SeaGreen : SystemColors.WindowTextBrush;
        if (active)
            detail.Text = "You can close this window. The fix stays active until you disable it or the Tobii service restarts.";
        else if (value == FixStatus.Stopped)
            detail.Text = "The Tobii service is stopped. Enable the fix to start tracking.";
        else
            detail.Text = value == FixStatus.Stock ? "The standard Tobii runtime is running." : "A different Tobii runtime is running.";
        nextEnabled = !active;
        toggle.Content = active ? "Disable fix" : "Enable fix";
    }

    private void ShowUnknown(Exception failure)
    {
        status.Text = "Status unavailable";
        status.Foreground = SystemColors.WindowTextBrush;
        detail.Text = failure.Message;
        toggle.Content = nextEnabled ? "Retry enable" : "Retry disable";
    }

    private async Task PollAsync()
    {
        if (reading || changing || closing) return;
        reading = true;
        // A button click can start a change while this read is in flight.
        int version = changeVersion;
        try {
            FixStatus value = await Task.Run(readStatus);
            if (!closing && version == changeVersion) ShowStatus(value);
        } catch (Exception ex) {
            if (!closing && version == changeVersion) ShowUnknown(ex);
        } finally { reading = false; }
    }

    private int changeVersion;
    private async Task ChangeAsync(bool enable)
    {
        if (changing || closing) return;
        changing = true;
        changeVersion++;
        timer.Stop();
        toggle.IsEnabled = false;
        nextEnabled = enable;
        error.Visibility = Visibility.Collapsed;
        status.Foreground = SystemColors.WindowTextBrush;
        status.Text = enable ? "Applying center fix…" : "Disabling center fix…";
        detail.Text = enable ? "Checking the Tobii runtime and starting the fix." : "Restoring the standard Tobii runtime.";
        try {
            try { await Task.Run(() => setEnabled(enable)); }
            catch (Exception ex) {
                error.Text = (enable ? "Couldn’t apply the fix. " : "Couldn’t disable the fix. ") + ex.Message;
                error.Visibility = Visibility.Visible;
            }
            try { ShowStatus(await Task.Run(readStatus)); }
            catch (Exception ex) { ShowUnknown(ex); }
        } finally {
            changing = false;
            if (closing) Close();
            else { toggle.IsEnabled = true; timer.Start(); }
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        closing = true;
        timer.Stop();
        if (changing) {
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Hide(); }));
        }
        base.OnClosing(e);
    }
}
