// SPDX-License-Identifier: MPL-2.0
using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenNotch.Core;
using OpenNotch.FileShelf;
using OpenNotch.PluginSdk;
using Xunit;

namespace OpenNotch.UnitTests;

public sealed class FileShelfSecurityTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "OpenNotch_ShelfTests_" + Guid.NewGuid().ToString("N"));

    public FileShelfSecurityTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    private FileShelfService CreateService()
    {
        var settingsStore = Substitute.For<ISettingsStore>();
        settingsStore.SettingsDirectory.Returns(_tempRoot);
        settingsStore.Current.Returns(new AppSettings());

        var sys = Substitute.For<ISystemIntegrationProvider>();
        sys.ExtractShellThumbnailAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<RawImageBuffer?>(null));

        return new FileShelfService(settingsStore, NullLogger<FileShelfService>.Instance, sys);
    }

    [Theory]
    [InlineData(@"\\attacker-server\share\secret.txt")]
    [InlineData(@"//attacker-server/share/secret.txt")]
    [InlineData(@"\\?\UNC\attacker\share\file.txt")]
    [InlineData(@"C:\Users\..\Windows\System32\cmd.exe")]
    [InlineData(@"relative\path\file.txt")]
    public void ValidateSafePath_RejectsUncAndTraversalAndRelative_V08(string maliciousPath)
    {
        var svc = CreateService();
        bool valid = svc.ValidateSafePath(maliciousPath, out string? reason);
        Assert.False(valid);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public async Task RemoveAndClear_NeverDeletesUsersOriginalFile()
    {
        string userFile = Path.Combine(_tempRoot, "important_user_doc.txt");
        await File.WriteAllTextAsync(userFile, "do not delete");

        await using var svc = CreateService();
        var added = await svc.AddPathsAsync([userFile], ShelfStorageMode.ReferenceOnly);
        Assert.Single(added);

        await svc.RemoveAsync(added[0].Id);
        Assert.Empty(svc.Items);
        Assert.True(File.Exists(userFile));

        // Even in TempCopy mode, original file stays intact while temp copy is cleaned up
        var copied = await svc.AddPathsAsync([userFile], ShelfStorageMode.TempCopy);
        Assert.Single(copied);
        Assert.NotEqual(userFile, copied[0].FilePath);
        Assert.True(File.Exists(copied[0].FilePath));

        string tempCopyPath = copied[0].FilePath;
        await svc.ClearAllAsync();
        Assert.True(File.Exists(userFile));
        Assert.False(File.Exists(tempCopyPath));
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }
}
