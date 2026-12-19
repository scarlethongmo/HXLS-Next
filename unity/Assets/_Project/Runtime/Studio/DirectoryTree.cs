using System;
using System.Linq;
using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private Button dragSource;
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
            var active = directory.Q("node-" + scope);
            if (active != null) active.schedule.Execute(() => directory.ScrollTo(active));
        }

        private void Row(string id, int depth)
        {
            var folder = folders?.Find(id);
            var row = new VisualElement { name = "node-" + id, userData = id };
            row.AddToClassList("branch");
            row.EnableInClassList("chosen", scope == id);
            row.style.marginLeft = Mathf.Min(depth, 4) * 13;
            directory.Add(row);
            bool expanded = !collapsed.Contains(id);
            bool children = folder != null && folders.Children(id).Any();
            if (children)
            {
                var fold = new Button(() =>
                {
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
                }) { text = expanded ? "−" : "+", name = "fold-" + id };
                fold.AddToClassList("arrow");
                row.Add(fold);
            }
            void Choose() => Browse(id, scope == Examples || id == Examples ? null : selected);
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
            Draggable(button, folder, null, null, Choose);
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
            Highlight();
            if (source == null) return;
            if (source.HasPointerCapture(dragPointer)) source.ReleasePointer(dragPointer);
            if (moved) Note(priorNote);
        }

        private Action DropAt(Vector2 point, MapFolders.Node source, StageDraft map, string key)
        {
            Highlight();
            var target = root.panel.Pick(point);
            while (target != null && !target.ClassListContains("branch")) target = target.parent;
            string id = target?.userData as string;
            if (id == null || id == Examples || id == All || (source == null ? id == "" : id == Inbox))
            {
                Note(T("拖到文件夹，或按 Esc 取消。", "Drop on a folder or press Esc to cancel."));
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
            var anchor = id != "" && (ratio < .26f || ratio > .74f) ? folders.Find(id) : null;
            string parent = anchor?.Parent ?? id;
            bool after = ratio > .74f;
            if (id == source.Id || folders.Within(parent, source.Id) ||
                folders.Children(parent).Any(f => f != source && string.Equals(f.Name, source.Name, StringComparison.OrdinalIgnoreCase)))
            {
                Highlight(target, "blocked");
                Note(T("不能移入自己、子目录或有同名文件夹的目录。", "Invalid parent or duplicate folder name."), true);
                return null;
            }
            Highlight(target, anchor == null ? "into" : after ? "after" : "before");
            Note(anchor == null ? T("移入  ", "Move into  ") + (id == "" ? T("顶层目录", "Top level") : FolderPath(id))
                : (after ? T("移至此项之后  ", "Move after  ") : T("移至此项之前  ", "Move before  ")) + anchor.Name);
            return () =>
            {
                folders.Move(source.Id, parent, source.Name, anchor?.Id, after);
                Browse(source.Id, selected);
            };
        }

        // Capture at press so releasing outside the source never clicks a different row.
        private void Draggable(Button button, MapFolders.Node folder, StageDraft map, string key, Action tap)
        {
            button.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || dragSource != null) return;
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
                if (Vector2.Distance(dragStart, e.position) >= 6) moved = true;
                if (moved)
                {
                    var rect = directory.contentViewport.worldBound;
                    if (rect.Contains(e.position))
                    {
                        int scroll = e.position.y < rect.yMin + 20 ? -1 : e.position.y > rect.yMax - 20 ? 1 : 0;
                        if (scroll != 0) directory.scrollOffset += Vector2.up * (scroll * 9);
                    }
                    DropAt(e.position, folder, map, key);
                }
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerUpEvent>(e =>
            {
                if (dragSource != button || dragPointer != e.pointerId || e.button != 0) return;
                e.StopImmediatePropagation();
                Action action = moved ? DropAt(e.position, folder, map, key)
                    : button.worldBound.Contains(e.position) ? tap : null;
                EndDrag();
                if (action != null) Organize(action);
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<PointerCaptureOutEvent>(e => { if (dragSource == button && e.pointerId == dragPointer) EndDrag(); });
            button.RegisterCallback<PointerCancelEvent>(e => { if (dragSource == button && e.pointerId == dragPointer) EndDrag(); });
        }
    }
}
