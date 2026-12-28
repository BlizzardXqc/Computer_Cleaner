using System;
using System.IO;
using WindowsOptimizer.Core;

namespace WindowsOptimizer.Tests;

public class QuarantineManagerTests
{
    [Fact]
    public void QuarantineThenUndo_RestoresOriginalFile()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "WindowsOptimizerTests-" + Guid.NewGuid().ToString("N"));
        var sourceDirectory = Path.Combine(sandbox, "source");
        var appDirectory = Path.Combine(sandbox, "app");
        Directory.CreateDirectory(sourceDirectory);
        var sourcePath = Path.Combine(sourceDirectory, "old-temp.txt");
        File.WriteAllText(sourcePath, "test content");

        try
        {
            var manager = new QuarantineManager(appDirectory);
            var result = manager.Quarantine(new[]
            {
                new CleanupCandidate
                {
                    SourcePath = sourcePath,
                    LengthBytes = 12,
                    LastWriteTimeUtc = DateTime.UtcNow
                }
            });

            Assert.Equal(1, result.MovedFiles);
            Assert.False(File.Exists(sourcePath));

            var restored = manager.Undo();

            Assert.Equal(1, restored);
            Assert.True(File.Exists(sourcePath));
            Assert.Equal("test content", File.ReadAllText(sourcePath));
        }
        finally
        {
            if (Directory.Exists(sandbox))
                Directory.Delete(sandbox, true);
        }
    }

    [Fact]
    public void QuarantineMissingFile_DoesNotReportMovedFile()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "WindowsOptimizerTests-" + Guid.NewGuid().ToString("N"));
        var manager = new QuarantineManager(sandbox);

        try
        {
            var result = manager.Quarantine(new[]
            {
                new CleanupCandidate
                {
                    SourcePath = Path.Combine(sandbox, "missing.txt"),
                    LengthBytes = 100
                }
            });

            Assert.Equal(0, result.MovedFiles);
            Assert.Equal(0, result.MovedBytes);
        }
        finally
        {
            if (Directory.Exists(sandbox))
                Directory.Delete(sandbox, true);
        }
    }
}
