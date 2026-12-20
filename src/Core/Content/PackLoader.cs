using System;
using System.Collections.Generic;
using System.Linq;

namespace Hxls.Content
{
    internal static class PackLoader
    {
        private const int MaxPacks = 16;

        public static IReadOnlyList<PackDefinition> Resolve(IEnumerable<PackText> sources, PackText bundled,
            out IReadOnlyList<PackIssue> issues)
        {
            PackDefinition release = null;
            if (bundled != null)
            {
                try
                {
                    var root = PackJson.Read(bundled.Json, out var bytes);
                    release = new PackDefinition(bundled, root, PackDefinition.PackageId(root), bytes);
                    if (release.Dependencies.Count != 0)
                        throw new ArgumentException("The bundled package must be self-contained.", nameof(bundled));
                }
                catch (PackError error)
                {
                    throw new ArgumentException($"Invalid bundled package at {error.FieldPath}.", nameof(bundled), error);
                }
            }
            var files = sources.Take(MaxPacks + 1).ToArray();
            if (files.Length > MaxPacks)
            {
                issues = Array.AsReadOnly(new[]
                {
                    new PackIssue("", "PackLimit", "$", $"At most {MaxPacks} packages are allowed.")
                });
                return release == null ? Array.Empty<PackDefinition>() : new[] { release };
            }

            var problems = new List<PackIssue>();
            var claims = new List<(string Id, string Label)>();
            var candidates = new List<PackDefinition>();
            if (release != null) candidates.Add(release);
            foreach (var source in files)
            {
                try
                {
                    var root = PackJson.Read(source?.Json, out var bytes);
                    string id = PackDefinition.PackageId(root);
                    if (release?.Reference.Id == id)
                    {
                        var copy = new PackDefinition(source, root, id, bytes);
                        if (copy.Reference.Sha256 != release.Reference.Sha256)
                            problems.Add(new PackIssue(source.Label, "BundledPackageConflict", "id",
                                $"The client already includes {id}. This copy has different content."));
                        continue;
                    }
                    // A second provider cannot win a name by failing a later check.
                    claims.Add((id, source.Label));
                    candidates.Add(new PackDefinition(source, root, id, bytes));
                }
                catch (PackError error)
                {
                    problems.Add(new PackIssue(source?.Label ?? "", error.Code, error.FieldPath, error.Message));
                }
            }

            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in claims.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
            {
                duplicates.Add(group.Key);
                foreach (var claim in group)
                    problems.Add(new PackIssue(claim.Label, "DuplicatePackage", "id",
                        $"Multiple providers of {claim.Id}."));
            }

            var providers = candidates.Where(p => !duplicates.Contains(p.Reference.Id))
                .ToDictionary(p => p.Reference.Id, StringComparer.Ordinal);
            var results = new Dictionary<string, bool>(StringComparer.Ordinal);
            var visiting = new HashSet<string>(StringComparer.Ordinal);

            bool Accept(PackDefinition pack)
            {
                string id = pack.Reference.Id;
                if (results.TryGetValue(id, out bool cached)) return cached;
                visiting.Add(id);
                bool valid = true;
                for (int i = 0; i < pack.Dependencies.Count; i++)
                {
                    var dependency = pack.Dependencies[i];
                    string target = dependency.Id;
                    void Reject(string code, string field, string message)
                    {
                        valid = false;
                        problems.Add(new PackIssue(pack.Label, code, $"dependencies[{i}].{field}", message));
                    }

                    if (!providers.TryGetValue(target, out var provider))
                    {
                        if (claims.Any(c => c.Id == target))
                            Reject("InvalidDependency", "id", $"Invalid package {target}.");
                        else Reject("MissingDependency", "id", $"Missing package {target}.");
                        continue;
                    }
                    // Traverse even on mismatched digests so cycles are diagnosed independently.
                    if (dependency.Version != provider.Reference.Version)
                        Reject("DependencyVersionMismatch", "version", $"Expected {target} version {dependency.Version}.");
                    if (dependency.Sha256 != provider.Reference.Sha256)
                        Reject("DependencyDigestMismatch", "sha256", $"Unexpected digest for {target}.");
                    if (visiting.Contains(target))
                        Reject("DependencyCycle", "id", $"Dependency cycle through {target}.");
                    else if (!Accept(provider))
                        Reject("InvalidDependency", "id", $"Invalid package {target}.");
                }
                visiting.Remove(id);
                return results[id] = valid;
            }

            var accepted = providers.Values.OrderBy(p => p.Reference.Id, StringComparer.Ordinal)
                .Where(Accept).ToArray();
            issues = problems.OrderBy(p => p.Label, StringComparer.Ordinal)
                .ThenBy(p => p.FieldPath, StringComparer.Ordinal).ThenBy(p => p.Code, StringComparer.Ordinal)
                .ThenBy(p => p.Message, StringComparer.Ordinal).ToList().AsReadOnly();
            return accepted;
        }
    }
}
