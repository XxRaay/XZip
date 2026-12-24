namespace XZip.App.Services;

/// <summary>
/// Service managing temporary directories and files for XZip,
/// preventing disk clutter from extracted items and drag operations.
/// </summary>
public interface ITempFileService
{
    /// <summary>
    /// Creates a dedicated temporary directory with a unique prefix.
    /// </summary>
    string CreateTempFolder(string prefix);

    /// <summary>
    /// Asynchronously sweeps and cleans up temporary directories older than the specified duration,
    /// as well as obsolete folders left from previous runs.
    /// </summary>
    Task CleanUpTempFilesAsync(TimeSpan olderThan);

    /// <summary>
    /// Safely attempts to delete a temporary directory without throwing if locked.
    /// </summary>
    void TryDeleteDirectory(string directoryPath);
}
