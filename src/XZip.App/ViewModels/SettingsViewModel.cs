using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.Resources;

using XZip.App.Services;
using XZip.Core.Abstractions;

namespace XZip.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    public sealed record Option(string Value, string Label);

    private readonly ISettingsService _settings;
    private readonly ResourceLoader _resources = ResourceLoader.GetForViewIndependentUse();

    public SettingsViewModel(ISettingsService settings)
    {
        _settings = settings;
        _theme = NormalizeTheme(settings.Theme);
        _backdrop = NormalizeBackdrop(settings.Backdrop);
        _defaultFormat = NormalizeWritableFormat(settings.DefaultFormat);
        _language = NormalizeLanguage(settings.Language);
    }

    [ObservableProperty]
    private string _theme;

    [ObservableProperty]
    private string _backdrop;

    [ObservableProperty]
    private ArchiveFormat _defaultFormat;

    [ObservableProperty]
    private string _language;

    public IReadOnlyList<Option> Themes => new[]
    {
        new Option(nameof(ElementTheme.Default), T("Settings_Theme_System")),
        new Option(nameof(ElementTheme.Light), T("Settings_Theme_Light")),
        new Option(nameof(ElementTheme.Dark), T("Settings_Theme_Dark")),
    };

    public IReadOnlyList<Option> Backdrops => new[]
    {
        new Option(nameof(BackdropKind.Mica), T("Settings_Backdrop_Mica")),
        new Option(nameof(BackdropKind.Acrylic), T("Settings_Backdrop_Acrylic")),
        new Option(nameof(BackdropKind.None), T("Settings_Backdrop_None")),
    };

    public IReadOnlyList<ArchiveFormat> Formats { get; } = new[]
    {
        ArchiveFormat.Zip, ArchiveFormat.TarGz, ArchiveFormat.TarBz2, ArchiveFormat.Tar,
    };

    public IReadOnlyList<Option> Languages => new[]
    {
        new Option("system", T("Settings_Language_System")),
        new Option("ru", T("Settings_Language_Russian")),
        new Option("en", T("Settings_Language_English")),
    };

    public string Version => typeof(SettingsViewModel).Assembly.GetName().Version?.ToString() ?? "0.1.0";

    partial void OnThemeChanged(string value)
    {
        _settings.Theme = Enum.TryParse<ElementTheme>(value, out var theme) ? theme : ElementTheme.Default;
    }

    partial void OnBackdropChanged(string value)
    {
        _settings.Backdrop = Enum.TryParse<BackdropKind>(value, out var backdrop) ? backdrop : BackdropKind.Mica;
    }

    partial void OnDefaultFormatChanged(ArchiveFormat value) => _settings.DefaultFormat = NormalizeWritableFormat(value);

    partial void OnLanguageChanged(string value) => _settings.Language = NormalizeLanguage(value);

    private static string NormalizeTheme(ElementTheme value) => value switch
    {
        ElementTheme.Light => nameof(ElementTheme.Light),
        ElementTheme.Dark => nameof(ElementTheme.Dark),
        _ => nameof(ElementTheme.Default),
    };

    private static string NormalizeBackdrop(BackdropKind value) => value switch
    {
        BackdropKind.Acrylic => nameof(BackdropKind.Acrylic),
        BackdropKind.None => nameof(BackdropKind.None),
        _ => nameof(BackdropKind.Mica),
    };

    private static string NormalizeLanguage(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            "ru" => "ru",
            "en" => "en",
            _ => "system",
        };
    }

    private static ArchiveFormat NormalizeWritableFormat(ArchiveFormat value) => value switch
    {
        ArchiveFormat.Zip or ArchiveFormat.TarGz or ArchiveFormat.TarBz2 or ArchiveFormat.Tar => value,
        _ => ArchiveFormat.Zip,
    };

    private string T(string key)
    {
        var value = _resources.GetString(key);
        return string.IsNullOrWhiteSpace(value) ? key : value;
    }
}
