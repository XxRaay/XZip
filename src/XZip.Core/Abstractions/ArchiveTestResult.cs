namespace XZip.Core.Abstractions;

public sealed class ArchiveTestResult
{
    public bool Success => Errors.Count == 0;
    public int TotalEntries { get; init; }
    public long TotalBytes { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
}
