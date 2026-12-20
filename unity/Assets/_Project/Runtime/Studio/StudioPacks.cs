using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioDialogs
    {
        public void ShowPacks()
        {
            var packs = library.Packs;
            var units = packs.Catalog;
            Show(T("单位内容包", "Unit packs"), true);
            restoreFocus = catalog.Q<Button>("home-packs");
            Message(T("内置包随客户端加载。外置包每个一个文件夹，内含 pack.json 和 pack.sha256。修改 Packs 后重启游戏。",
                "Bundled packs load with the client. Keep each external pack's pack.json and pack.sha256 in one folder. Restart after changing Packs."));
            var list = List();
            list.name = "pack-list";
            void Row(string key, string text, string style)
            {
                var label = new Label(text) { name = key, enableRichText = false, parseEscapeSequences = false };
                label.AddToClassList(style);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexShrink = 0;
                label.style.marginBottom = 9;
                list.Add(label);
            }

            if (units.Packages.Count == 0)
                Row("packs-empty", T("本次启动仅使用内置单位。", "Only built-in units are loaded."), "body");
            foreach (var pack in units.Packages)
            {
                string prefix = pack.Id + ":";
                int allies = units.Defenders.Count(d => d.Id.StartsWith(prefix, StringComparison.Ordinal));
                int enemies = units.Enemies.Count(e => e.Id.StartsWith(prefix, StringComparison.Ordinal));
                string counts = T($"守方 {allies}    敌人 {enemies}", $"{allies} defenders    {enemies} enemies");
                string source = pack == packs.Bundled ? T(" · 内置", " · Bundled") : "";
                Row("pack-" + pack.Id, $"{pack.Id}   v{pack.Version}{source}      {counts}      SHA-256   {pack.Sha256.Substring(0, 12)}…", "body");
            }

            foreach (var issue in packs.Issues)
            {
                string source = issue.Label == "" ? "Packs" : ProblemText.Token(issue.Label);
                string field = issue.FieldPath == "" ? "" : "   ·   " + ProblemText.Token(issue.FieldPath);
                string detail = issue.Code switch
                {
                    "link" => T("请使用普通目录和文件，移除链接。", "Use regular directories and files. Remove links."),
                    "limit" => T("超过 16 个包目录，本次未加载外部包。", "Over 16 pack folders. No external packs loaded."),
                    "root" or "read" => T("请检查目录与文件的访问权限。", "Check the folder and file permissions."),
                    "layout" => T("包目录内只能有上述两个文件。", "Keep only the two required files in the folder."),
                    "json-size" or "json-encoding" => T("检查 UTF-8 无 BOM 编码和 64 KiB 大小限制。", "Use UTF-8 without a BOM, up to 64 KiB."),
                    "digest-format" or "digest-mismatch" => T("摘要无效，请重新复制整个包。", "Invalid digest. Copy the complete pack again."),
                    "DuplicatePackage" => T("包 ID 重复。请仅保留一份。", "Duplicate pack ID. Keep just one copy."),
                    "BundledPackageConflict" => T("与内置包同名且内容不同。客户端已使用内置版本。",
                        "This pack differs from the bundled pack with the same ID. The client uses the bundled version."),
                    _ => T("请检查包数据及所需的依赖。", issue.Message)
                };
                Row("pack-issue-" + list.childCount,
                    T("未加载  ", "Not loaded  ") + source + field + "   ·   " + issue.Code + "\n" + detail, "file-error");
            }

            ActionButton("cancel", T("返回", "Back"));
            ActionButton("packs-folder", T("打开内容包目录", "Open packs folder"), () =>
            {
                try
                {
                    library.EnsurePackFolder();
                    Application.OpenURL(new Uri(library.PackFolder + Path.DirectorySeparatorChar).AbsoluteUri);
                }
                catch (Exception e) when (FileError(e))
                {
                    Show(T("无法打开内容包目录", "Cannot open the packs folder"));
                    Message(T("请检查 Packs 目录权限，并确认路径不含链接。", "Check permissions and remove links from the Packs path."));
                    ActionButton("cancel", T("返回", "Back"));
                }
            }, "accent");
        }
    }
}
