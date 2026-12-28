using System;
using System.Collections.Generic;

namespace WindowsOptimizer.Core
{
    public sealed class DriveSnapshot
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
        public string Format { get; set; } = "";
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
    }

    public sealed class SystemSnapshot
    {
        public string OperatingSystem { get; set; } = "";
        public string MachineName { get; set; } = "";
        public string Processor { get; set; } = "";
        public int LogicalProcessors { get; set; }
        public long TotalMemoryBytes { get; set; }
        public List<DriveSnapshot> Drives { get; set; } = new List<DriveSnapshot>();
    }

    public sealed class CleanupCandidate
    {
        public string SourcePath { get; set; } = "";
        public long LengthBytes { get; set; }
        public DateTime LastWriteTimeUtc { get; set; }
        public bool IsSelected { get; set; }
    }

    public sealed class CleanupResult
    {
        public int MovedFiles { get; set; }
        public long MovedBytes { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    public sealed class QuarantineEntry
    {
        public string OriginalPath { get; set; } = "";
        public string QuarantinePath { get; set; } = "";
    }
}
