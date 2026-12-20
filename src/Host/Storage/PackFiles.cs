using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace Hxls.Packs
{
    public sealed class PackFile
    {
        public string Label { get; }
        public string Json { get; }
        public string Sha256 { get; }

        internal PackFile(string label, string json, string sha256)
        {
            Label = label;
            Json = json;
            Sha256 = sha256;
        }
    }

    public sealed class PackReadIssue
    {
        public string Label { get; }
        public string Code { get; }
        public string Message { get; }
        public string FieldPath { get; }

        internal PackReadIssue(string label, string code, string message, string fieldPath = "")
        {
            Label = label;
            Code = code;
            Message = message;
            FieldPath = fieldPath;
        }
    }

    public sealed class PackScan
    {
        public IReadOnlyList<PackFile> Files { get; }
        public IReadOnlyList<PackReadIssue> Issues { get; }

        internal PackScan(List<PackFile> files, List<PackReadIssue> issues)
        {
            Files = files.AsReadOnly();
            Issues = issues.AsReadOnly();
        }
    }

    // Both hosts verify the original bytes. JSON and dependency checks belong to Content.
    public static class PackFiles
    {
        private const int MaxFolders = 16;
        private const int MaxBytes = 65536;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static PackScan Read(string root)
        {
            var files = new List<PackFile>();
            var issues = new List<PackReadIssue>();
            PackScan Fail(string code, string message)
            {
                issues.Add(new PackReadIssue("", code, message));
                return new PackScan(files, issues);
            }

            if (string.IsNullOrEmpty(root)) return new PackScan(files, issues);
            var folders = new List<FileSystemInfo>();
            try
            {
                var directory = new DirectoryInfo(root);
                // Check ancestors from the volume down before looking inside any directory.
                var ancestors = new Stack<DirectoryInfo>();
                for (var item = directory; item != null; item = item.Parent) ancestors.Push(item);
                foreach (var item in ancestors)
                {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(item.FullName); }
                    catch (FileNotFoundException) { return new PackScan(files, issues); }
                    catch (DirectoryNotFoundException) { return new PackScan(files, issues); }
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        return Fail("link", "Linked pack roots are not supported.");
                    if ((attributes & FileAttributes.Directory) == 0)
                        return Fail("root", "The pack root must be a directory.");
                }

                // Do not open a single package before the whole batch fits the limit.
                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    if (entry.Name.StartsWith(".", StringComparison.Ordinal)) continue;
                    if ((entry.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0) continue;
                    if (folders.Count == MaxFolders)
                        return Fail("limit", "More than 16 pack directories. No external packs loaded.");
                    folders.Add(entry);
                }
            }
            catch (Exception error) when (IsReadError(error))
            {
                return Fail("read", "Cannot read the pack root.");
            }

            folders.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
            foreach (var folder in folders)
            {
                try
                {
                    var issue = ReadFolder(folder, files);
                    if (issue != null) issues.Add(issue);
                }
                catch (Exception error) when (IsReadError(error))
                {
                    issues.Add(new PackReadIssue(folder.Name, "read", "Cannot read the pack directory or files."));
                }
            }
            return new PackScan(files, issues);
        }

        private static bool IsReadError(Exception error) => error is IOException ||
            error is UnauthorizedAccessException || error is SecurityException ||
            error is ArgumentException || error is NotSupportedException;

        private static PackReadIssue ReadFolder(FileSystemInfo folder, List<PackFile> files)
        {
            PackReadIssue Issue(string code, string message) => new PackReadIssue(folder.Name, code, message);
            PackReadIssue Layout() => Issue("layout", "Expected only two regular files, pack.json and pack.sha256.");
            if ((File.GetAttributes(folder.FullName) & FileAttributes.ReparsePoint) != 0)
                return Issue("link", "Linked pack directories are not supported.");

            string jsonPath = null, hashPath = null;
            foreach (var entry in new DirectoryInfo(folder.FullName).EnumerateFileSystemInfos())
            {
                if (entry.Name == "pack.json" && jsonPath == null) jsonPath = entry.FullName;
                else if (entry.Name == "pack.sha256" && hashPath == null) hashPath = entry.FullName;
                else return Layout();
            }
            if (jsonPath == null || hashPath == null) return Layout();
            var attributes = File.GetAttributes(jsonPath) | File.GetAttributes(hashPath);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                return Issue("link", "Linked pack files are not supported.");
            if ((attributes & (FileAttributes.Directory | FileAttributes.Device)) != 0) return Layout();

            var bytes = ReadBounded(jsonPath, 1, MaxBytes);
            if (bytes == null) return Issue("json-size", "pack.json must contain 1 to 65536 bytes.");
            string json;
            try { json = Utf8.GetString(bytes); }
            catch (DecoderFallbackException) { return Issue("json-encoding", "pack.json must use UTF-8."); }
            if (json[0] == '\uFEFF') return Issue("json-encoding", "Remove the UTF-8 BOM from pack.json.");

            var hash = ReadBounded(hashPath, 64, 65);
            if (hash == null || (hash.Length == 65 && hash[64] != '\n'))
                return Issue("digest-format", "Expected a SHA-256 digest with an optional final LF.");
            string digest = Encoding.ASCII.GetString(hash, 0, 64);
            foreach (char c in digest)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f'))
                    return Issue("digest-format", "pack.sha256 must contain 64 lowercase hexadecimal digits.");

            using var sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (actual != digest) return Issue("digest-mismatch", "pack.sha256 does not match pack.json.");
            files.Add(new PackFile(folder.Name, json, actual));
            return null;
        }

        private static byte[] ReadBounded(string path, int minimum, int maximum)
        {
            // Check metadata before opening, including zero-length special entries such as FIFOs.
            long length = new FileInfo(path).Length;
            if (length < minimum || length > maximum) return null;
            using var stream = File.OpenRead(path);
            if (!stream.CanSeek || stream.Length != length) throw new IOException();
            var bytes = new byte[(int)length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
            return stream.ReadByte() == -1 ? bytes : null;
        }
    }
}
