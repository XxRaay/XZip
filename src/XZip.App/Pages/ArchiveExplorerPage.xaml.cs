using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.Resources;
using Windows.Storage;

using XZip.App.Services;
using XZip.App.ViewModels;

namespace XZip.App.Pages;

public sealed partial class ArchiveExplorerPage : Page
{
    public ArchiveExplorerViewModel ViewModel { get; }

    private readonly IFilePickerService _picker;
    private readonly IDialogService _dialogs;
    private readonly ResourceLoader _resources = ResourceLoader.GetForViewIndependentUse();

    public ArchiveExplorerPage()
    {
        ViewModel = App.Services.GetRequiredService<ArchiveExplorerViewModel>();
        _picker = App.Services.GetRequiredService<IFilePickerService>();
        _dialogs = App.Services.GetRequiredService<IDialogService>();

        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string path && File.Exists(path))
        {
            _ = ViewModel.OpenAsync(path);
        }
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var path = await _picker.PickArchiveToOpenAsync(((App)Application.Current).MainWindow);
        if (!string.IsNullOrEmpty(path))
        {
            await ViewModel.OpenAsync(path);
        }
    }

    private async void ExtractAll_Click(object sender, RoutedEventArgs e)
    {
        var dest = await _picker.PickFolderAsync(((App)Application.Current).MainWindow);
        if (string.IsNullOrEmpty(dest)) return;

        try
        {
            var extracted = await ViewModel.ExtractAllAsync(dest, null, CancellationToken.None);
            if (!extracted) return;

            var openFolder = await _dialogs.ConfirmAsync(
                T("Dialog_ExtractDone_Title"),
                string.Format(T("Dialog_ExtractDone_All_Message"), dest),
                XamlRoot,
                primaryText: T("Dialog_OpenFolder"),
                closeText: T("Dialog_Ok"));

            if (openFolder)
            {
                OpenFolderInExplorer(dest);
            }
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Dialog_ExtractError_Title"), ex.Message, XamlRoot);
        }
    }

    private void Entries_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedCount = EntriesList.SelectedItems.Count;
    }

    private async void ExtractSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = EntriesList.SelectedItems.OfType<ArchiveEntryViewModel>().ToList();
        if (selected.Count == 0) return;

        var dest = await _picker.PickFolderAsync(((App)Application.Current).MainWindow);
        if (string.IsNullOrEmpty(dest)) return;

        try
        {
            var extracted = await ViewModel.ExtractSelectedAsync(dest, selected, null, CancellationToken.None);
            if (!extracted) return;

            var openFolder = await _dialogs.ConfirmAsync(
                T("Dialog_ExtractDone_Title"),
                string.Format(T("Dialog_ExtractDone_Selected_Message"), dest),
                XamlRoot,
                primaryText: T("Dialog_OpenFolder"),
                closeText: T("Dialog_Ok"));

            if (openFolder)
            {
                OpenFolderInExplorer(dest);
            }
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Dialog_ExtractError_Title"), ex.Message, XamlRoot);
        }
    }

    private async void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(((App)Application.Current).MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
            picker.FileTypeFilter.Add("*");

            var files = await picker.PickMultipleFilesAsync();
            if (files is null || files.Count == 0) return;

            var paths = files.Select(f => f.Path).ToList();
            await ViewModel.AddFilesToArchiveAsync(paths);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Status_ErrorPrefix"), ex.Message, XamlRoot);
        }
    }

    private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = EntriesList.SelectedItems.OfType<ArchiveEntryViewModel>().ToList();
        if (selected.Count == 0) return;

        var confirmed = await _dialogs.ConfirmAsync(
            T("Dialog_Delete_Title"),
            string.Format(T("Dialog_Delete_Message"), selected.Count),
            XamlRoot,
            primaryText: T("ArchiveExplorer_ContextMenu_Delete"),
            closeText: T("Dialog_Cancel"));

        if (!confirmed) return;

        try
        {
            await ViewModel.DeleteEntriesAsync(selected);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Status_ErrorPrefix"), ex.Message, XamlRoot);
        }
    }

    private async void TestArchive_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var result = await ViewModel.TestArchiveAsync();
            if (result is null) return;

            if (result.Success)
            {
                await _dialogs.ShowMessageAsync(
                    T("Dialog_Test_Title"),
                    string.Format(T("Dialog_Test_Success"), result.TotalEntries),
                    XamlRoot);
            }
            else
            {
                var errorsStr = string.Join("\n", result.Errors.Take(10));
                await _dialogs.ShowMessageAsync(
                    T("Dialog_Test_Title"),
                    string.Format(T("Dialog_Test_Failed"), result.Errors.Count, errorsStr),
                    XamlRoot);
            }
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Status_ErrorPrefix"), ex.Message, XamlRoot);
        }
    }

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string col)
        {
            ViewModel.SortBy(col);
        }
    }

    private async void GoUp_Click(object sender, RoutedEventArgs e) => await ViewModel.GoUpAsync();

    private async void Entries_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (EntriesList.SelectedItem is ArchiveEntryViewModel vm)
        {
            if (vm.IsDirectory)
            {
                await ViewModel.NavigateToAsync(vm.Path);
            }
            else
            {
                await OpenEntryExternallyAsync(vm);
            }
        }
    }

    private async void ContextOpen_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesList.SelectedItem is ArchiveEntryViewModel vm)
        {
            if (vm.IsDirectory)
            {
                await ViewModel.NavigateToAsync(vm.Path);
            }
            else
            {
                await OpenEntryExternallyAsync(vm);
            }
        }
    }

    private void ContextCopyPath_Click(object sender, RoutedEventArgs e)
    {
        var selected = EntriesList.SelectedItems.OfType<ArchiveEntryViewModel>().ToList();
        if (selected.Count == 0) return;

        var dp = new DataPackage();
        dp.SetText(string.Join(Environment.NewLine, selected.Select(s => s.Path)));
        Clipboard.SetContent(dp);
    }

    private async void ContextProperties_Click(object sender, RoutedEventArgs e)
    {
        if (EntriesList.SelectedItem is not ArchiveEntryViewModel vm) return;

        var details = $"Имя: {vm.Name}\nПуть: {vm.Path}\nРазмер: {vm.SizeText}\nСжатый: {vm.CompressedSizeText}\nСтепень: {vm.RatioText}\nCRC32: {vm.Crc32Text}\nИзменен: {vm.ModifiedText}";
        await _dialogs.ShowMessageAsync(T("ArchiveExplorer_ContextMenu_Properties"), details, XamlRoot);
    }

    private async Task OpenEntryExternallyAsync(ArchiveEntryViewModel vm)
    {
        try
        {
            var tempFile = await ViewModel.ExtractTempFileForOpeningAsync(vm);
            if (string.IsNullOrEmpty(tempFile) || !File.Exists(tempFile)) return;

            var lastWrite = File.GetLastWriteTimeUtc(tempFile);

            var psi = new ProcessStartInfo
            {
                FileName = tempFile,
                UseShellExecute = true,
            };

            Process.Start(psi);

            _ = Task.Run(async () =>
            {
                for (int i = 0; i < 300; i++)
                {
                    await Task.Delay(2000);
                    if (!File.Exists(tempFile)) break;
                    var currentWrite = File.GetLastWriteTimeUtc(tempFile);
                    if (currentWrite > lastWrite)
                    {
                        lastWrite = currentWrite;
                        DispatcherQueue.TryEnqueue(async () =>
                        {
                            var update = await _dialogs.ConfirmAsync(
                                T("Dialog_FileModified_Title"),
                                string.Format(T("Dialog_FileModified_Message"), vm.Name),
                                XamlRoot,
                                primaryText: T("Dialog_UpdateArchive"),
                                closeText: T("Dialog_No"));

                            if (update)
                            {
                                await ViewModel.UpdateSingleFileAsync(tempFile, vm.Path);
                            }
                        });
                        break;
                    }
                }
            });
        }
        catch (Exception ex)
        {
            await _dialogs.ShowMessageAsync(T("Status_ErrorPrefix"), ex.Message, XamlRoot);
        }
    }

    private async void Breadcrumb_Clicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index == 0)
        {
            await ViewModel.NavigateToAsync(string.Empty);
            return;
        }

        var parts = ViewModel.CurrentFolder
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Take(args.Index);
        await ViewModel.NavigateToAsync(string.Join('/', parts));
    }

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;

            var items = await e.DataView.GetStorageItemsAsync();
            var first = items.FirstOrDefault(i => i is StorageFile);
            if (first is StorageFile file)
            {
                await ViewModel.OpenAsync(file.Path);
            }
        }
        catch (Exception ex)
        {
            ViewModel.StatusText = ex.Message;
        }
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Link;
            e.DragUIOverride.Caption = T("ArchiveExplorer_DragOpenCaption");
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsContentVisible = true;
        }
    }

    private async void Archive_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.DataView.Properties.ContainsKey("XZipInternalDrag")) return;
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;

            var items = await e.DataView.GetStorageItemsAsync();
            var tempDragRoot = Path.Combine(Path.GetTempPath(), "XZip", "drag-");
            var currentArchive = ViewModel.ArchivePath;

            var paths = items
                .Select(i => i.Path)
                .Where(p => !string.IsNullOrEmpty(p)
                    && !string.Equals(p, currentArchive, StringComparison.OrdinalIgnoreCase)
                    && !p.StartsWith(tempDragRoot, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (paths.Count > 0)
            {
                await ViewModel.AddFilesToArchiveAsync(paths);
            }
        }
        catch (Exception ex)
        {
            ViewModel.StatusText = ex.Message;
        }
    }

    private void Archive_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Properties.ContainsKey("XZipInternalDrag"))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = T("Create_DragAddCaption");
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsContentVisible = true;
        }
    }

    private async void Entries_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        try
        {
            var entries = e.Items.OfType<ArchiveEntryViewModel>()
                .Where(v => !v.IsDirectory).ToList();
            if (entries.Count == 0)
            {
                e.Cancel = true;
                return;
            }

            e.Data.RequestedOperation = DataPackageOperation.Copy;
            e.Data.Properties["XZipInternalDrag"] = ViewModel.ArchivePath ?? "1";
            e.Data.Properties.Title = T("ArchiveExplorer_DragFilesTitle");

            var temp = Path.Combine(Path.GetTempPath(), "XZip", "drag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);

            var files = new List<StorageFile>();
            foreach (var entry in entries)
            {
                try
                {
                    var safeName = Path.GetFileName(entry.Name);
                    var destPath = Path.Combine(temp, safeName);

                    await using var src = await ViewModel.OpenEntryStreamAsync(entry, CancellationToken.None);
                    if (src is null) continue;
                    await using (var dst = File.Create(destPath))
                    {
                        await src.CopyToAsync(dst);
                    }
                    var sf = await StorageFile.GetFileFromPathAsync(destPath);
                    files.Add(sf);
                }
                catch
                {
                    // Skip files that fail to extract.
                }
            }

            if (files.Count == 0)
            {
                e.Cancel = true;
                return;
            }

            e.Data.SetStorageItems(files);
        }
        catch
        {
            e.Cancel = true;
        }
    }

    private async void SubmitPassword_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ApplyPasswordAsync();
    }

    private void CancelPasswordPrompt_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.HidePasswordPrompt();
    }

    private static void OpenFolderInExplorer(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                });
                return;
            }
        }
        catch
        {
            // fallback to Launcher
        }

        try
        {
            _ = Windows.System.Launcher.LaunchFolderPathAsync(path);
        }
        catch
        {
            // best effort
        }
    }

    private string T(string key)
    {
        var value = _resources.GetString(key);
        return string.IsNullOrWhiteSpace(value) ? key : value;
    }
}
