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
    internal sealed partial class MapCatalog
    {
        private readonly VisualElement root;
        private readonly DraftLibrary library;
        private readonly StudioDialogs dialogs;
        private readonly Action<Stage> trial;
        private readonly Action exit;
        // A refresh replaces the page, even when it opens the same folder and selection.
        private object page;
        private const string Examples = "samples", All = "all", Inbox = "inbox";
        private string scope = Examples, selected;
        private MapFolders folders;
        private string[] filenames = Array.Empty<string>();
        private readonly HashSet<string> collapsed = new HashSet<string>();
        private readonly StageDraft[] examples;
        private StageDraft previewDraft;
        private readonly RouteCanvas previewMap;
        private readonly ScrollView directory, cards;
        private Button selectedCard;
        private readonly CatalogCache previews = new CatalogCache();
        private const int FirstPage = 10, BatchSize = 4;
        private IVisualElementScheduledItem loadRows;
        private string[] pending;
        private int cursor;
        private string Destination => folders?.Find(scope)?.Id ?? "";

        public MapCatalog(VisualElement root, DraftLibrary library, StudioDialogs dialogs, StageDraft[] examples,
            Action<int, int, bool> newMap, Action<StageDraft> openSample, Action<string> openFile,
            Action<Stage> trial, Action exit)
        {
            this.root = root;
            this.library = library;
            this.dialogs = dialogs;
            this.examples = examples;
            this.trial = trial;
            this.exit = exit;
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
                b.clicked += () => { if (page != null && !dialogs.Visible) run(); };
            }
            void New() => dialogs.NewMap(newMap, FolderPath(Destination));
            ActionKey("home-exit", "", exit, "exit");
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
                if (previewDraft == null) return;
                if (scope == Examples) openSample(previewDraft);
                else openFile(selected);
            });
            ActionKey("home-file", "", () =>
            {
                if (previewDraft == null || folders == null) return;
                if (scope == Examples) CopyDialog(previewDraft, "");
                else
                {
                    string key = selected;
                    dialogs.Organize(folders, null, folders.Location(key), previewDraft.Title, false,
                        (to, _) => Organize(() => MoveMap(key, to)));
                }
            });
            ActionKey("folder-add", T("新建文件夹", "New folder"), () => EditFolder(null), "new");
            ActionKey("folder-edit", T("管理文件夹", "Manage folder"), () => EditFolder(scope), "draw");
            ActionKey("home-refresh", T("刷新", "Refresh"), Show);
            ActionKey("home-folder", T("打开草稿目录", "Open drafts folder"), () =>
            {
                try
                {
                    library.EnsureFolder();
                    Application.OpenURL(new Uri(library.Folder + Path.DirectorySeparatorChar).AbsoluteUri);
                }
                catch (Exception e) when (StudioDialogs.FileError(e)) { Note(T("目录无法打开。", "Cannot open folder."), true); }
            }, "open");
            if (library == null)
                foreach (var name in new[] { "home-folder", "home-packs", "home-units", "home-new", "empty-new" })
                    root.Q(name).SetEnabled(false);
        }

        private void Label(string name, string text) => root.Q<Label>(name).text = text;

        private void Note(string message, bool error = false)
        {
            Label("home-note", message);
            root.Q("home-note").EnableInClassList("error", error);
        }

        public void Show()
        {
            root.style.display = DisplayStyle.Flex;
            folders = null;
            filenames = Array.Empty<string>();
            try
            {
                if (library != null)
                {
                    filenames = library.Files().Select(f => f.Name).ToArray();
                    folders = new MapFolders(library);
                }
            }
            catch (Exception e) when (StudioDialogs.FileError(e)) { /* Still show samples and any readable files. */ }
            previews.Retain(filenames);
            if (scope != Examples && scope != All && scope != Inbox && folders?.Find(scope) == null) scope = All;
            Browse(scope, selected);
        }

        public void Hide()
        {
            page = null;
            StopCatalogLoad();
            EndDrag();
            root.style.display = DisplayStyle.None;
        }

        public void Escape()
        {
            if (page == null) return;
            if (dragSource != null) EndDrag();
            else exit();
        }

        public void PreviewTrial()
        {
            if (page == null || previewDraft == null || !previewDraft.IsPlayable) return;
            var ready = previewDraft;
            if (scope != Examples)
            {
                if (!dialogs.TryOpen(selected, out var current, out var error, previews))
                {
                    Show();
                    dialogs.OpenProblem(error);
                    return;
                }
                // Large files can fall outside the cache. Compare the map, not just its object identity.
                ready = current.Draft;
                if (ready != previewDraft && (!ready.IsPlayable || ready.ToJson() != previewDraft.ToJson()))
                {
                    Show();
                    Note(T("地图文件已更改。请核对预览后再试玩。", "Map changed. Check the preview before playing."), true);
                    return;
                }
            }
            trial(new Stage(ready));
        }

        private string FolderPath(string id) => id == "" ? T("未归档", "Unfiled") : folders.Breadcrumb(id);
        private string ScopeTitle(string id) => id == Examples ? T("示例关卡", "Examples")
            : id == All ? T("我的地图", "My maps") : id == Inbox ? FolderPath("") : folders.Find(id).Name;

        private bool Includes(string id, string name)
        {
            string at = folders?.Location(name) ?? "";
            return id == All || (id == Inbox ? at == "" : folders != null && folders.Within(at, id));
        }

        public void SelectFile(string name)
        {
            selected = name;
            string id = folders?.Location(name);
            scope = string.IsNullOrEmpty(id) ? Inbox : id;
        }

        public bool FileSaved(string name, bool created)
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
            StopCatalogLoad();
            EndDrag();
            page = new object();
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
            int count;
            if (id == Examples)
            {
                count = examples.Length;
                for (int i = 0; i < count; i++) cards.Add(Card(examples[i], examples[i].Id, i, pick));
            }
            else
            {
                var rows = filenames.Where(f => Includes(id, f)).ToArray();
                count = rows.Length;
                for (int i = 0; i < count; i++)
                {
                    if (i < FirstPage || rows[i] == pick)
                    {
                        cards.Add(ReadCard(rows[i], i, pick));
                        rows[i] = null;
                    }
                    else
                    {
                        // Reserve the scroll range without reading a file or building a thumbnail.
                        var space = new VisualElement { pickingMode = PickingMode.Ignore };
                        space.AddToClassList("card");
                        space.style.flexShrink = 0;
                        cards.Add(space);
                    }
                }
                if (count > FirstPage)
                {
                    pending = rows;
                    cursor = FirstPage;
                    loadRows = cards.schedule.Execute(() =>
                    {
                        if (pending == rows) LoadBatch();
                    }).Every(16).StartingIn(16);
                }
            }
            Label("shelf-title", ScopeTitle(id) + "   /   " + count.ToString("00"));
            ShowSelection(count);
        }

        private VisualElement ReadCard(string name, int index, string pick) =>
            dialogs.TryOpen(name, out var file, out var error, previews)
                ? Card(file.Draft, name, index, pick) : error;

        private void StopCatalogLoad()
        {
            loadRows?.Pause();
            loadRows = null;
            pending = null;
        }

        // The panel scheduler calls this on the UI thread. A queued row may never
        // override a choice made since Browse, even when the selection was offscreen.
        internal void LoadBatch()
        {
            if (pending == null) return;
            bool findingFirst = previewDraft == null;
            int budget = BatchSize;
            int count = pending.Length;
            var list = cards.contentContainer;
            void Fill(int i)
            {
                if (pending[i] == null) return;
                var row = ReadCard(pending[i], i, null);
                list.RemoveAt(i);
                list.Insert(i, row);
                pending[i] = null;
                budget--;
            }
            if (!findingFirst)
            {
                // Use actual layout. An error message can be taller than a normal card.
                float top = cards.scrollOffset.y, bottom = top + cards.contentViewport.layout.height;
                int first = cursor, end = count;
                while (first < end)
                {
                    int mid = first + (end - first) / 2;
                    if (list[mid].layout.yMax < top) first = mid + 1;
                    else end = mid;
                }
                for (int i = first; i < count && budget > 0 && list[i].layout.yMin < bottom; i++) Fill(i);
            }
            while (cursor < count && budget > 0) Fill(cursor++);
            if (cursor >= count) StopCatalogLoad();
            if (findingFirst && (previewDraft != null || pending == null)) ShowSelection(count);
        }

        private void ShowSelection(int count)
        {
            root.Q("detail").style.display = previewDraft != null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("home-empty").style.display = previewDraft == null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("empty-copy").SetEnabled(folders != null);
            Label("empty-title", count == 0 ? T("这里还没有地图", "No maps here yet") :
                pending != null ? T("正在读取地图…", "Reading maps…") : T("没有可读取的地图", "No readable maps"));
            Label("empty-note", FolderPath(Destination));
            if (previewDraft == null) Note(T("新地图将保存到当前目录。", "New maps will be saved here."));
            if (folders == null)
                Note(T("目录读取失败，已停用整理。请检查草稿目录和 folders.hxls 后刷新。",
                    "Organization unavailable. Check Drafts and folders.hxls, then refresh."), true);
            var card = selectedCard;
            if (card == null) return;
            // A scheduled item alone can run before the newly built rows have a layout.
            // Wait for this card, then let the ScrollView update its range before scrolling.
            void Placed(GeometryChangedEvent evt)
            {
                if (evt.newRect.height <= 0) return;
                card.UnregisterCallback<GeometryChangedEvent>(Placed);
                cards.schedule.Execute(() =>
                {
                    // Add via ScrollView and direct replacement have different logical parents.
                    if (page != null && card == selectedCard && card.hierarchy.parent == cards.contentContainer)
                        cards.ScrollTo(card);
                });
            }
            card.RegisterCallback<GeometryChangedEvent>(Placed);
        }

        private static (string Title, string Lesson) ExampleInfo(StageDraft d) => d.Id switch
        {
            "examples:prism-bay" => (T("折光湾", "Prism Bay"), T("分岔与独立交叉", "Forks & crossings")),
            "base:twinwake" => (T("双汐汇流", "Twinwake"), T("双入口与地面位", "Shared defense")),
            "base:tideway" => (d.Title, T("方格绘制入门", "Grid basics")),
            "inlet:crossing" => (T("潮湾截击", "Inlet Interception"), T("多人阻挡与区域打击", "Multi-block & area attacks")),
            "examples:tidegate" => (T("潮闸", "Tidegate"), T("拦截与换防", "Blocking & swaps")),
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

        private Button Card(StageDraft d, string key, int index, string pick)
        {
            var card = new Button { name = "map-card-" + index, userData = key };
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
            bool playable = d.IsPlayable;
            string subtitle = Kind(d);
            if (scope == Examples) subtitle = ExampleInfo(d).Lesson;
            else if (!playable) subtitle = T("未完成", "Incomplete");
            else if (folders != null && (scope == All || Destination != folders.Location(key)))
                subtitle = FolderPath(folders.Location(key));
            Caption(subtitle, "caption");
            string state = ProblemText.CatalogStatus(d, scope == Examples && d.Id == "examples:quay-drill");
            Caption(state, "tutorial-state");
            var owner = page;
            void Select()
            {
                if (page != owner) return;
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
                Label("home-stats", state + "  ·  " + (playable
                    ? T($"{routes} 条路线  ·  {waves} 波  ·  {d.UnitCount} 个目标",
                        $"Routes {routes}  ·  Waves {waves}  ·  Units {d.UnitCount}")
                    : ProblemText.First(d)));
                root.Q("home-play").SetEnabled(playable);
                root.Q<Button>("home-edit").text = example || DraftLibrary.FileName(d.Id) != key
                    ? T("编辑副本", "Edit copy") : T("继续编辑", "Edit");
                root.Q<Button>("home-file").text = example ? T("复制到…", "Copy to…") : T("移动到…", "Move to…");
                root.Q("home-file").SetEnabled(folders != null);
                previewMap.Bind(new DraftEditor(d));
                MapKey(d);
                if (!playable) root.Q("home-play").tooltip = T("在编辑器中完成关卡后即可试玩。", "Complete the stage to playtest.");
                else root.Q("home-play").tooltip = "F5";
                if (folders != null) Note(example
                    ? T("拖动示例可复制。文件夹拖到行边缘排序，拖到中间移入。",
                        "Drag examples to copy. Drop folders on an edge to reorder or in the center to nest.")
                    : FolderPath(folders.Location(key)) + "     /     " + key);
            }
            card.clicked += Select;
            if (folders != null) Draggable(card, null, d, key, Select);
            if (previewDraft == null || pick == key) Select();
            return card;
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
                Show();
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
            Show();
            if (!filed) Note(T("已保存副本，请检查未归档。", "Copy saved. Check Unfiled."), true);
        }

        private void MoveMap(string key, string destination)
        {
            folders.Assign(key, destination);
            Browse(destination == "" ? Inbox : destination, key);
        }
    }
}
