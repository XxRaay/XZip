using System.Collections.ObjectModel;
using System.Security.Cryptography;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Windows.ApplicationModel.Resources;

using XZip.App.Services;
using XZip.Core;
using XZip.Core.Abstractions;

namespace XZip.App.ViewModels;

public partial class ArchiveExplorerViewModel : ObservableObject, IDisposable
{
    private enum PendingActionKind
    {
        None,
        ExtractAll,
        ExtractSelected,
    }

    private readonly ArchiveService _service;
    private readonly ISettingsService _settings;
    private readonly ITempFileService _tempFiles;
    private readonly ResourceLoader _resources = ResourceLoader.GetForViewIndependentUse();
    private ArchiveHandle? _handle;
    private List<ArchiveEntryViewModel> _allEntries = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string? _archivePath;

    [ObservableProperty]
    private string? _archiveName;

    [ObservableProperty]
    private string _currentFolder = "";

    [ObservableProperty]
    private string? _statusText;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _searchText;

    [ObservableProperty]
    private bool _isPasswordPromptVisible;

    [ObservableProperty]
    private string _passwordInput = string.Empty;

    [ObservableProperty]
    private string? _passwordPromptMessage;

    [ObservableProperty]
    private int _selectedCount;

    [ObservableProperty]
    private string _sortColumn = "Name";

    [ObservableProperty]
    private bool _sortAscending = true;

    private bool _archiveContainsEncryptedEntries;
    private string? _archivePassword;
    private PendingActionKind _pendingAction = PendingActionKind.None;
    private string? _pendingDestination;
    private IReadOnlyList<ArchiveEntryViewModel> _pendingSelectedEntries = Array.Empty<ArchiveEntryViewModel>();

    public ObservableCollection<ArchiveEntryViewModel> VisibleEntries { get; } = new();
    public ObservableCollection<string> Breadcrumbs { get; } = new();

    public bool IsEmpty => _handle is null;
    public bool HasSelection => SelectedCount > 0;

    public ArchiveExplorerViewModel(ArchiveService service, ISettingsService settings, ITempFileService tempFiles)
    {
        _service = service;
        _settings = settings;
        _tempFiles = tempFiles;
    }

    [RelayCommand]
    public async Task OpenAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        HidePasswordPrompt();
        IsBusy = true;
        StatusText = T("Status_OpeningArchive");

        try
        {
            await CloseAsync();

            _handle = await _service.OpenAsync(path);
            ArchivePath = path;
            ArchiveName = Path.GetFileName(path);

            var list = new List<ArchiveEntryViewModel>();
            await foreach (var e in _service.EnumerateAsync(_handle))
            {
                list.Add(new ArchiveEntryViewModel(e));
            }

            _allEntries = list;
            _archiveContainsEncryptedEntries = list.Any(e => e.IsEncrypted);
            CurrentFolder = "";
            UpdateBreadcrumbs();
            ApplyFilter();
            _settings.AddRecent(path);
            StatusText = string.Format(
                T("Status_ItemsSummary"),
                list.Count,
                ArchiveEntryViewModel.FormatSize(new FileInfo(path).Length));
        }
        catch (Exception ex)
        {
            if (IsPasswordFailure(ex))
            {
                await CloseAsync();
                IsPasswordPromptVisible = true;
                PasswordPromptMessage = T("PasswordPrompt_OpenFailed");
                StatusText = T("Status_PasswordRequired");
            }
            else
            {
                StatusText = $"{T("Status_ErrorPrefix")}: {ex.Message}";
            }
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    public async Task<bool> ApplyPasswordAsync()
    {
        if (string.IsNullOrWhiteSpace(ArchivePath)) return false;
        if (string.IsNullOrWhiteSpace(PasswordInput))
        {
            PasswordPromptMessage = T("PasswordPrompt_EnterPassword");
            return false;
        }

        IsBusy = true;
        StatusText = T("Status_VerifyingPassword");

        try
        {
            var path = ArchivePath;
            var password = PasswordInput;
            var pendingAction = _pendingAction;
            var pendingDestination = _pendingDestination;
            var pendingSelectedEntries = _pendingSelectedEntries;
            await CloseAsync();
            _handle = await _service.OpenAsync(path, password);
            ArchivePath = path;
            ArchiveName = Path.GetFileName(path);

            var list = new List<ArchiveEntryViewModel>();
            await foreach (var e in _service.EnumerateAsync(_handle))
            {
                list.Add(new ArchiveEntryViewModel(e));
            }

            _allEntries = list;
            _archiveContainsEncryptedEntries = list.Any(e => e.IsEncrypted && !e.IsDirectory && e.Entry.Size > 0);
            if (_archiveContainsEncryptedEntries)
            {
                var probe = list.FirstOrDefault(e => e.IsEncrypted && !e.IsDirectory && e.Entry.Size > 0);
                if (probe is not null)
                {
                    await using var stream = await _service.OpenEntryAsync(_handle, probe.Entry, CancellationToken.None);
                    _ = stream.ReadByte();
                }
            }

            _archivePassword = password;
            CurrentFolder = "";
            UpdateBreadcrumbs();
            ApplyFilter();
            _settings.AddRecent(path);
            StatusText = string.Format(
                T("Status_ItemsSummary"),
                list.Count,
                ArchiveEntryViewModel.FormatSize(new FileInfo(path).Length));
            _pendingAction = pendingAction;
            _pendingDestination = pendingDestination;
            _pendingSelectedEntries = pendingSelectedEntries;
            HidePasswordPrompt();
            await ResumePendingActionAsync();
            return true;
        }
        catch (Exception ex)
        {
            if (IsPasswordFailure(ex))
            {
                PasswordPromptMessage = T("PasswordPrompt_WrongPassword");
                StatusText = T("Status_WrongPassword");
                _archivePassword = null;
                IsPasswordPromptVisible = true;
            }
            else
            {
                HidePasswordPrompt();
                StatusText = $"{T("Status_ErrorPrefix")}: {ex.Message}";
            }

            return false;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    public Task NavigateToAsync(string folder)
    {
        CurrentFolder = (folder ?? string.Empty).Replace('\\', '/').TrimStart('/');
        UpdateBreadcrumbs();
        ApplyFilter();
        return Task.CompletedTask;
    }

    [RelayCommand]
    public Task GoUpAsync()
    {
        if (string.IsNullOrEmpty(CurrentFolder)) return Task.CompletedTask;
        var idx = CurrentFolder.TrimEnd('/').LastIndexOf('/');
        CurrentFolder = idx > 0 ? CurrentFolder[..idx] : "";
        UpdateBreadcrumbs();
        ApplyFilter();
        return Task.CompletedTask;
    }

    public async Task<bool> ExtractAllAsync(string destination, IProgress<ArchiveProgress>? progress, CancellationToken ct)
    {
        if (_handle is null) return false;
        IsBusy = true;
        StatusText = T("Status_Extracting");
        try
        {
            if (!await EnsurePasswordReadyAsync(ct))
            {
                _pendingAction = PendingActionKind.ExtractAll;
                _pendingDestination = destination;
                _pendingSelectedEntries = Array.Empty<ArchiveEntryViewModel>();
                StatusText = T("Status_PasswordRequired");
                return false;
            }

            await _service.ExtractAsync(_handle, destination, new ExtractOptions
            {
                Password = _archivePassword,
            }, progress, ct);
            StatusText = T("Status_Done");
            return true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> ExtractSelectedAsync(
        string destination,
        IReadOnlyList<ArchiveEntryViewModel> selectedEntries,
        IProgress<ArchiveProgress>? progress,
        CancellationToken ct)
    {
        if (_handle is null || selectedEntries.Count == 0) return false;
        IsBusy = true;
        StatusText = T("Status_ExtractingSelected");
        try
        {
            if (!await EnsurePasswordReadyAsync(ct))
            {
                _pendingAction = PendingActionKind.ExtractSelected;
                _pendingDestination = destination;
                _pendingSelectedEntries = selectedEntries.ToList();
                StatusText = T("Status_PasswordRequired");
                return false;
            }

            var selected = selectedEntries
                .Select(v => v.Path.Replace('\\', '/').TrimStart('/'))
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await _service.ExtractAsync(_handle, destination, new ExtractOptions
            {
                Filter = entry =>
                {
                    var key = entry.FullPath.Replace('\\', '/').TrimStart('/');
                    foreach (var item in selected)
                    {
                        if (item.EndsWith('/'))
                        {
                            if (key.StartsWith(item, StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                        else if (string.Equals(key, item, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }

                    return false;
                },
                Password = _archivePassword,
            }, progress, ct);

            StatusText = T("Status_Done");
            return true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<Stream?> OpenEntryStreamAsync(ArchiveEntryViewModel vm, CancellationToken ct)
    {
        if (_handle is null) return null;
        if (!await EnsurePasswordReadyAsync(ct))
        {
            StatusText = T("Status_PasswordRequired");
            return null;
        }

        return await _service.OpenEntryAsync(_handle, vm.Entry, ct);
    }

    partial void OnSearchTextChanged(string? value) => ApplyFilter();
    partial void OnSelectedCountChanged(int value) => OnPropertyChanged(nameof(HasSelection));

    private sealed class DirectoryAccumulator
    {
        public string Name { get; set; } = string.Empty;
        public long Size { get; set; }
        public long CompressedSize { get; set; }
        public DateTime? LastModified { get; set; }
        public bool IsEncrypted { get; set; }
    }

    private void ApplyFilter()
    {
        VisibleEntries.Clear();
        var prefix = string.IsNullOrEmpty(CurrentFolder) ? string.Empty : CurrentFolder.TrimEnd('/') + "/";
        var search = SearchText?.Trim();

        var dirs = new Dictionary<string, DirectoryAccumulator>(StringComparer.OrdinalIgnoreCase);
        var dirOrder = new List<string>();
        var files = new List<ArchiveEntryViewModel>();

        foreach (var e in _allEntries)
        {
            var path = e.Path.Replace('\\', '/').TrimStart('/');
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = path[prefix.Length..];
            if (string.IsNullOrEmpty(rel)) continue;

            var slash = rel.IndexOf('/');
            if (slash >= 0)
            {
                var dirName = rel[..slash];
                if (!dirs.TryGetValue(dirName, out var acc))
                {
                    acc = new DirectoryAccumulator { Name = dirName };
                    dirs[dirName] = acc;
                    dirOrder.Add(dirName);
                }

                if (!e.IsDirectory)
                {
                    acc.Size += e.Entry.Size;
                    acc.CompressedSize += e.Entry.CompressedSize;
                }

                if (e.IsEncrypted)
                {
                    acc.IsEncrypted = true;
                }

                if (e.Entry.LastModified is { } lm)
                {
                    if (acc.LastModified is null || lm > acc.LastModified)
                    {
                        acc.LastModified = lm;
                    }
                }
            }
            else if (e.IsDirectory)
            {
                var dirName = rel.TrimEnd('/');
                if (string.IsNullOrEmpty(dirName)) continue;

                if (!dirs.TryGetValue(dirName, out var acc))
                {
                    acc = new DirectoryAccumulator { Name = dirName };
                    dirs[dirName] = acc;
                    dirOrder.Add(dirName);
                }

                if (e.IsEncrypted)
                {
                    acc.IsEncrypted = true;
                }

                if (e.Entry.LastModified is { } lm)
                {
                    if (acc.LastModified is null || lm > acc.LastModified)
                    {
                        acc.LastModified = lm;
                    }
                }
            }
            else
            {
                if (string.IsNullOrEmpty(search) ||
                    rel.Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(e);
                }
            }
        }

        var dirViewModels = new List<ArchiveEntryViewModel>();
        foreach (var dirName in dirOrder)
        {
            if (!dirs.TryGetValue(dirName, out var dir)) continue;
            if (!string.IsNullOrEmpty(search) &&
                !dir.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dummy = new ArchiveEntry
            {
                Key = prefix + dir.Name + "/",
                FullPath = prefix + dir.Name + "/",
                Name = dir.Name,
                IsDirectory = true,
                IsEncrypted = dir.IsEncrypted,
                Size = dir.Size,
                CompressedSize = dir.CompressedSize,
                LastModified = dir.LastModified,
                Token = new object(),
            };
            dirViewModels.Add(new ArchiveEntryViewModel(dummy));
        }

        foreach (var d in SortEntries(dirViewModels))
        {
            VisibleEntries.Add(d);
        }

        foreach (var f in SortEntries(files))
        {
            VisibleEntries.Add(f);
        }
    }

    [RelayCommand]
    public void SortBy(string column)
    {
        if (string.Equals(SortColumn, column, StringComparison.OrdinalIgnoreCase))
        {
            SortAscending = !SortAscending;
        }
        else
        {
            SortColumn = column;
            SortAscending = true;
        }
        ApplyFilter();
    }

    private IEnumerable<ArchiveEntryViewModel> SortEntries(IEnumerable<ArchiveEntryViewModel> source)
    {
        return (SortColumn.ToLowerInvariant(), SortAscending) switch
        {
            ("size", true) => source.OrderBy(e => e.Entry.Size),
            ("size", false) => source.OrderByDescending(e => e.Entry.Size),
            ("compressed", true) => source.OrderBy(e => e.Entry.CompressedSize),
            ("compressed", false) => source.OrderByDescending(e => e.Entry.CompressedSize),
            ("ratio", true) => source.OrderBy(e => e.Entry.CompressionRatio),
            ("ratio", false) => source.OrderByDescending(e => e.Entry.CompressionRatio),
            ("modified", true) => source.OrderBy(e => e.Entry.LastModified ?? DateTime.MinValue),
            ("modified", false) => source.OrderByDescending(e => e.Entry.LastModified ?? DateTime.MinValue),
            ("crc32", true) => source.OrderBy(e => e.Entry.Crc32 ?? 0),
            ("crc32", false) => source.OrderByDescending(e => e.Entry.Crc32 ?? 0),
            ("name", false) => source.OrderByDescending(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => source.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase),
        };
    }

    public async Task<string?> ExtractTempFileForOpeningAsync(ArchiveEntryViewModel vm, CancellationToken ct = default)
    {
        if (_handle is null || vm.IsDirectory) return null;
        var tempFolder = Path.Combine(Path.GetTempPath(), "XZip", "open-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempFolder);
        var targetFile = Path.Combine(tempFolder, vm.Name);

        await using var src = await OpenEntryStreamAsync(vm, ct);
        if (src is null) return null;

        await using (var dst = File.Create(targetFile))
        {
            await src.CopyToAsync(dst, ct);
        }

        return targetFile;
    }

    public async Task UpdateSingleFileAsync(string localFilePath, string archiveEntryPath, CancellationToken ct = default)
    {
        if (_handle is null || string.IsNullOrEmpty(ArchivePath)) return;
        var item = SourceItem.FromFile(localFilePath, archiveEntryPath);
        await _service.AddFilesAsync(_handle, new[] { item }, ct);
        await OpenAsync(ArchivePath);
    }

    public async Task DeleteEntriesAsync(IEnumerable<ArchiveEntryViewModel> entries, CancellationToken ct = default)
    {
        if (_handle is null || string.IsNullOrEmpty(ArchivePath)) return;
        var keys = entries.Select(e => e.Path).Where(p => !string.IsNullOrEmpty(p)).ToList();
        if (keys.Count == 0) return;

        IsBusy = true;
        StatusText = T("ArchiveExplorer_ContextMenu_Delete");
        try
        {
            await _service.DeleteEntriesAsync(_handle, keys, ct);
            await OpenAsync(ArchivePath);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task AddFilesToArchiveAsync(IEnumerable<string> paths, CancellationToken ct = default)
    {
        if (_handle is null || string.IsNullOrEmpty(ArchivePath)) return;
        var items = new List<SourceItem>();
        var prefix = string.IsNullOrEmpty(CurrentFolder) ? string.Empty : CurrentFolder.TrimEnd('/') + "/";

        foreach (var p in paths)
        {
            if (File.Exists(p))
            {
                var name = Path.GetFileName(p);
                items.Add(SourceItem.FromFile(p, prefix + name));
            }
            else if (Directory.Exists(p))
            {
                var dirName = Path.GetFileName(p.TrimEnd(Path.DirectorySeparatorChar));
                items.Add(SourceItem.FromDirectory(p, prefix + dirName));
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(p, f);
                    items.Add(SourceItem.FromFile(f, prefix + dirName + "/" + rel.Replace('\\', '/')));
                }
            }
        }

        if (items.Count == 0) return;

        IsBusy = true;
        StatusText = T("ArchiveExplorer_AddFilesText");
        try
        {
            await _service.AddFilesAsync(_handle, items, ct);
            await OpenAsync(ArchivePath);
        }
        catch (Exception ex)
        {
            StatusText = $"{T("Status_ErrorPrefix")}: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<ArchiveTestResult?> TestArchiveAsync(CancellationToken ct = default)
    {
        if (_handle is null) return null;
        IsBusy = true;
        StatusText = T("ArchiveExplorer_TestText");
        try
        {
            return await _service.TestArchiveAsync(_handle, ct);
        }
        finally
        {
            IsBusy = false;
            StatusText = T("Status_Done");
        }
    }

    private void UpdateBreadcrumbs()
    {
        Breadcrumbs.Clear();
        Breadcrumbs.Add(ArchiveName ?? "");
        if (string.IsNullOrEmpty(CurrentFolder)) return;
        foreach (var p in CurrentFolder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            Breadcrumbs.Add(p);
        }
    }

    public async Task CloseAsync()
    {
        if (_handle is not null)
        {
            await _handle.DisposeAsync();
            _handle = null;
        }
        ArchivePath = null;
        ArchiveName = null;
        _allEntries.Clear();
        _archiveContainsEncryptedEntries = false;
        _archivePassword = null;
        _pendingAction = PendingActionKind.None;
        _pendingDestination = null;
        _pendingSelectedEntries = Array.Empty<ArchiveEntryViewModel>();
        VisibleEntries.Clear();
        Breadcrumbs.Clear();
        SelectedCount = 0;
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void Dispose()
    {
        _ = CloseAsync();
    }

    public void HidePasswordPrompt()
    {
        IsPasswordPromptVisible = false;
        PasswordPromptMessage = null;
        PasswordInput = string.Empty;
    }

    private Task<bool> EnsurePasswordReadyAsync(CancellationToken ct)
    {
        if (!_archiveContainsEncryptedEntries)
        {
            return Task.FromResult(true);
        }

        if (!string.IsNullOrWhiteSpace(_archivePassword))
        {
            return Task.FromResult(true);
        }

        IsPasswordPromptVisible = true;
        PasswordPromptMessage = T("PasswordPrompt_ActionNeedsPassword");
        return Task.FromResult(false);
    }

    private async Task ResumePendingActionAsync()
    {
        var action = _pendingAction;
        var destination = _pendingDestination;
        var selected = _pendingSelectedEntries;

        _pendingAction = PendingActionKind.None;
        _pendingDestination = null;
        _pendingSelectedEntries = Array.Empty<ArchiveEntryViewModel>();

        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        switch (action)
        {
            case PendingActionKind.ExtractAll:
                await ExtractAllAsync(destination, null, CancellationToken.None);
                break;
            case PendingActionKind.ExtractSelected:
                await ExtractSelectedAsync(destination, selected, null, CancellationToken.None);
                break;
        }
    }

    private string T(string key)
    {
        var value = _resources.GetString(key);
        return string.IsNullOrWhiteSpace(value) ? key : value;
    }

    private static bool IsPasswordFailure(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is CryptographicException)
            {
                return true;
            }

            var msg = current.Message;
            if (!string.IsNullOrWhiteSpace(msg)
                && (msg.Contains("password", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("encrypted", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("crc", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
