using System.Security.Cryptography;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.Resources;

using WinUIEx;

using XZip.App.Services;
using XZip.App.ViewModels;
using XZip.Core;
using XZip.Core.Abstractions;

namespace XZip.App;

public sealed partial class ExtractionProgressWindow : WindowEx
{
    private readonly ResourceLoader _resources = ResourceLoader.GetForViewIndependentUse();
    private readonly ArchiveService _service;
    private readonly string _archivePath;
    private readonly string _destinationDirectory;
    private readonly PauseTokenSource _pause = new();
    private CancellationTokenSource _cts = new();
    private string? _password;
    private bool _isCompleted;

    public ExtractionProgressWindow(ArchiveService service, ISettingsService settings, string archivePath, string destinationDirectory)
    {
        _service = service;
        _archivePath = archivePath;
        _destinationDirectory = destinationDirectory;

        InitializeComponent();

        Title = T("ExtractWindow_Title");
        this.SetWindowSize(480, 275);
        IsResizable = false;
        IsMaximizable = false;
        this.CenterOnScreen();
        TrySetWindowIcon();
        ApplyBackdrop(settings.Backdrop);
        ApplyTheme(settings.Theme);

        ArchiveNameText.Text = Path.GetFileName(archivePath);
        DestinationText.Text = string.Format(T("ExtractWindow_DestinationPrefix"), destinationDirectory);
        CurrentItemText.Text = T("ExtractWindow_Preparing");
        PauseResumeButton.Content = T("ExtractWindow_PauseButton");
        CancelButton.Content = T("Dialog_Cancel");
        UnlockButton.Content = T("ExtractWindow_UnlockButton");

        Closed += OnWindowClosed;
        _ = RunExtractionAsync();
    }

    private async Task RunExtractionAsync()
    {
        PauseResumeButton.IsEnabled = true;
        ErrorText.Visibility = Visibility.Collapsed;
        PasswordPanel.Visibility = Visibility.Collapsed;
        ProgressBar.IsIndeterminate = true;

        var progress = new Progress<ArchiveProgress>(p =>
        {
            DispatcherQueue.TryEnqueue(() => UpdateProgress(p));
        });

        try
        {
            Directory.CreateDirectory(_destinationDirectory);
            await _service.ExtractAllAsync(_archivePath, _destinationDirectory, _password, progress, _cts.Token, _pause);
            _isCompleted = true;
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = 100;
            PercentText.Text = "100%";
            CurrentItemText.Text = T("ExtractWindow_Done");
            PauseResumeButton.IsEnabled = false;
            await Task.Delay(350);
            Close();
        }
        catch (OperationCanceledException)
        {
            Close();
        }
        catch (Exception ex) when (IsPasswordFailure(ex))
        {
            ProgressBar.IsIndeterminate = false;
            PauseResumeButton.IsEnabled = false;
            PasswordPromptText.Text = T("ExtractWindow_PasswordRequired");
            PasswordPanel.Visibility = Visibility.Visible;
            PasswordInput.Focus(FocusState.Programmatic);
        }
        catch (Exception ex)
        {
            ProgressBar.IsIndeterminate = false;
            PauseResumeButton.IsEnabled = false;
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
            CancelButton.Content = T("Dialog_Ok");
        }
    }

    private void UpdateProgress(ArchiveProgress p)
    {
        if (_isCompleted) return;

        ProgressBar.IsIndeterminate = p.TotalBytes <= 0 && p.TotalItems <= 0;
        var pct = p.TotalBytes > 0
            ? Math.Clamp(p.Percentage * 100.0, 0, 100)
            : (p.TotalItems > 0 ? Math.Clamp((double)p.ProcessedItems / p.TotalItems * 100.0, 0, 100) : 0);

        ProgressBar.Value = pct;
        PercentText.Text = $"{pct:0}%";

        if (!_pause.IsPaused && !string.IsNullOrEmpty(p.CurrentItem))
        {
            CurrentItemText.Text = p.CurrentItem;
        }

        ItemsStatText.Text = string.Format(T("ExtractWindow_ItemsStat"), p.ProcessedItems, p.TotalItems);
        BytesStatText.Text = $"{ArchiveEntryViewModel.FormatSize(p.ProcessedBytes)} / {ArchiveEntryViewModel.FormatSize(p.TotalBytes)}";
        SpeedStatText.Text = string.Format(T("ExtractWindow_SpeedStat"), ArchiveEntryViewModel.FormatSize((long)Math.Max(0, p.BytesPerSecond)));
        EtaStatText.Text = p.Eta > TimeSpan.Zero
            ? string.Format(T("ExtractWindow_EtaStat"), FormatDuration(p.Eta))
            : string.Empty;
    }

    private void PauseResumeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_pause.IsPaused)
        {
            _pause.Resume();
            PauseResumeButton.Content = T("ExtractWindow_PauseButton");
            CurrentItemText.Text = T("ExtractWindow_Preparing");
        }
        else
        {
            _pause.Pause();
            PauseResumeButton.Content = T("ExtractWindow_ResumeButton");
            CurrentItemText.Text = T("ExtractWindow_Paused");
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (ErrorText.Visibility == Visibility.Visible)
        {
            Close();
            return;
        }

        _cts.Cancel();
        _pause.Resume();
    }

    private void UnlockButton_Click(object sender, RoutedEventArgs e)
    {
        _password = PasswordInput.Password;
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        _ = RunExtractionAsync();
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _cts.Cancel();
        _pause.Resume();
        _cts.Dispose();
        _pause.Dispose();
    }

    private static string FormatDuration(TimeSpan ts)
    {
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
        return $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    private static bool IsPasswordFailure(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is CryptographicException) return true;
            var msg = current.Message;
            if (!string.IsNullOrWhiteSpace(msg)
                && (msg.Contains("password", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("encrypted", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }

    private string T(string key)
    {
        var value = _resources.GetString(key);
        return string.IsNullOrWhiteSpace(value) ? key : value;
    }

    private void TrySetWindowIcon()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(baseDir, "favicon.ico"),
                Path.Combine(baseDir, "XZip.ico"),
                Path.Combine(baseDir, "Assets", "AppIcon.ico"),
            };
            var iconPath = candidates.FirstOrDefault(File.Exists);
            if (!string.IsNullOrEmpty(iconPath)) AppWindow.SetIcon(iconPath);
        }
        catch { }
    }

    private void ApplyBackdrop(BackdropKind kind)
    {
        SystemBackdrop = kind switch
        {
            BackdropKind.Mica when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.Base },
            BackdropKind.Acrylic when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            _ => null,
        };
    }

    private void ApplyTheme(ElementTheme theme)
    {
        if (Content is FrameworkElement fe) fe.RequestedTheme = theme;
    }
}
