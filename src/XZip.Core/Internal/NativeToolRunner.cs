using System.Diagnostics;
using System.Text;
using XZip.Core.Abstractions;

namespace XZip.Core.Internal;

internal static class NativeToolRunner
{
    public static async Task Create7zAsync(
        string outputPath,
        IReadOnlyList<SourceItem> items,
        CreateOptions options,
        IProgress<ArchiveProgress>? progress,
        CancellationToken ct)
    {
        var exe = ToolLocator.Find7z();
        if (exe is null)
        {
            throw new FileNotFoundException(
                "7-Zip executable (7z.exe) was not found. Please ensure 7-Zip is installed or 7z.exe is present in Tools.");
        }

        var tracker = new ProgressTracker(progress);
        var totalBytes = items.Where(i => !i.IsDirectory).Sum(i => i.Size);
        tracker.SetTotal(totalBytes, items.Count);

        // Prepare staging directory or direct files
        var stagingDir = Path.Combine(Path.GetTempPath(), "xzip-7z-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);

        var listFilePath = Path.Combine(stagingDir, "files.lst");
        var relativePaths = new List<string>();

        try
        {
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                tracker.BeginItem(item.EntryPath, item.Size);

                var targetInStaging = Path.Combine(stagingDir, item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                if (item.IsDirectory)
                {
                    Directory.CreateDirectory(targetInStaging);
                }
                else
                {
                    var parent = Path.GetDirectoryName(targetInStaging);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    // Try hard link first (instant, 0 disk space), fallback to copy
                    if (!TryCreateHardLink(item.AbsolutePath, targetInStaging))
                    {
                        File.Copy(item.AbsolutePath, targetInStaging, overwrite: true);
                    }
                    relativePaths.Add(item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    tracker.AddBytes(item.Size);
                }
                tracker.CompleteItem();
            }

            var utf8NoBom = new UTF8Encoding(false);
            await File.WriteAllLinesAsync(listFilePath, relativePaths, utf8NoBom, ct).ConfigureAwait(false);

            var mx = Math.Clamp(options.CompressionLevel, 0, 9);
            var args = new StringBuilder();
            args.Append($"a -t7z -mx{mx} -y ");

            if (!string.IsNullOrEmpty(options.Password))
            {
                args.Append($"-p\"{options.Password}\" ");
                if (options.UseAesEncryption)
                {
                    args.Append("-mhe=on "); // Encrypt header/filenames
                }
            }

            var absOutput = Path.GetFullPath(outputPath);
            var parentOut = Path.GetDirectoryName(absOutput);
            if (!string.IsNullOrEmpty(parentOut)) Directory.CreateDirectory(parentOut);

            args.Append($"\"{absOutput}\" \"@{listFilePath}\"");

            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args.ToString(),
                WorkingDirectory = stagingDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = new Process { StartInfo = startInfo };
            proc.Start();

            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);

            await proc.WaitForExitAsync(ct).ConfigureAwait(false);

            if (proc.ExitCode != 0)
            {
                var err = await errTask.ConfigureAwait(false);
                var stdout = await outTask.ConfigureAwait(false);
                throw new InvalidOperationException($"7-Zip failed with exit code {proc.ExitCode}: {err}\n{stdout}");
            }

            tracker.Finish();
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    public static async Task CreateRarAsync(
        string outputPath,
        IReadOnlyList<SourceItem> items,
        CreateOptions options,
        IProgress<ArchiveProgress>? progress,
        CancellationToken ct)
    {
        var exe = ToolLocator.FindRar();
        if (exe is null)
        {
            throw new FileNotFoundException(
                "WinRAR console executable (Rar.exe) was not found. Please ensure WinRAR is installed or Rar.exe is placed in Tools.");
        }

        var tracker = new ProgressTracker(progress);
        var totalBytes = items.Where(i => !i.IsDirectory).Sum(i => i.Size);
        tracker.SetTotal(totalBytes, items.Count);

        var stagingDir = Path.Combine(Path.GetTempPath(), "xzip-rar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);

        var listFilePath = Path.Combine(stagingDir, "files.lst");
        var relativePaths = new List<string>();

        try
        {
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                tracker.BeginItem(item.EntryPath, item.Size);

                var targetInStaging = Path.Combine(stagingDir, item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                if (item.IsDirectory)
                {
                    Directory.CreateDirectory(targetInStaging);
                }
                else
                {
                    var parent = Path.GetDirectoryName(targetInStaging);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    if (!TryCreateHardLink(item.AbsolutePath, targetInStaging))
                    {
                        File.Copy(item.AbsolutePath, targetInStaging, overwrite: true);
                    }
                    relativePaths.Add(item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    tracker.AddBytes(item.Size);
                }
                tracker.CompleteItem();
            }

            var utf8NoBom = new UTF8Encoding(false);
            await File.WriteAllLinesAsync(listFilePath, relativePaths, utf8NoBom, ct).ConfigureAwait(false);

            // Rar compression levels: 0 (store) to 5 (maximum)
            var m = Math.Clamp((int)Math.Round(options.CompressionLevel * 5.0 / 9.0), 0, 5);
            var args = new StringBuilder();
            args.Append($"a -y -m{m} -scf ");

            if (!string.IsNullOrEmpty(options.Password))
            {
                args.Append($"-p\"{options.Password}\" ");
                if (options.UseAesEncryption)
                {
                    args.Append($"-hp\"{options.Password}\" ");
                }
            }

            var absOutput = Path.GetFullPath(outputPath);
            var parentOut = Path.GetDirectoryName(absOutput);
            if (!string.IsNullOrEmpty(parentOut)) Directory.CreateDirectory(parentOut);

            args.Append($"\"{absOutput}\" \"@{listFilePath}\"");

            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args.ToString(),
                WorkingDirectory = stagingDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = new Process { StartInfo = startInfo };
            proc.Start();

            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);

            await proc.WaitForExitAsync(ct).ConfigureAwait(false);

            if (proc.ExitCode != 0)
            {
                var err = await errTask.ConfigureAwait(false);
                var stdout = await outTask.ConfigureAwait(false);
                throw new InvalidOperationException($"Rar.exe failed with exit code {proc.ExitCode}: {err}\n{stdout}");
            }

            tracker.Finish();
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    public static async Task DeleteEntriesAsync(
        string archivePath,
        ArchiveFormat format,
        IReadOnlyList<string> entryKeys,
        CancellationToken ct)
    {
        if (entryKeys.Count == 0) return;

        if (format == ArchiveFormat.SevenZip)
        {
            var exe = ToolLocator.Find7z() ?? throw new FileNotFoundException("7z.exe not found.");
            var args = new StringBuilder();
            args.Append($"d -y \"{Path.GetFullPath(archivePath)}\" ");
            foreach (var key in entryKeys)
            {
                args.Append($"\"{key.Replace('/', '\\')}\" ");
            }

            await RunProcessAsync(exe, args.ToString(), Path.GetDirectoryName(archivePath)!, ct).ConfigureAwait(false);
            return;
        }

        if (format == ArchiveFormat.Rar)
        {
            var exe = ToolLocator.FindRar() ?? throw new FileNotFoundException("Rar.exe not found.");
            var args = new StringBuilder();
            args.Append($"d -y \"{Path.GetFullPath(archivePath)}\" ");
            foreach (var key in entryKeys)
            {
                args.Append($"\"{key.Replace('/', '\\')}\" ");
            }

            await RunProcessAsync(exe, args.ToString(), Path.GetDirectoryName(archivePath)!, ct).ConfigureAwait(false);
            return;
        }

        if (format == ArchiveFormat.Zip)
        {
            await Task.Run(() =>
            {
                using var fs = new FileStream(archivePath, FileMode.Open, FileAccess.ReadWrite);
                using var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Update);

                foreach (var key in entryKeys)
                {
                    ct.ThrowIfCancellationRequested();
                    var normalized = key.Replace('\\', '/').TrimStart('/');
                    var entry = zip.GetEntry(normalized);
                    entry?.Delete();
                }
            }, ct).ConfigureAwait(false);
        }
    }

    public static async Task AddFilesToArchiveAsync(
        string archivePath,
        ArchiveFormat format,
        IReadOnlyList<SourceItem> items,
        CancellationToken ct)
    {
        if (items.Count == 0) return;

        if (format == ArchiveFormat.SevenZip)
        {
            var exe = ToolLocator.Find7z() ?? throw new FileNotFoundException("7z.exe not found.");
            var tempDir = Path.Combine(Path.GetTempPath(), "xzip-add-7z-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var listFile = Path.Combine(tempDir, "add.lst");
                var relativePaths = new List<string>();
                foreach (var item in items)
                {
                    var target = Path.Combine(tempDir, item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    if (item.IsDirectory)
                    {
                        Directory.CreateDirectory(target);
                    }
                    else
                    {
                        var parent = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        if (!TryCreateHardLink(item.AbsolutePath, target))
                        {
                            File.Copy(item.AbsolutePath, target, true);
                        }
                        relativePaths.Add(item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    }
                }
                var utf8NoBom = new UTF8Encoding(false);
                await File.WriteAllLinesAsync(listFile, relativePaths, utf8NoBom, ct).ConfigureAwait(false);
                var args = $"a -t7z -y \"{Path.GetFullPath(archivePath)}\" \"@{listFile}\"";
                await RunProcessAsync(exe, args, tempDir, ct).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
            return;
        }

        if (format == ArchiveFormat.Rar)
        {
            var exe = ToolLocator.FindRar() ?? throw new FileNotFoundException("Rar.exe not found.");
            var tempDir = Path.Combine(Path.GetTempPath(), "xzip-add-rar-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var listFile = Path.Combine(tempDir, "add.lst");
                var relativePaths = new List<string>();
                foreach (var item in items)
                {
                    var target = Path.Combine(tempDir, item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    if (item.IsDirectory)
                    {
                        Directory.CreateDirectory(target);
                    }
                    else
                    {
                        var parent = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        if (!TryCreateHardLink(item.AbsolutePath, target))
                        {
                            File.Copy(item.AbsolutePath, target, true);
                        }
                        relativePaths.Add(item.EntryPath.Replace('/', Path.DirectorySeparatorChar));
                    }
                }
                var utf8NoBom = new UTF8Encoding(false);
                await File.WriteAllLinesAsync(listFile, relativePaths, utf8NoBom, ct).ConfigureAwait(false);
                var args = $"a -y -scf \"{Path.GetFullPath(archivePath)}\" \"@{listFile}\"";
                await RunProcessAsync(exe, args, tempDir, ct).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
            return;
        }

        if (format == ArchiveFormat.Zip)
        {
            await Task.Run(() =>
            {
                using var fs = new FileStream(archivePath, FileMode.Open, FileAccess.ReadWrite);
                using var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Update);

                foreach (var item in items)
                {
                    ct.ThrowIfCancellationRequested();
                    var entryKey = item.EntryPath.Replace('\\', '/').TrimStart('/');
                    if (item.IsDirectory)
                    {
                        if (!entryKey.EndsWith('/')) entryKey += "/";
                        zip.CreateEntry(entryKey);
                    }
                    else
                    {
                        var existing = zip.GetEntry(entryKey);
                        existing?.Delete();
                        var entry = zip.CreateEntry(entryKey);
                        using var src = File.OpenRead(item.AbsolutePath);
                        using var dst = entry.Open();
                        src.CopyTo(dst);
                    }
                }
            }, ct).ConfigureAwait(false);
        }
    }

    private static async Task RunProcessAsync(string exe, string args, string workingDir, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            Arguments = args,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        await proc.WaitForExitAsync(ct).ConfigureAwait(false);

        if (proc.ExitCode != 0)
        {
            var err = await errTask.ConfigureAwait(false);
            var stdout = await outTask.ConfigureAwait(false);
            throw new InvalidOperationException($"Command failed ({proc.ExitCode}): {err}\n{stdout}");
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    private static bool TryCreateHardLink(string sourceFile, string linkFile)
    {
        try
        {
            return CreateHardLink(linkFile, sourceFile, IntPtr.Zero);
        }
        catch
        {
            return false;
        }
    }
}
