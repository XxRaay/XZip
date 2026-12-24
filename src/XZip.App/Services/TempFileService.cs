using System.Diagnostics;

namespace XZip.App.Services;

/// <summary>
/// Manages temporary folders for XZip, preventing disk clutter and avoiding
/// "disk full" issues when the system C: drive has low free space.
/// </summary>
public sealed class TempFileService : ITempFileService
{
    private static string GetSafeTempRoot()
    {
        try
        {
            var defaultTemp = Path.GetTempPath();
            var driveRoot = Path.GetPathRoot(defaultTemp) ?? "C:\\";
            var drive = new DriveInfo(driveRoot);

            // If drive C: has less than 150 MB free, fall back to a disk with plenty of space
            if (drive.AvailableFreeSpace < 150 * 1024 * 1024)
            {
                var fallbackDrive = DriveInfo.GetDrives()
                    .Where(d => d.IsReady && d.DriveType == DriveType.Fixed && !string.Equals(d.Name, drive.Name, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => d.AvailableFreeSpace)
                    .FirstOrDefault();

                if (fallbackDrive is not null && fallbackDrive.AvailableFreeSpace > 500 * 1024 * 1024)
                {
                    var fallbackPath = Path.Combine(fallbackDrive.RootDirectory.FullName, ".xzip_temp");
                    Directory.CreateDirectory(fallbackPath);
                    return fallbackPath;
                }
            }

            var stdPath = Path.Combine(defaultTemp, "XZip");
            Directory.CreateDirectory(stdPath);
            return stdPath;
        }
        catch
        {
            var fallback = Path.Combine(Path.GetTempPath(), "XZip");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public string CreateTempFolder(string prefix)
    {
        var root = GetSafeTempRoot();
        var folder = Path.Combine(root, $"{prefix}-{Guid.NewGuid():N}"[..18]);
        Directory.CreateDirectory(folder);
        return folder;
    }

    public Task CleanUpTempFilesAsync(TimeSpan olderThan)
    {
        return Task.Run(() =>
        {
            try
            {
                var threshold = DateTime.UtcNow - olderThan;

                // 1. Clean default %TEMP%\XZip
                var defaultRoot = Path.Combine(Path.GetTempPath(), "XZip");
                SweepDirectory(defaultRoot, threshold);

                // 2. Clean fallback drives (.xzip_temp)
                foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
                {
                    var altPath = Path.Combine(d.RootDirectory.FullName, ".xzip_temp");
                    SweepDirectory(altPath, threshold);
                }

                // 3. Clean any orphaned staging folders from interrupted operations
                var tempRoot = Path.GetTempPath();
                if (Directory.Exists(tempRoot))
                {
                    var stagingDirs = Directory.GetDirectories(tempRoot, "xzip-*");
                    foreach (var sDir in stagingDirs)
                    {
                        TryDeleteIfOlder(sDir, threshold);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TempFileService] Cleanup encountered error: {ex.Message}");
            }
        });
    }

    private static void SweepDirectory(string dirPath, DateTime threshold)
    {
        try
        {
            if (!Directory.Exists(dirPath)) return;
            var subDirs = Directory.GetDirectories(dirPath);
            foreach (var dir in subDirs)
            {
                TryDeleteIfOlder(dir, threshold);
            }
        }
        catch
        {
            // Directory might be in use
        }
    }

    private static void TryDeleteIfOlder(string dirPath, DateTime threshold)
    {
        try
        {
            var dirInfo = new DirectoryInfo(dirPath);
            if (dirInfo.LastWriteTimeUtc < threshold || dirInfo.CreationTimeUtc < threshold)
            {
                dirInfo.Delete(recursive: true);
            }
        }
        catch
        {
            // Directory or file is currently open/locked in another process (e.g. editor); skip safely.
        }
    }

    public void TryDeleteDirectory(string directoryPath)
    {
        try
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }
        }
        catch
        {
            // Locked by external viewer; will be swept on next cleanup run.
        }
    }
}
