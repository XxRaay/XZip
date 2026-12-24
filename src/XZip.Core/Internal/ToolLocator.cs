using System.Diagnostics;

namespace XZip.Core.Internal;

internal static class ToolLocator
{
    private static string? _cached7z;
    private static string? _cachedRar;

    public static string? Find7z()
    {
        if (_cached7z is not null && File.Exists(_cached7z)) return _cached7z;

        var candidates = new List<string>();

        // 1. App base and subdirectories
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDir))
        {
            candidates.Add(Path.Combine(baseDir, "Tools", "7z.exe"));
            candidates.Add(Path.Combine(baseDir, "7z.exe"));
        }

        var asmDir = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(asmDir) && !string.Equals(asmDir, baseDir, StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(Path.Combine(asmDir, "Tools", "7z.exe"));
            candidates.Add(Path.Combine(asmDir, "7z.exe"));
        }

        // 2. Program Files
        candidates.Add(@"C:\Program Files\7-Zip\7z.exe");
        candidates.Add(@"C:\Program Files (x86)\7-Zip\7z.exe");

        // 3. Local AppData
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "Programs", "7-Zip", "7z.exe"));
        }

        // 4. PATH
        var fromPath = FindInPath("7z.exe");
        if (fromPath is not null) candidates.Add(fromPath);

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                _cached7z = Path.GetFullPath(path);
                return _cached7z;
            }
        }

        return null;
    }

    public static string? FindRar()
    {
        if (_cachedRar is not null && File.Exists(_cachedRar)) return _cachedRar;

        var candidates = new List<string>();

        // 1. App base and subdirectories
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        if (!string.IsNullOrEmpty(baseDir))
        {
            candidates.Add(Path.Combine(baseDir, "Tools", "Rar.exe"));
            candidates.Add(Path.Combine(baseDir, "Rar.exe"));
        }

        var asmDir = AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(asmDir) && !string.Equals(asmDir, baseDir, StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(Path.Combine(asmDir, "Tools", "Rar.exe"));
            candidates.Add(Path.Combine(asmDir, "Rar.exe"));
        }

        // 2. Program Files
        candidates.Add(@"C:\Program Files\WinRAR\Rar.exe");
        candidates.Add(@"C:\Program Files (x86)\WinRAR\Rar.exe");

        // 3. PATH
        var fromPath = FindInPath("Rar.exe") ?? FindInPath("rar.exe");
        if (fromPath is not null) candidates.Add(fromPath);

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                _cachedRar = Path.GetFullPath(path);
                return _cachedRar;
            }
        }

        return null;
    }

    private static string? FindInPath(string filename)
    {
        try
        {
            var envPath = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(envPath)) return null;

            foreach (var segment in envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var combined = Path.Combine(segment.Trim(), filename);
                if (File.Exists(combined)) return Path.GetFullPath(combined);
            }
        }
        catch
        {
            // best effort
        }
        return null;
    }
}
