using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Hxls.Content;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioDialogs
    {
        private readonly VisualElement overlay, workspace, catalog;
        private readonly DraftLibrary library;
        private VisualElement window, actions;
        private Button restoreFocus;
        private StudioDocument document;
        private StageDraft openedDraft;
        private const int PageSize = 8;
        public bool Visible { get; private set; }

        public StudioDialogs(VisualElement root, DraftLibrary library)
        {
            this.library = library;
            catalog = root.Q("catalog");
            overlay = root.Q("overlay");
            workspace = root.Q("workspace");
        }

        public void Bind(StudioDocument next)
        {
            if (Visible) Close();
            document = next;
        }

        private void OpenOverlay(VisualElement owner)
        {
            window = owner;
            restoreFocus = null;
            Visible = true;
            overlay.Clear();
            overlay.style.display = DisplayStyle.Flex;
            workspace.SetEnabled(false);
            catalog.SetEnabled(false);
            openedDraft = document?.Current;
            overlay.Add(owner);
        }

        // Reopening the same map still replaces the form and invalidates its callbacks.
        private bool CanSubmit(VisualElement owner) =>
            window == owner && owner.parent == overlay && document?.Current == openedDraft;

        private bool CanSubmit(VisualElement owner, DraftEditor editor, StageDraft draft) =>
            CanSubmit(owner) && (document == null || document.Editor == editor) && editor.Current == draft;

        private Action Dismiss(Action run)
        {
            var owner = window;
            return () =>
            {
                if (owner != window || (run != null && !CanSubmit(owner))) return;
                Close();
                run?.Invoke();
            };
        }

        private void Show(string title, bool wide = false)
        {
            OpenOverlay(new VisualElement());
            window.AddToClassList("window");
            if (wide) window.AddToClassList("wide");
            var heading = new Label(title);
            heading.AddToClassList("heading");
            window.Add(heading);
            actions = new VisualElement();
            actions.AddToClassList("actions");
            window.Add(actions);
        }

        public void Close()
        {
            Visible = false;
            window = actions = null;
            openedDraft = null;
            overlay.Clear();
            overlay.style.display = DisplayStyle.None;
            workspace.SetEnabled(true);
            catalog.SetEnabled(true);
            restoreFocus?.Focus();
            restoreFocus = null;
        }

        private void Body(VisualElement content) => window.Insert(window.childCount - 1, content);

        private void Message(string text)
        {
            var message = new Label(text) { enableRichText = false };
            message.AddToClassList("body");
            Body(message);
        }

        private Button ActionButton(string name, string text, Action run = null, string style = null)
        {
            var button = new Button(Dismiss(run)) { name = name, text = text };
            if (style != null) button.AddToClassList(style);
            actions.Add(button);
            return button;
        }

        public void ConfirmChanges(Action discard, Action save)
        {
            Show(T("保留当前修改吗？", "Save your changes?"));
            Message(T("继续前可以保存当前草稿。放弃修改后将无法撤销。",
                "Save before continuing. Discarding these changes cannot be undone."));
            ActionButton("cancel", T("取消", "Cancel"));
            ActionButton("discard", T("放弃修改", "Discard"), discard, "negative");
            ActionButton("keep", T("保存并继续", "Save & continue"), save, "accent");
        }

        public void SaveProblem(bool conflict, Action copy)
        {
            Show(conflict ? T("文件已在外部更改", "File changed on disk") : T("未能保存", "Could not save"));
            Message(conflict
                ? T("已保留磁盘上的文件。你可以把当前内容另存为新的草稿。", "The original file was left untouched. Save your work as a new draft.")
                : T("编辑内容仍在。请检查草稿目录的权限和可用空间。", "Your work is still open. Check the folder permissions and available space."));
            ActionButton("cancel", T("返回", "Back"));
            if (copy != null) ActionButton("copy-instead", T("另存副本", "Save a copy"), copy, "accent");
        }

        public void NewMap(Action<int, int, bool> create, string destination = null)
        {
            Show(T("新建地图", "New map"));
            if (destination != null) Message(T("保存位置  ", "Save to  ") + destination);
            bool roads = false;
            var modes = new VisualElement { name = "modes" };
            modes.AddToClassList("section-head");
            Body(modes);
            var grid = new Button { name = "grid-mode" };
            var free = new Button { name = "road-mode" };
            StudioArt.ButtonIcon(grid, "snap", T("方格路线", "Grid path"));
            StudioArt.ButtonIcon(free, "twinwake", T("自由路网", "Free roads"));
            modes.Add(grid);
            modes.Add(free);
            var note = new Label();
            note.AddToClassList("body");
            Body(note);
            void Select(bool sketch)
            {
                roads = sketch;
                grid.EnableInClassList("selected", !sketch);
                free.EnableInClassList("selected", sketch);
                note.text = sketch
                    ? T("放置入口和核心，点击连路。可以分岔、合流或跨线。",
                        "Place entrances and a core. Click to draw forks, merges and crossings.")
                    : T("沿相邻方格拖出路线，首格是入口，末格是核心。",
                        "Drag through adjacent tiles. The first tile is the entrance and the last is the core.");
            }
            grid.clicked += () => Select(false);
            free.clicked += () => Select(true);
            Select(false);
            var sizes = new VisualElement();
            Body(sizes);
            var w = new NumberControl(sizes, "width", T("列数", "Columns"), StageDraft.MinSize, StageDraft.MaxSize);
            var h = new NumberControl(sizes, "height", T("行数", "Rows"), StageDraft.MinSize, StageDraft.MaxSize);
            w.Set(9);
            h.Set(6);
            ActionButton("cancel", T("取消", "Cancel"));
            ActionButton("create", T("创建地图", "Create"), () => create(w.Value, h.Value, roads), "accent");
        }

        public static bool FileError(Exception e) => e is IOException || e is InvalidDataException ||
            e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException ||
            e is NotSupportedException;

        public void Library(StageDraft[] samples, Action<StageDraft> example, Action<string> select, int page = 0)
        {
            Show(T("草稿箱", "Drafts"), true);
            Message(T("点击地图继续编辑。示例和导入文件会以副本打开。", "Choose a map. Examples and imports open as copies."));
            var list = List();
            if (page == 0)
                foreach (var sample in samples)
                    list.Add(Card(list.childCount == 0 ? "template" : "template-" + list.childCount,
                        sample, T("内置示例", "Example"), () => example(sample)));
            int row = 0;
            bool next = false;
            try
            {
                var files = library.Files().Skip(page * PageSize).Take(PageSize + 1).ToArray();
                next = files.Length > PageSize;
                foreach (var f in files.Take(PageSize))
                {
                    if (!TryOpen(f.Name, out var file, out var error))
                    {
                        list.Add(error);
                        continue;
                    }
                    string label = file.Owned
                        ? f.LastWriteTime.ToString("MM/dd  HH:mm") + "\n" + f.Name.Substring(0, 13)
                        : T("导入", "Import");
                    list.Add(Card("item-" + ++row, file.Draft, label, () => select(file.Name)));
                }
            }
            catch (Exception e) when (FileError(e))
            {
                Message(T("无法访问草稿目录。", "Draft folder unavailable."));
            }
            ActionButton("folder", T("打开文件夹", "Show folder"), () =>
            {
                try
                {
                    library.EnsureFolder();
                    Application.OpenURL(new Uri(library.Folder + Path.DirectorySeparatorChar).AbsoluteUri);
                }
                catch (Exception e) when (FileError(e)) { SaveProblem(false, null); }
            });
            var spacer = new VisualElement();
            spacer.AddToClassList("spacer");
            actions.Add(spacer);
            if (page > 0) ActionButton("prev", T("上一页", "Previous"), () => Library(samples, example, select, page - 1));
            if (next) ActionButton("next", T("下一页", "Next"), () => Library(samples, example, select, page + 1));
            ActionButton("cancel", T("返回", "Back"));
        }

        private Button Card(string name, StageDraft draft, string note, Action load)
        {
            var button = new Button(Dismiss(load)) { name = name };
            button.AddToClassList("card");
            var mini = new VisualElement { pickingMode = PickingMode.Ignore };
            mini.AddToClassList("mini");
            RouteCanvas.Thumbnail(mini, draft);
            button.Add(mini);
            var details = new VisualElement { pickingMode = PickingMode.Ignore };
            details.AddToClassList("spacer");
            details.style.minWidth = 0;
            var title = new Label(draft.Title) { enableRichText = false, pickingMode = PickingMode.Ignore };
            title.AddToClassList("name");
            title.AddToClassList("clip");
            details.Add(title);
            string state = draft.IsPlayable ? T($"{draft.Route.Count} 格", $"{draft.Route.Count} tiles") : T("未完成", "Incomplete");
            if (draft.Network != null)
                state = T($"{draft.Network.Routes.Count} 路 · {draft.Network.Waves.Count} 波",
                    $"{draft.Network.Routes.Count} routes · {draft.Network.Waves.Count} waves");
            string count = T($"{draft.UnitCount} 个目标", $"{draft.UnitCount} units");
            if (draft.Sketch != null)
            {
                int paths = draft.Sketch.Preview?.Routes.Count ?? 0;
                state = draft.Sketch.Preview != null ? T($"自由路网 · {paths} 路", $"Free roads · {paths} paths")
                    : T("自由路网 · 未完成", "Free roads · Incomplete");
                count = T($"{draft.Sketch.Roads.Count} 段", $"{draft.Sketch.Roads.Count} links");
            }
            var info = new Label($"{draft.Width} × {draft.Height}     /     {state}     /     {count}")
                { pickingMode = PickingMode.Ignore };
            info.AddToClassList("caption");
            details.Add(info);
            var status = new Label(ProblemText.TutorialState(draft)) { pickingMode = PickingMode.Ignore };
            status.AddToClassList("caption");
            details.Add(status);
            button.Add(details);
            var time = new Label(note) { pickingMode = PickingMode.Ignore };
            time.AddToClassList("caption");
            button.Add(time);
            return button;
        }
    }
}
