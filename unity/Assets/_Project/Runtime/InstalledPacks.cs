using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Content;

namespace Hxls.Packs
{
    // One immutable startup snapshot for the map library, editor and battles.
    internal sealed class InstalledPacks
    {
        public UnitCatalog Catalog { get; }
        public PackReference Bundled { get; }
        public IReadOnlyList<PackReadIssue> Issues { get; }

        public InstalledPacks(string folder, string bundledJson = null)
        {
            var scan = PackFiles.Read(folder);
            PackText release = null;
            if (bundledJson != null)
            {
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(bundledJson)))
                    .Replace("-", "").ToLowerInvariant();
                release = new PackText("bundled", bundledJson, hash);
            }
            Catalog = UnitCatalog.Load(scan.Files.Select(f => new PackText(f.Label, f.Json, f.Sha256)), release,
                out var invalid);
            if (release != null) Bundled = Catalog.Packages.Single(p => p.Sha256 == release.Sha256);
            Issues = scan.Issues.Concat(invalid.Select(p =>
                    new PackReadIssue(p.Label, p.Code, p.Message, p.FieldPath)))
                .OrderBy(p => p.Label, StringComparer.Ordinal).ToList().AsReadOnly();
        }
    }
}
