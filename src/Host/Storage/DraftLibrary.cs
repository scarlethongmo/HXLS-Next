using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Packs;

namespace Hxls.Player
{
    // A handle to a specific revision, not just a path supplied by the UI.
    public sealed class DraftFile
    {
        public readonly string Name, Source;
        public readonly StageDraft Draft;
        public readonly bool LegacySites;
        // Previews cannot authorize a write. Opened revisions belong to their original directory.
        internal readonly string RevisionFolder;
        public bool Owned => DraftLibrary.FileName(Draft.Id) == Name;

        internal DraftFile(string name, string source, StageDraft draft, string revisionFolder, bool legacySites = false)
        {
            Name = name;
            Source = source;
            Draft = draft;
            LegacySites = legacySites;
            RevisionFolder = revisionFolder;
        }
    }

    public sealed class DraftConflictException : IOException { }

    public sealed class DraftLibrary
    {
        private readonly string installRoot;
        public string Folder { get; }
        public string PackFolder { get; }
        public InstalledPacks Packs { get; }

        public DraftLibrary(string userData, string installation, string bundledPack = null)
        {
            Folder = Path.GetFullPath(Path.Combine(userData, "Drafts"));
            PackFolder = Path.GetFullPath(Path.Combine(userData, "Packs"));
            Packs = new InstalledPacks(PackFolder, bundledPack);
            installRoot = Path.GetFullPath(installation).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }

        public static string NewId() => "local:map-" + Guid.NewGuid().ToString("N");

        public static string FileName(string id)
        {
            const string prefix = "local:map-";
            return id.StartsWith(prefix, StringComparison.Ordinal) &&
                   Guid.TryParseExact(id.Substring(prefix.Length), "N", out var key)
                ? "map-" + key.ToString("N") + ".json" : null;
        }

        public void EnsureFolder() => EnsureStorage(Folder);
        public void EnsurePackFolder() => EnsureStorage(PackFolder);

        private void EnsureStorage(string path)
        {
            if ((path + Path.DirectorySeparatorChar).StartsWith(installRoot, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("User content cannot be stored in the installation.");
            var directory = new DirectoryInfo(path);
            for (var item = directory; item != null; item = item.Parent)
                if (item.Exists && (item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException("Linked paths are not supported.");
            directory.Create();
        }

        public IEnumerable<FileInfo> Files()
        {
            EnsureFolder();
            return new DirectoryInfo(Folder).EnumerateFiles("*.json")
                .Where(f => f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc);
        }

        public DraftFile Read(string name) =>
            TryRead(name, out var file, out _) ? file : throw new InvalidDataException("Invalid draft.");

        // The catalog can compare a fresh revision before deciding whether to parse it again.
        internal string ReadSource(string name)
        {
            if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid draft filename.");
            EnsureFolder();
            var path = Path.Combine(Folder, name);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked drafts are not supported.");
            return DraftText.Read(path);
        }

        // Keep I/O failures separate from content problems. Only a parsed draft gets a revision handle.
        public bool TryRead(string name, out DraftFile file, out DraftProblem problem)
        {
            file = null;
            problem = null;
            return TryParse(name, ReadSource(name), out file, out problem);
        }

        internal bool TryParse(string name, string source, out DraftFile file, out DraftProblem problem,
            bool previewOnly = false)
        {
            file = null;
            if (!StageDraft.TryParse(source, Packs.Catalog, out var draft, out int version, out problem)) return false;
            file = new DraftFile(name, source, draft, previewOnly ? null : Folder, version == 2);
            return true;
        }

        public DraftFile Save(StageDraft draft, DraftFile previous)
        {
            if (previous != null && previous.RevisionFolder != Folder)
                throw new InvalidDataException("Open the draft in this directory before saving over it.");
            string name = FileName(draft.Id);
            if (name == null || (previous != null && (!previous.Owned || previous.Name != name)))
                throw new InvalidDataException("Use a new local id for imported content.");
            EnsureFolder();
            var target = Path.Combine(Folder, name);
            var temp = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
            string json = draft.ToJson() + "\n";
            byte[] bytes = DraftText.Encode(json);
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush(true);
                }
                if (previous == null)
                {
                    if (File.Exists(target)) throw new DraftConflictException();
                    File.Move(temp, target);
                }
                else
                {
                    if (!File.Exists(target) || Read(name).Source != previous.Source)
                        throw new DraftConflictException();
                    // Keep the original bytes (including old tuning) on the first v2 save.
                    string backup = previous.LegacySites ? target + "." + Guid.NewGuid().ToString("N") + ".v2.bak" : null;
                    File.Replace(temp, target, backup);
                }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            return new DraftFile(name, json, draft, Folder);
        }
    }
}
