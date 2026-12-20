using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;

namespace Hxls.Player
{
    // Display snapshots only. Editing and saving always go through DraftLibrary.
    public sealed class CatalogCache
    {
        private const int MaxFiles = 512, MaxChars = 4 * 1024 * 1024;
        private readonly Dictionary<string, DraftFile> files = new Dictionary<string, DraftFile>(StringComparer.Ordinal);
        private int chars;

        public void Retain(string[] names)
        {
            if (files.Count == 0) return;
            var live = new HashSet<string>(names, StringComparer.Ordinal);
            foreach (var name in files.Keys.Where(k => !live.Contains(k)).ToArray()) Forget(name);
        }

        private void Forget(string name)
        {
            if (!files.TryGetValue(name, out var file)) return;
            files.Remove(name);
            chars -= file.Source.Length;
        }

        public bool TryRead(DraftLibrary library, string name, out DraftFile file, out DraftProblem problem)
        {
            // Recheck path safety, size and actual text even when size and mtime match.
            string source = library.ReadSource(name);
            problem = null;
            if (files.TryGetValue(name, out file) && file.Source == source &&
                ReferenceEquals(file.Draft.Catalog, library.Packs.Catalog)) return true;
            Forget(name);
            if (!library.TryParse(name, source, out file, out problem, previewOnly: true)) return false;
            // Keep the first pages hot even if a sequential scan exceeds the budget.
            if (files.Count < MaxFiles && chars + source.Length <= MaxChars)
            {
                files.Add(name, file);
                chars += source.Length;
            }
            return true;
        }
    }
}
