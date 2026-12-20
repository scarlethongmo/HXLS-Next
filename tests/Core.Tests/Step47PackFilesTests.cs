using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Hxls.Packs;
using NUnit.Framework;

namespace Hxls.Tests
{
    public sealed class Step47PackFilesTests
    {
        private string sandbox, root;

        [SetUp]
        public void SetUp()
        {
            sandbox = Path.Combine(TestContext.CurrentContext.TestDirectory, "pack-scan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(sandbox);
            root = Path.Combine(sandbox, "input");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(sandbox, true);

        private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        private string Write(string label, byte[] bytes = null, string suffix = "\n")
        {
            bytes ??= Encoding.UTF8.GetBytes("{}");
            string folder = Directory.CreateDirectory(Path.Combine(root, label)).FullName;
            File.WriteAllBytes(Path.Combine(folder, "pack.json"), bytes);
            File.WriteAllText(Path.Combine(folder, "pack.sha256"), Digest(bytes) + suffix);
            return folder;
        }

        private PackScan Scan(params string[] labels)
        {
            var scan = PackFiles.Read(root);
            Assert.That(scan.Issues, Is.Empty);
            Assert.That(scan.Files.Select(f => f.Label), Is.EqualTo(labels));
            return scan;
        }

        private PackScan Reject(string label, string code, params string[] others)
        {
            var scan = PackFiles.Read(root);
            Assert.That(scan.Files.Select(f => f.Label), Is.EqualTo(others));
            var issue = scan.Issues.Single();
            Assert.That((issue.Label, issue.Code), Is.EqualTo((label, code)));
            Assert.That(issue.Message, Is.Not.Empty.And.Not.Contain(sandbox));
            return scan;
        }

        [Test]
        public void AbsentOrEmptyRootIsReadOnlyAndStagingAndLooseFilesAreIgnored()
        {
            Scan();
            Assert.That(Directory.EnumerateFileSystemEntries(sandbox), Is.Empty);
            Directory.CreateDirectory(root);
            Scan();
            Assert.That(Directory.EnumerateFileSystemEntries(root), Is.Empty);
            File.WriteAllText(Path.Combine(root, "pack.json"), "{}");
            Write(".staging");
            Directory.CreateDirectory(Path.Combine(root, ".unfinished"));
            Scan();
            Assert.That(Directory.EnumerateFileSystemEntries(root).Count(), Is.EqualTo(3));
        }

        [Test]
        public void RootFailuresReportNoMachinePath()
        {
            File.WriteAllText(root, "keep");
            Reject("", "root");
            Assert.That(File.ReadAllText(root), Is.EqualTo("keep"));
            root += "\0";
            Reject("", "read");
        }

        [Test]
        public void RawTextAndHashesSurviveRenameRemovalAndRestoreWithoutMutatingPriorScan()
        {
            const string text = " \t{ \"name\": \"渡口🌊\" }\r\n";
            var bytes = Encoding.UTF8.GetBytes(text);
            string original = Write("a", bytes, "");
            Write("Z");
            var first = Scan("Z", "a");
            Assert.That((first.Files[1].Json, first.Files[1].Sha256), Is.EqualTo((text, Digest(bytes))));
            Assert.Throws<NotSupportedException>(() => ((IList<PackFile>)first.Files).Clear());
            string renamed = Path.Combine(root, "新名字");
            Directory.Move(original, renamed);
            var second = Scan("Z", "新名字");
            Assert.That((second.Files[1].Json, second.Files[1].Sha256), Is.EqualTo((text, Digest(bytes))));
            string parked = Path.Combine(sandbox, "parked");
            Directory.Move(renamed, parked);
            Scan("Z");
            Directory.Move(parked, original);
            Assert.That(Scan("Z", "a").Files[1].Sha256, Is.EqualTo(Digest(bytes)));
            Assert.That(first.Files[1].Label, Is.EqualTo("a"));
            Assert.That(File.ReadAllBytes(Path.Combine(original, "pack.json")), Is.EqualTo(bytes));
            Assert.That(File.ReadAllText(Path.Combine(original, "pack.sha256")), Is.EqualTo(Digest(bytes)));
        }

        [Test]
        public void OneChangedByteOrAnExclusiveLockOnlyRejectsItsOwnPack()
        {
            string path = Path.Combine(Write("first"), "pack.json");
            Write("second");
            File.AppendAllText(path, "\n");
            var bad = Reject("first", "digest-mismatch", "second");
            Assert.Throws<NotSupportedException>(() => ((IList<PackReadIssue>)bad.Issues).Clear());
            Assert.That(File.ReadAllText(path), Is.EqualTo("{}\n"));
            Write("first");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Reject("first", "read", "second");
            Scan("first", "second");
        }

        [Test]
        public void OnlyTheExactTwoRegularFilesAreAllowedAndIssuesUseOrdinalLabels()
        {
            Directory.CreateDirectory(Path.Combine(root, "missing"));
            File.WriteAllText(Path.Combine(Write("extra"), ".temp"), "");
            File.Delete(Path.Combine(Write("short"), "pack.sha256"));
            string wrongCase = Write("Case");
            File.Delete(Path.Combine(wrongCase, "pack.json"));
            File.WriteAllText(Path.Combine(wrongCase, "PACK.JSON"), "{}");
            string wrongType = Path.Combine(Write("dir"), "pack.json");
            File.Delete(wrongType);
            Directory.CreateDirectory(wrongType);
            Write(Path.Combine("Nested", "must-not-load"));
            Write("ok");

            var scan = PackFiles.Read(root);
            Assert.That(scan.Files.Single().Label, Is.EqualTo("ok"));
            Assert.That(scan.Issues.Select(i => i.Label),
                Is.EqualTo(new[] { "Case", "Nested", "dir", "extra", "missing", "short" }));
            Assert.That(scan.Issues.Select(i => i.Code), Is.All.EqualTo("layout"));
        }

        [Test]
        public void JsonSizeLimitsAreInclusiveAndCountBytesBeforeDecoding()
        {
            Write("pack", new byte[0]);
            Reject("pack", "json-size");
            Write("pack", new byte[] { (byte)'1' });
            Assert.That(Scan("pack").Files.Single().Json, Is.EqualTo("1"));
            string text = new string(' ', 65531) + "\"灯\"";
            var bytes = Encoding.UTF8.GetBytes(text);
            Assert.That(bytes.Length, Is.EqualTo(65536));
            Write("pack", bytes);
            Assert.That(Scan("pack").Files.Single().Json, Is.EqualTo(text));
            Write("pack", Encoding.UTF8.GetBytes(text + "\n"));
            Reject("pack", "json-size");
        }

        [Test]
        public void Utf8IsStrictEvenWhenTheRawDigestMatches()
        {
            Write("pack", new byte[] { 0xef, 0xbb, 0xbf, 0x7b, 0x7d });
            Reject("pack", "json-encoding");
            Write("pack", new byte[] { 0x22, 0xc3, 0x28, 0x22 });
            Reject("pack", "json-encoding");
        }

        [Test]
        public void DigestRequiresLowercaseAsciiHexAndAtMostOneFinalLf()
        {
            string path = Path.Combine(Write("pack"), "pack.sha256");
            string digest = Digest(Encoding.UTF8.GetBytes("{}"));
            foreach (string value in new[]
            {
                digest.Substring(1), digest.ToUpperInvariant(), "g" + digest.Substring(1),
                digest + "\r", digest + " ", digest + "\r\n", digest + "\n\n", new string('0', 65536)
            })
            {
                File.WriteAllText(path, value);
                Reject("pack", "digest-format");
            }
            var invalid = Encoding.ASCII.GetBytes(digest);
            invalid[2] = 0xff;
            File.WriteAllBytes(path, invalid);
            Reject("pack", "digest-format");
        }

        [Test]
        public void SeventeenthDirectoryRejectsTheWholeBatchBeforeIndividualChecks()
        {
            var labels = Enumerable.Range(0, 16).Select(i => "p" + i.ToString("D2")).ToArray();
            foreach (string label in labels.Reverse()) Write(label);
            Write(".extra");
            File.WriteAllText(Path.Combine(root, "readme"), "");
            Scan(labels);
            Directory.CreateDirectory(Path.Combine(root, "broken"));
            Reject("", "limit");
            Directory.Move(Path.Combine(root, "broken"), Path.Combine(sandbox, "away"));
            Scan(labels);
        }
    }
}
