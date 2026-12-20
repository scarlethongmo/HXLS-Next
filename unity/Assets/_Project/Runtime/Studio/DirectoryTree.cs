using System;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class MapCatalog
    {
        private VisualElement dragSource;
        private Label dragLabel;
        private Action pressAction;
        private VisualElement highlight;
        private int dragPointer;
        private string highlightClass, priorNote;
        private Vector2 dragStart;
        private bool moved;

        private void DrawTree()
        {
            var offset = directory.scrollOffset;
            directory.Clear();
            Row(Examples, 0);
            Row(All, 0);
            Row(Inbox, 0);
            var top = new VisualElement { name = "top-level", userData = "" };
            top.AddToClassList("branch");
            top.AddToClassList("root-drop");
            var label = new Label(T("我的文件夹", "Folders"));
            label.AddToClassList("subtle");
            top.Add(label);
            directory.Add(top);
            if (folders == null) return;
            foreach (var f in folders.Children("")) Row(f.Id, 0);
            directory.scrollOffset = offset;
            var owner = page;
            var active = directory.Q("node-" + scope);
            if (active != null) active.schedule.Execute(() =>
            {
                if (page == owner && active.hierarchy.parent == directory.contentContainer)
                    directory.ScrollTo(active);
            });
        }

        private void Row(string id, int depth)
        {
            var folder = folders?.Find(id);
            var row = new VisualElement { name = "node-" + id, userData = id };
            row.AddToClassList("branch");
            row.EnableInClassList("chosen", scope == id);
            row.style.marginLeft = Mathf.Min(depth, 4) * 13;
            directory.Add(row);
            var owner = page;
            bool Current() => page == owner && row.hierarchy.parent == directory.contentContainer;
            bool expanded = !collapsed.Contains(id);
            bool children = folder != null && folders.Children(id).Any();
            Action toggle = null;
            if (children)
            {
                toggle = () =>
                {
                    if (!Current()) return;
                    if (expanded)
                    {
                        collapsed.Add(id);
                        if (Destination != "" && Destination != id && folders.Within(scope, id))
                        {
                            Browse(id, selected);
                            collapsed.Add(id);
                        }
                    }
                    else collapsed.Remove(id);
                    DrawTree();
                };
                var fold = new Button(toggle) { text = expanded ? "−" : "+", name = "fold-" + id };
                fold.AddToClassList("arrow");
                row.Add(fold);
            }
            void Choose()
            {
                if (Current()) Browse(id, scope == Examples || id == Examples ? null : selected);
            }
            var button = new Button(Choose) { name = "dir-" + id };
            if (folder != null && !children) button.style.marginLeft = 29;
            button.AddToClassList("branch-name");
            StudioArt.ButtonIcon(button, id == Examples ? "twinwake" : "open", ScopeTitle(id));
            var titleLabel = button.Q<Label>();
            titleLabel.enableRichText = false;
            titleLabel.AddToClassList("clip");
            row.Add(button);
            int count = id == Examples ? examples.Length : filenames.Count(n => Includes(id, n));
            var badge = new Label(count.ToString()) { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("branch-count");
            row.Add(badge);
            if (folder == null) return;
            button.tooltip = folders.Breadcrumb(id);
            Draggable(row, folder, null, null, Choose, toggle);
            if (expanded) foreach (var child in folders.Children(id)) Row(child.Id, depth + 1);
        }

        private void Highlight(VisualElement row = null, string style = null)
        {
            if (highlight != null) highlight.RemoveFromClassList(highlightClass);
            highlight = row;
            highlightClass = style;
            if (row != null) row.AddToClassList(style);
        }

        private void EndDrag()
        {
            var source = dragSource;
            dragSource = null;
            pressAction = null;
            Highlight();
            if (dragLabel != null) dragLabel.style.display = DisplayStyle.None;
            if (source == null) return;
            source.RemoveFromClassList("dragging");
            if (source.HasPointerCapture(dragPointer)) source.ReleasePointer(dragPointer);
            if (moved) Note(priorNote);
        }

        private Action DropAt(Vector2 point, MapFolders.Node source, StageDraft map, string key)
        {
            Highlight();
            // Use the visible row geometry even during capture and in the indentation gutter.
            var viewport = directory.contentViewport.worldBound;
            var rows = directory.contentContainer;
            if (!viewport.Contains(point) || rows.childCount == 0)
            {
                Note(T("拖到左侧目录，Esc 取消", "Drop in the library, Esc cancels"));
                return null;
            }
            var target = rows.Children().FirstOrDefault(row =>
                row.worldBound.yMin <= point.y && point.y < row.worldBound.yMax);
            bool bottom = point.y >= rows[rows.childCount - 1].worldBound.yMax;
            string id = target?.userData as string;
            if (bottom || id == All || id == "")
            {
                string last = folders.Children("").LastOrDefault()?.Id;
                if (source != null)
                {
                    Highlight(target ?? rows[rows.childCount - 1], bottom ? "after" : "into");
                    Note(T("移至顶层末尾", "Move to end of top level"));
                    return () =>
                    {
                        if (last != source.Id) folders.Move(source.Id, "", source.Name, last, true);
                        Browse(source.Id, selected);
                    };
                }
                id = Inbox;
                target ??= root.Q("node-" + Inbox);
            }
            if (id == null || id == Examples || (source != null && id == Inbox))
            {
                Note(T("拖到文件夹或「我的地图」", "Drop on a folder or My maps"));
                return null;
            }
            if (source == null)
            {
                string dest = id == Inbox ? "" : id;
                Highlight(target, "into");
                bool copy = scope == Examples;
                Note((copy ? T("复制到  ", "Copy to  ") : T("移动到  ", "Move to  ")) + FolderPath(dest));
                return () =>
                {
                    if (copy) CopyMap(map, dest, map.Title);
                    else MoveMap(key, dest);
                };
            }
            float ratio = (point.y - target.worldBound.yMin) / target.worldBound.height;
            var anchor = id != "" && (ratio < .30f || ratio > .70f) ? folders.Find(id) : null;
            string parent = anchor?.Parent ?? id;
            bool after = ratio > .70f;
            if (id == source.Id || folders.Within(parent, source.Id) ||
                folders.Children(parent).Any(f => f != source && string.Equals(f.Name, source.Name, StringComparison.OrdinalIgnoreCase)))
            {
                Highlight(target, "blocked");
                Note(T("不能移入自己、子目录或有同名文件夹的目录。", "Invalid parent or duplicate folder name."), true);
                return null;
            }
            Highlight(target, anchor == null ? "into" : after ? "after" : "before");
            Note(anchor == null ? T("移入  ", "Move into  ") + FolderPath(id)
                : (after ? T("移至此项之后  ", "Move after  ") : T("移至此项之前  ", "Move before  ")) + anchor.Name);
            return () =>
            {
                folders.Move(source.Id, parent, source.Name, anchor?.Id, after);
                Browse(source.Id, selected);
            };
        }

        private void ShowDragLabel(Vector2 point, string name)
        {
            if (dragLabel == null)
            {
                dragLabel = new Label { name = "drag-label", pickingMode = PickingMode.Ignore, enableRichText = false };
                dragLabel.AddToClassList("clip");
                root.Add(dragLabel);
            }
            var at = root.WorldToLocal(point);
            dragLabel.style.display = DisplayStyle.Flex;
            dragLabel.style.left = Mathf.Clamp(at.x + 20, 0, root.contentRect.width - 385);
            dragLabel.style.top = Mathf.Clamp(at.y + 20, 0, root.contentRect.height - 52);
            dragLabel.text = root.Q<Label>("home-note").text + "    ·    " + name;
        }

        // Capture the entire row, including the count and the space beside the disclosure.
        private void Draggable(VisualElement button, MapFolders.Node folder, StageDraft map, string key, Action tap, Action toggle = null)
        {
            var owner = page;
            button.RegisterCallback<PointerDownEvent>(e =>
            {
                if (page != owner || button.hierarchy.parent != (folder == null ? cards : directory).contentContainer ||
                    e.button != 0 || (dragSource != null && dragPointer != e.pointerId)) return;
                EndDrag();
                pressAction = toggle != null && e.target is Button arrow && arrow.ClassListContains("arrow") ? toggle : tap;
                dragSource = button;
                dragPointer = e.pointerId;
                dragStart = e.position;
                priorNote = root.Q<Label>("home-note").text;
                moved = false;
                button.CapturePointer(dragPointer);
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (dragSource != button || dragPointer != e.pointerId) return;
                if (Vector2.Distance(dragStart, e.position) >= 5) moved = true;
                if (moved)
                {
                    var rect = directory.contentViewport.worldBound;
                    if (rect.Contains(e.position))
                    {
                        int scroll = e.position.y < rect.yMin + 20 ? -1 : e.position.y > rect.yMax - 20 ? 1 : 0;
                        if (scroll != 0) directory.scrollOffset += Vector2.up * (scroll * 9);
                    }
                    button.AddToClassList("dragging");
                    DropAt(e.position, folder, map, key);
                    ShowDragLabel(e.position, folder?.Name ?? map.Title);
                }
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerUpEvent>(e =>
            {
                if (dragSource != button || dragPointer != e.pointerId || e.button != 0) return;
                e.StopImmediatePropagation();
                // Fast flicks can send down and up without an intervening move.
                moved |= Vector2.Distance(dragStart, e.position) >= 5;
                Action action = moved ? DropAt(e.position, folder, map, key)
                    : button.worldBound.Contains(e.position) ? pressAction : null;
                if (moved && action == null) priorNote = root.Q<Label>("home-note").text;
                EndDrag();
                if (action != null) Organize(action);
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerCaptureOutEvent>(e => { if (dragSource == button && e.pointerId == dragPointer) EndDrag(); });
            button.RegisterCallback<PointerCancelEvent>(e => { if (dragSource == button && e.pointerId == dragPointer) EndDrag(); });
        }
    }
}
