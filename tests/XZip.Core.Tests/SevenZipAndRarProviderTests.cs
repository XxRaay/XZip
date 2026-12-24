using FluentAssertions;
using XZip.Core;
using XZip.Core.Abstractions;
using XZip.Core.Tests.Helpers;

namespace XZip.Core.Tests;

public class SevenZipAndRarProviderTests
{
    [Fact]
    public async Task SevenZip_CreateAndExtract_RoundTrip()
    {
        using var tmp = new TempDir("7z-rt");
        var sourceDir = Path.Combine(tmp.Path, "src");
        Directory.CreateDirectory(sourceDir);

        var file1 = Path.Combine(sourceDir, "test.txt");
        await File.WriteAllTextAsync(file1, "7-Zip archive test content");

        var archivePath = Path.Combine(tmp.Path, "out.7z");
        var service = ArchiveServiceFactory.CreateDefault();

        await service.CreateFromDirectoryAsync(sourceDir, archivePath,
            new CreateOptions { Format = ArchiveFormat.SevenZip, CompressionLevel = 5 });

        File.Exists(archivePath).Should().BeTrue();
        new FileInfo(archivePath).Length.Should().BeGreaterThan(0);

        var extractDir = Path.Combine(tmp.Path, "extracted");
        await service.ExtractAllAsync(archivePath, extractDir);

        var extractedFile = Path.Combine(extractDir, "test.txt");
        File.Exists(extractedFile).Should().BeTrue();
        (await File.ReadAllTextAsync(extractedFile)).Should().Be("7-Zip archive test content");
    }

    [Fact]
    public async Task Rar_CreateAndExtract_RoundTrip()
    {
        using var tmp = new TempDir("rar-rt");
        var sourceDir = Path.Combine(tmp.Path, "src");
        Directory.CreateDirectory(sourceDir);

        var file1 = Path.Combine(sourceDir, "document.txt");
        await File.WriteAllTextAsync(file1, "WinRAR archive test content from XZip");

        var archivePath = Path.Combine(tmp.Path, "out.rar");
        var service = ArchiveServiceFactory.CreateDefault();

        await service.CreateFromDirectoryAsync(sourceDir, archivePath,
            new CreateOptions { Format = ArchiveFormat.Rar, CompressionLevel = 3 });

        File.Exists(archivePath).Should().BeTrue();
        new FileInfo(archivePath).Length.Should().BeGreaterThan(0);

        var extractDir = Path.Combine(tmp.Path, "extracted");
        await service.ExtractAllAsync(archivePath, extractDir);

        var extractedFile = Path.Combine(extractDir, "document.txt");
        File.Exists(extractedFile).Should().BeTrue();
        (await File.ReadAllTextAsync(extractedFile)).Should().Be("WinRAR archive test content from XZip");
    }

    [Fact]
    public async Task TestArchive_IntegrityCheck_Succeeds()
    {
        using var tmp = new TempDir("test-check");
        var sourceDir = Path.Combine(tmp.Path, "src");
        Directory.CreateDirectory(sourceDir);

        await File.WriteAllTextAsync(Path.Combine(sourceDir, "a.txt"), "AAA");
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "b.txt"), "BBB");

        var archivePath = Path.Combine(tmp.Path, "check.zip");
        var service = ArchiveServiceFactory.CreateDefault();

        await service.CreateFromDirectoryAsync(sourceDir, archivePath);

        await using var handle = await service.OpenAsync(archivePath);
        var testResult = await service.TestArchiveAsync(handle);

        testResult.Success.Should().BeTrue();
        testResult.TotalEntries.Should().Be(2);
        testResult.Errors.Should().BeEmpty();
    }
}
