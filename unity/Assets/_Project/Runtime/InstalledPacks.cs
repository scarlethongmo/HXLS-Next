using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;

namespace Hxls.Packs
{
    // One immutable startup snapshot for the map library, editor and battles.
    internal sealed class InstalledPacks
    {
        public UnitCatalog Catalog { get; }
        public IReadOnlyList<PackReadIssue> Issues { get; }

        public InstalledPacks(string folder)
        {
            var scan = PackFiles.Read(folder);
            Catalog = UnitCatalog.Load(scan.Files.Select(f => new PackText(f.Label, f.Json, f.Sha256)),
                out var invalid);
            Issues = scan.Issues.Concat(invalid.Select(p =>
                    new PackReadIssue(p.Label, p.Code, p.Message, p.FieldPath)))
                .OrderBy(p => p.Label, StringComparer.Ordinal).ToList().AsReadOnly();
        }
    }
}
