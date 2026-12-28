using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace WindowsOptimizer.Core
{
    public sealed class QuarantineManager
    {
        private readonly string _quarantineRoot;
        private readonly string _manifestPath;

        public QuarantineManager(string applicationDataDirectory)
        {
            _quarantineRoot = Path.Combine(applicationDataDirectory, "Quarantine");
            _manifestPath = Path.Combine(applicationDataDirectory, "undo.xml");
            Directory.CreateDirectory(applicationDataDirectory);
        }

        public CleanupResult Quarantine(IEnumerable<CleanupCandidate> candidates)
        {
            var batchId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            var batchRoot = Path.Combine(_quarantineRoot, batchId);
            Directory.CreateDirectory(batchRoot);
            var entries = new List<QuarantineEntry>();
            var result = new CleanupResult();

            foreach (var candidate in candidates)
            {
                try
                {
                    if (!File.Exists(candidate.SourcePath))
                        continue;

                    var relative = Path.GetFileName(candidate.SourcePath);
                    var destination = Path.Combine(batchRoot, relative);
                    if (File.Exists(destination))
                    {
                        destination = Path.Combine(
                            batchRoot,
                            Path.GetFileNameWithoutExtension(relative) + "-" + Guid.NewGuid().ToString("N") + Path.GetExtension(relative));
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? batchRoot);
                    File.Move(candidate.SourcePath, destination);
                    entries.Add(new QuarantineEntry
                    {
                        OriginalPath = candidate.SourcePath,
                        QuarantinePath = destination
                    });
                    result.MovedFiles++;
                    result.MovedBytes += candidate.LengthBytes;
                }
                catch (Exception ex)
                {
                    result.Errors.Add(candidate.SourcePath + ": " + ex.Message);
                }
            }

            AppendManifest(entries);
            return result;
        }

        public int Undo()
        {
            var entries = ReadManifest();
            var restored = 0;
            foreach (var entry in entries.AsEnumerable().Reverse())
            {
                try
                {
                    if (!File.Exists(entry.QuarantinePath))
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(entry.OriginalPath) ?? "");
                    if (File.Exists(entry.OriginalPath))
                        continue;
                    File.Move(entry.QuarantinePath, entry.OriginalPath);
                    restored++;
                }
                catch
                {
                    // Leave the remaining entries in place for a later retry.
                }
            }

            if (restored == entries.Count)
                RemoveManifest();
            return restored;
        }

        private void AppendManifest(IEnumerable<QuarantineEntry> entries)
        {
            var entryList = entries.ToList();
            if (entryList.Count == 0)
                return;

            var document = File.Exists(_manifestPath)
                ? XDocument.Load(_manifestPath)
                : new XDocument(new XElement("entries"));
            var root = document.Root ?? new XElement("entries");
            foreach (var entry in entryList)
            {
                root.Add(new XElement("entry",
                    new XElement("original", entry.OriginalPath),
                    new XElement("quarantine", entry.QuarantinePath)));
            }
            document.Save(_manifestPath);
        }

        private List<QuarantineEntry> ReadManifest()
        {
            var result = new List<QuarantineEntry>();
            if (!File.Exists(_manifestPath))
                return result;
            foreach (var entry in XDocument.Load(_manifestPath).Descendants("entry"))
            {
                result.Add(new QuarantineEntry
                {
                    OriginalPath = entry.Element("original")?.Value ?? "",
                    QuarantinePath = entry.Element("quarantine")?.Value ?? ""
                });
            }
            return result;
        }

        private void RemoveManifest()
        {
            if (File.Exists(_manifestPath))
                File.Delete(_manifestPath);
        }
    }
}
