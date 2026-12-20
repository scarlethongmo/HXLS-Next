using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private const string Examples = "samples", All = "all", Inbox = "inbox";
        private string scope = Examples, selected;
        private MapFolders folders;
        private string[] filenames = Array.Empty<string>();
        private readonly HashSet<string> collapsed = new HashSet<string>();
        private StageDraft[] examples;
        private StageDraft previewDraft;
        private RouteCanvas previewMap;
        private ScrollView directory, cards;
        private Button selectedCard;
        private string Destination => folders?.Find(scope)?.Id ?? "";
        public bool InCatalog { get; private set; }

        private void SetupCatalog(StageDraft[] stages)
        {
            InCatalog = true;
            examples = stages;
            directory = root.Q<ScrollView>("directory");
            cards = root.Q<ScrollView>("home-list");
            previewMap = new RouteCanvas(root.Q("home-map"), null, true);
            root.Q("home-logo").generateVisualContent += c => StudioArt.Logo(c.painter2D);
            Label("home-heading", T("关卡工坊", "Stage Studio"));
            Label("home-page", T("地图管理", "Map library"));
            Label("directory-title", T("目录", "Library"));
            Label("empty-title", T("这里还没有地图", "No maps here yet"));
            void ActionKey(string key, string text, Action run, string icon = null)
            {
                var b = root.Q<Button>(key);
                if (icon == null) b.text = text;
                else StudioArt.ButtonIcon(b, icon, text);
                b.clicked += run;
            }
            void New() => dialogs.NewMap(NewMap, FolderPath(Destination));
            ActionKey("home-exit", "", ExitCatalog, "exit");
            root.Q("home-exit").tooltip = T("返回战斗   Esc", "Return to battle   Esc");
            int installed = library?.Packs.Catalog.Packages.Count ?? 0;
            string warning = library?.Packs.Issues.Count > 0 ? "  !" : "";
            ActionKey("home-packs", T($"内容包 · {installed}", $"Packs · {installed}") + warning, dialogs.ShowPacks);
            ActionKey("home-units", T("单位图鉴", "Unit library"), dialogs.ShowUnitLibrary);
            ActionKey("home-new", T("新建关卡", "New map"), New, "new");
            ActionKey("empty-new", T("新建关卡", "New map"), New, "new");
            ActionKey("empty-copy", T("从示例复制", "Copy example"), () =>
                dialogs.ChooseExample(examples, map => CopyDialog(map, Destination)), "save-copy");
            ActionKey("home-play", T("直接试玩", "Playtest"), PreviewTrial, "test");
            ActionKey("home-edit", "", () =>
            {
                if (scope == Examples) OpenSample(previewDraft);
                else OpenFile(selected);
            });
            ActionKey("home-file", "", () =>
            {
                if (scope == Examples) CopyDialog(previewDraft, "");
                else dialogs.Organize(folders, null, folders.Location(selected), previewDraft.Title, false,
                    (to, _) => Organize(() => MoveMap(selected, to)));
            });
            ActionKey("folder-add", T("新建文件夹", "New folder"), () => EditFolder(null), "new");
            ActionKey("folder-edit", T("管理文件夹", "Manage folder"), () => EditFolder(scope), "draw");
            ActionKey("home-refresh", T("刷新", "Refresh"), ShowCatalog);
            ActionKey("home-folder", T("打开草稿目录", "Open drafts folder"), () =>
            {
                try
                {
                    library.EnsureFolder();
                    Application.OpenURL(new Uri(library.Folder + Path.DirectorySeparatorChar).AbsoluteUri);
                }
                catch (Exception e) when (StudioDialogs.FileError(e)) { Note(T("目录无法打开。", "Cannot open folder."), true); }
            }, "open");
        }

        private void Note(string message, bool error = false)
        {
            Label("home-note", message);
            root.Q("home-note").EnableInClassList("error", error);
        }

        private void ShowCatalog()
        {
            InCatalog = true;
            root.Q("workspace").style.display = DisplayStyle.None;
            root.Q("catalog").style.display = DisplayStyle.Flex;
            folders = null;
            filenames = Array.Empty<string>();
            try
            {
                filenames = library.Files().Select(f => f.Name).ToArray();
                folders = new MapFolders(library);
            }
            catch (Exception e) when (StudioDialogs.FileError(e)) { /* Still show samples and any readable files. */ }
            if (scope != Examples && scope != All && scope != Inbox && folders?.Find(scope) == null) scope = All;
            Browse(scope, selected);
        }

        private void ExitCatalog()
        {
            EndDrag();
            Hide();
            exit();
        }

        private void PreviewTrial()
        {
            if (previewDraft == null || !previewDraft.IsPlayable) return;
            var stage = new Stage(previewDraft);
            Hide();
            trial(stage);
        }

        private string FolderPath(string id) => id == "" ? T("未归档", "Unfiled") : folders.Breadcrumb(id);
        private string ScopeTitle(string id) => id == Examples ? T("示例关卡", "Examples")
            : id == All ? T("我的地图", "My maps") : id == Inbox ? FolderPath("") : folders.Find(id).Name;

        private bool Includes(string id, string name)
        {
            string at = folders?.Location(name) ?? "";
            return id == All || (id == Inbox ? at == "" : folders != null && folders.Within(at, id));
        }

        private void SelectFile(string name)
        {
            selected = name;
            string id = folders?.Location(name);
            scope = string.IsNullOrEmpty(id) ? Inbox : id;
        }

        private bool FileSaved(string name, bool created)
        {
            try
            {
                if (created) folders?.Assign(name, Destination);
                if (created || scope == Examples || !Includes(scope, name)) SelectFile(name);
                else selected = name;
                return true;
            }
            catch (Exception e) when (StudioDialogs.FileError(e))
            {
                selected = name;
                scope = All;
                return false;
            }
        }

        private void Browse(string id, string pick = null)
        {
            EndDrag();
            scope = id;
            selected = pick;
            previewDraft = null;
            selectedCard = null;
            if (Destination != "")
                for (var node = folders.Find(id); node != null; node = folders.Find(node.Parent))
                    collapsed.Remove(node.Id);
            root.Q("folder-add").SetEnabled(folders != null);
            root.Q("folder-edit").style.display = Destination == "" ? DisplayStyle.None : DisplayStyle.Flex;
            DrawTree();
            cards.Clear();
            cards.scrollOffset = Vector2.zero;
            int index = 0;
            if (id == Examples)
            {
                foreach (var stage in examples) AddMap(stage, stage.Id, index++, pick);
            }
            else
            {
                foreach (string name in filenames.Where(f => Includes(id, f)))
                {
                    if (dialogs.TryOpen(name, out var file, out var error))
                        AddMap(file.Draft, name, index, pick);
                    else cards.Add(error);
                    index++;
                }
            }
            Label("shelf-title", ScopeTitle(id) + "   /   " + index.ToString("00"));
            root.Q("detail").style.display = previewDraft != null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("home-empty").style.display = previewDraft == null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("empty-copy").SetEnabled(folders != null);
            Label("empty-title", index == 0 ? T("这里还没有地图", "No maps here yet") : T("没有可读取的地图", "No readable maps"));
            Label("empty-note", FolderPath(Destination));
            if (previewDraft == null) Note(T("新地图将保存到当前目录。", "New maps will be saved here."));
            if (folders == null)
                Note(T("目录读取失败，已停用整理。请检查草稿目录和 folders.hxls 后刷新。",
                    "Organization unavailable. Check Drafts and folders.hxls, then refresh."), true);
            if (selectedCard != null) cards.schedule.Execute(() => { if (selectedCard != null) cards.ScrollTo(selectedCard); });
        }

        private static (string Title, string Lesson) ExampleInfo(StageDraft d) => d.Id switch
        {
            "examples:prism-bay" => (T("折光湾", "Prism Bay"), T("分岔与独立交叉", "Forks & crossings")),
            "base:twinwake" => (T("双汐汇流", "Twinwake"), T("双入口与地面位", "Shared defense")),
            "base:tideway" => (d.Title, T("方格绘制入门", "Grid basics")),
            "examples:lantern-bay" => (T("灯塔湾", "Lantern Bay"), T("弯道与射程", "Bends & range")),
            "examples:tidegate" => (T("潮闸", "Tidegate"), T("选装练习", "Site placement")),
            "examples:bellport" => (T("钟楼港", "Bellport"), T("手选路线与波次", "Routes & waves")),
            "examples:skyreach" => (T("掠风港", "Skyreach"), T("空中路线与对空", "Air routes & defense")),
            "examples:breakwater" => (T("叠浪堤", "Breakwater"), T("四种波形预设", "Four formations")),
            "examples:quay-drill" => (T("码头演练", "Quay Drill"), T("两种守方，初始 210", "Two units, 210 funds")),
            "examples:trigger-bridge" => (T("雾灯桥", "Foglight Bridge"), T("开战提示与拦截高亮", "Start hint & block marker")),
            "examples:moonhook" => (T("弦月岬", "Moonhook"), T("四种敌人与战中换防", "Mixed waves & trades")),
            _ => (d.Title, Kind(d))
        };

        private string MapTitle(StageDraft d) => scope == Examples ? ExampleInfo(d).Title : d.Title;

        private static string Kind(StageDraft d) => d.IsGrid ? T("方格路线", "Grid")
            : d.Plan?.IsCustom == true ? T("手动编排", "Planned") : d.Sketch != null ? T("自由路网", "Free roads") : T("多路多波", "Network");

        private void AddMap(StageDraft d, string key, int index, string pick)
        {
            var card = new Button { name = "map-card-" + index };
            card.AddToClassList("card");
            var mini = new VisualElement { pickingMode = PickingMode.Ignore };
            mini.AddToClassList("mini");
            RouteCanvas.Thumbnail(mini, d);
            card.Add(mini);
            var labels = new VisualElement { pickingMode = PickingMode.Ignore };
            labels.style.minWidth = 0;
            card.Add(labels);
            void Caption(string text, string style)
            {
                var label = new Label(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
                label.AddToClassList(style);
                label.AddToClassList("clip");
                labels.Add(label);
            }
            Caption(MapTitle(d), "name");
            string subtitle = Kind(d);
            if (scope == Examples) subtitle = ExampleInfo(d).Lesson;
            else if (!d.IsPlayable) subtitle = T("未完成", "Incomplete");
            else if (folders != null && (scope == All || Destination != folders.Location(key)))
                subtitle = FolderPath(folders.Location(key));
            Caption(subtitle, "caption");
            string state = ProblemText.CatalogStatus(d, scope == Examples && d.Id == "examples:quay-drill");
            Caption(state, "tutorial-state");
            cards.Add(card);
            void Select()
            {
                selectedCard?.RemoveFromClassList("chosen");
                selectedCard = card;
                card.AddToClassList("chosen");
                previewDraft = d;
                selected = key;
                bool example = scope == Examples;
                var network = d.Sketch?.Preview ?? d.Network;
                int routes = network?.Routes.Count ?? 1, waves = network?.Waves.Count ?? 1;
                Label("home-title", MapTitle(d));
                Label("home-dim", $"{d.Width} × {d.Height}     " + Kind(d));
                Label("home-stats", state + "  ·  " + (d.IsPlayable
                    ? T($"{routes} 条路线  ·  {waves} 波  ·  {d.UnitCount} 个目标",
                        $"Routes {routes}  ·  Waves {waves}  ·  Units {d.UnitCount}")
                    : ProblemText.First(d)));
                root.Q("home-play").SetEnabled(d.IsPlayable);
                root.Q<Button>("home-edit").text = example || DraftLibrary.FileName(d.Id) != key
                    ? T("编辑副本", "Edit copy") : T("继续编辑", "Edit");
                root.Q<Button>("home-file").text = example ? T("复制到…", "Copy to…") : T("移动到…", "Move to…");
                root.Q("home-file").SetEnabled(folders != null);
                previewMap.Bind(new DraftEditor(d));
                MapKey(d);
                if (!d.IsPlayable) root.Q("home-play").tooltip = T("在编辑器中完成关卡后即可试玩。", "Complete the stage to playtest.");
                else root.Q("home-play").tooltip = "F5";
                if (folders != null) Note(example
                    ? T("拖动示例可复制。文件夹拖到行边缘排序，拖到中间移入。",
                        "Drag examples to copy. Drop folders on an edge to reorder or in the center to nest.")
                    : FolderPath(folders.Location(key)) + "     /     " + key);
            }
            card.clicked += Select;
            if (folders != null) Draggable(card, null, d, key, Select);
            if (previewDraft == null || pick == key) Select();
        }

        private void MapKey(StageDraft map)
        {
            var legend = root.Q("map-key");
            legend.Clear();
            void Key(string caption, Action<Painter2D> draw)
            {
                var mark = new VisualElement();
                mark.AddToClassList("swatch");
                mark.generateVisualContent += c => draw(c.painter2D);
                // Allow wrapping only between complete symbol / caption pairs.
                var item = new VisualElement();
                item.AddToClassList("legend-item");
                item.Add(mark);
                item.Add(new Label(caption));
                legend.Add(item);
            }
            var center = new Vector2(9, 9);
            // Even an unused entrance keeps its badge, independent of route order.
            int count = map.Sketch?.Entrances.Count ?? map.Network?.Entrances.Count ?? 1;
            var entries = Enumerable.Range(0, count).ToArray();
            foreach (var group in entries.GroupBy(i => i % 2))
            {
                var color = StudioArt.Branch(group.Key);
                string suffix = entries.Length > 1 ? " " + string.Join("/", group.Select(i => (char)('A' + i))) : "";
                Key(T("入口", "Entry") + suffix, p => StudioArt.Dot(p, color, center, 6));
            }
            if (map.Sketch?.Roads.Count > 0) Key(T("路口", "Junction"), p => StudioArt.Junction(p, center, 8));
            if (map.Plan?.HasAir == true)
                Key(T("航线", "Air"), p => StudioArt.Line(p, StudioArt.FlightBlue, 2.2f,
                    new Vector2(1, 13), new Vector2(6, 6), new Vector2(12, 6), new Vector2(17, 13)));
            if (map.Sites.Count > 0)
            {
                if (map.Sites.Any(s => s.Kind == SiteKind.Ground))
                    Key(T("地面位", "Ground"), p => StudioArt.Post(p, center, 8, true));
                if (map.Sites.Any(s => s.Kind == SiteKind.Platform))
                    Key(T("高台", "Platform"), p => StudioArt.Post(p, center, 8, false));
            }
            Key(T("核心", "Core"), p => StudioArt.Marker(p, center, 9, false));
        }

        private void Organize(Action operation)
        {
            try { operation(); }
            catch (Exception e) when (StudioDialogs.FileError(e))
            {
                ShowCatalog();
                Note(T("整理失败。请检查同名目录、目录层级和写入权限后重试。", "Check for duplicate names, nesting or write conflicts."), true);
            }
        }

        private void EditFolder(string id) => Organize(() =>
        {
            var f = folders.Find(id);
            Action remove = null;
            if (f != null && folders.Empty(id))
                remove = () => dialogs.ConfirmEmpty(f.Name, () => Organize(() =>
                {
                    folders.Remove(id);
                    Browse(f.Parent == "" ? All : f.Parent);
                }));
            dialogs.Organize(folders, id, f?.Parent ?? Destination, null, false, (parent, name) => Organize(() =>
            {
                if (id == null) id = folders.Create(parent, name);
                else folders.Move(id, parent, name);
                Browse(id, selected);
            }), remove);
        });

        private void CopyDialog(StageDraft map, string destination) =>
            dialogs.Organize(folders, null, destination, map.Title, true, (to, name) =>
                Organize(() => CopyMap(map, to, name)));

        private void CopyMap(StageDraft map, string destination, string name)
        {
            var saved = library.Save(map.CopyAs(DraftLibrary.NewId(), name), null);
            scope = destination == "" ? Inbox : destination;
            bool filed = FileSaved(saved.Name, true);
            ShowCatalog();
            if (!filed) Note(T("已保存副本，请检查未归档。", "Copy saved. Check Unfiled."), true);
        }

        private void MoveMap(string key, string destination)
        {
            folders.Assign(key, destination);
            Browse(destination == "" ? Inbox : destination, key);
        }
    }
}
