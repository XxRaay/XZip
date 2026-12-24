using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

using XZip.App.Services;
using XZip.App.Pages;
using XZip.App.ViewModels;
using XZip.Core;
using Windows.ApplicationModel.Activation;

namespace XZip.App;

/// <summary>
/// Application root. Bootstraps DI and the main window.
/// </summary>
public partial class App : Application
{
    private Window? _mainWindow;
    private bool _windowActivated;

    public static IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        try
        {
            Services = ConfigureServices();
            ApplyLanguageFromSettings();
            InitializeComponent();
            UnhandledException += OnUnhandledException;
        }
        catch (Exception ex)
        {
            WriteCrashLog("App ctor", ex);
            throw;
        }
    }

    internal static void WriteCrashLog(string stage, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XZip", "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"),
                $"[{DateTime.Now:O}] {stage}: {ex}\r\n");
        }
        catch
        {
            // Logging must never crash the app.
        }
    }

    public Window MainWindow => _mainWindow ?? throw new InvalidOperationException("MainWindow not yet created.");

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        try
        {
            _ = Services.GetRequiredService<ITempFileService>().CleanUpTempFilesAsync(TimeSpan.FromHours(1));
            var launchTarget = TryGetTargetFromActivation() ?? TryGetTargetFromLaunchArgs(args.Arguments);
            EnsureWindowAndActivate(launchTarget);
        }
        catch (Exception ex)
        {
            WriteCrashLog("OnLaunched", ex);
            throw;
        }
    }

    private static void ApplyLanguageFromSettings()
    {
        var settings = Services.GetRequiredService<ISettingsService>();
        var language = settings.Language switch
        {
            "ru" => "ru-RU",
            "en" => "en-US",
            _ => string.Empty,
        };

        // WinAppSDK 1.6+ ships an unpackaged-safe override; the legacy
        // Windows.Globalization API throws in unpackaged WinUI apps.
        // "system" keeps the Windows display language.
        if (string.IsNullOrEmpty(language)) return;

        try
        {
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        }
        catch (Exception ex)
        {
            WriteCrashLog("ApplyLanguage", ex);
        }
    }

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton(_ => ArchiveServiceFactory.CreateDefault());
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IFilePickerService, FilePickerService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ITempFileService, TempFileService>();

        services.AddSingleton<MainViewModel>();
        services.AddTransient<ArchiveExplorerViewModel>();
        services.AddTransient<CreateArchiveViewModel>();
        services.AddTransient<RecentViewModel>();
        services.AddTransient<SettingsViewModel>();

        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        WriteCrashLog("UnhandledException", e.Exception);
    }

    private record LaunchTarget(string Action, string Path);

    private void EnsureWindowAndActivate(LaunchTarget? target)
    {
        if (target is not null &&
            (string.Equals(target.Action, "extract-here", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(target.Action, "extract-to", StringComparison.OrdinalIgnoreCase)))
        {
            var archivePath = target.Path;
            var parent = Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? Environment.CurrentDirectory;
            string dest;
            if (string.Equals(target.Action, "extract-to", StringComparison.OrdinalIgnoreCase))
            {
                var name = Path.GetFileNameWithoutExtension(archivePath);
                if (name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                dest = Path.Combine(parent, name);
            }
            else
            {
                dest = parent;
            }

            var win = new ExtractionProgressWindow(
                Services.GetRequiredService<ArchiveService>(),
                Services.GetRequiredService<ISettingsService>(),
                archivePath,
                dest);
            _mainWindow = win;
            win.Activate();
            _windowActivated = true;
            return;
        }

        _mainWindow ??= Services.GetRequiredService<MainWindow>();

        if (!_windowActivated)
        {
            _mainWindow.Activate();
            _windowActivated = true;
        }

        var nav = Services.GetRequiredService<INavigationService>();
        if (target is not null)
        {
            if (string.Equals(target.Action, "create", StringComparison.OrdinalIgnoreCase))
            {
                nav.NavigateTo(typeof(CreateArchivePage), target.Path);
            }
            else
            {
                nav.NavigateTo(typeof(ArchiveExplorerPage), target.Path);
            }
        }
        else if (nav.CurrentPageType is null)
        {
            nav.NavigateTo(typeof(ArchiveExplorerPage));
        }
    }

    private static LaunchTarget? TryGetTargetFromLaunchArgs(string? args)
    {
        var candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(args))
        {
            var trimmed = args.Trim();
            candidates.Add(trimmed.Trim('"'));
            candidates.AddRange(trimmed.Split('"', StringSplitOptions.RemoveEmptyEntries));
            candidates.AddRange(trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        // Unpackaged WinUI may not forward arguments at all; read the real process command line.
        candidates.AddRange(Environment.GetCommandLineArgs().Skip(1));

        foreach (var raw in candidates)
        {
            var token = raw.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(token)) continue;

            // Protocol activation may be forwarded as a plain launch argument.
            if (token.StartsWith("xzip://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(token, UriKind.Absolute, out var protocolUri))
                {
                    var protocolTarget = TryGetTargetFromProtocol(protocolUri);
                    if (protocolTarget is not null) return protocolTarget;
                }
                continue;
            }

            if (IsLaunchablePath(token))
                return new LaunchTarget("open", token);
        }

        return null;
    }

    /// <summary>
    /// True for an existing file/folder that is a real launch target. Unpackaged
    /// WinUI activation often forwards the process path itself as an argument;
    /// it must not be treated as an archive to open.
    /// </summary>
    private static bool IsLaunchablePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (!File.Exists(path) && !Directory.Exists(path)) return false;

        try
        {
            var self = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(self) &&
                string.Equals(Path.GetFullPath(path), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch
        {
            // Best effort.
        }

        return true;
    }

    private static LaunchTarget? TryGetTargetFromProtocol(Uri? uri)
    {
        if (uri is null) return null;
        if (!string.Equals(uri.Scheme, "xzip", StringComparison.OrdinalIgnoreCase)) return null;

        var action = uri.Host.ToLowerInvariant();
        var query = uri.Query?.TrimStart('?') ?? string.Empty;
        if (string.IsNullOrWhiteSpace(query)) return null;

        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (!string.Equals(kv[0], "path", StringComparison.OrdinalIgnoreCase)) continue;
            var value = Uri.UnescapeDataString(kv[1]);
            return (File.Exists(value) || Directory.Exists(value)) ? new LaunchTarget(action, value) : null;
        }

        return null;
    }

    private static LaunchTarget? TryGetTargetFromActivation()
    {
        try
        {
            var activated = AppInstance.GetCurrent().GetActivatedEventArgs();
            if (activated is null) return null;

            if (activated.Kind == ExtendedActivationKind.File &&
                activated.Data is IFileActivatedEventArgs fileArgs)
            {
                foreach (var item in fileArgs.Files)
                {
                    if (item is Windows.Storage.StorageFile file && File.Exists(file.Path))
                    {
                        return new LaunchTarget("open", file.Path);
                    }
                }
            }

            if (activated.Kind == ExtendedActivationKind.Protocol &&
                activated.Data is IProtocolActivatedEventArgs protocolArgs)
            {
                return TryGetTargetFromProtocol(protocolArgs.Uri);
            }

            if (activated.Kind == ExtendedActivationKind.Launch &&
                activated.Data is ILaunchActivatedEventArgs launchArgs)
            {
                return TryGetTargetFromLaunchArgs(launchArgs.Arguments);
            }
        }
        catch
        {
            // Best-effort activation parse.
        }

        return null;
    }
}
