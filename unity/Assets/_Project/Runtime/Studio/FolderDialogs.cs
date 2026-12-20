using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using Hxls.Content;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioDialogs
    {
        public void ChooseExample(StageDraft[] maps, Action<StageDraft> use)
        {
            Show(T("从示例复制", "Copy example"));
            foreach (var map in maps)
                Body(Card("example-" + map.Id, map, "", () => use(map)));
            ActionButton("cancel", T("取消", "Cancel"));
        }

        public void ConfirmEmpty(string name, Action remove)
        {
            Show(T("删除空文件夹？", "Delete empty folder?"));
            Message(name);
            ActionButton("cancel", T("取消", "Cancel"));
            ActionButton("delete-folder", T("确认删除", "Delete"), remove, "negative");
        }

        public void Organize(MapFolders folders, string id, string destination, string mapName,
            bool copyMap, Action<string,string> save, Action remove = null)
        {
            bool folder = mapName == null;
            Show(folder ? (id == null ? T("新建文件夹", "New folder") : T("管理文件夹", "Manage folder"))
                : copyMap ? T("复制到我的地图", "Copy to my maps") : T("移动地图", "Move map"));
            var field = new TextField { name = "folder-name", maxLength = folder ? 40 : StageDraft.MaxTitle };
            if (folder || copyMap)
            {
                Message(folder ? T("文件夹名称", "Folder name") : T("地图名称", "Map name"));
                field.value = folder ? folders.Find(id)?.Name ?? "" : mapName;
                Body(field);
            }
            else Message(mapName);
            Message(folder ? T("上级目录", "Parent folder") : T("保存位置", "Destination"));
            var picker = new ScrollView { name = "folder-options" };
            picker.AddToClassList("picker");
            Body(picker);
            var buttons = new Dictionary<string,Button>();
            void Option(string key, string caption)
            {
                var b = new Button { name = "into-" + key };
                var label = new Label(caption) { enableRichText = false, pickingMode = PickingMode.Ignore };
                label.AddToClassList("clip");
                b.Add(label);
                b.EnableInClassList("selected", destination == key);
                b.clicked += () =>
                {
                    buttons[destination].RemoveFromClassList("selected");
                    destination = key;
                    b.AddToClassList("selected");
                };
                picker.Add(b);
                buttons.Add(key, b);
            }
            Option("", folder ? T("顶层目录", "Top level") : T("未归档", "Unfiled"));
            foreach (var f in folders.Ordered())
                if (id == null || !folders.Within(f.Id, id)) Option(f.Id, folders.Breadcrumb(f.Id));
            picker.schedule.Execute(() => picker.ScrollTo(buttons[destination]));
            var error = new Label();
            error.AddToClassList("validation");
            Body(error);
            if (remove != null) ActionButton("remove-folder", T("删除", "Delete"), remove, "negative");
            ActionButton("cancel", T("取消", "Cancel"));
            var form = window;
            var apply = new Button(() =>
            {
                if (!CanSubmit(form)) return;
                string name = field.value?.Trim() ?? "";
                if ((folder || copyMap) && name.Length == 0)
                {
                    error.text = T("请输入名称。", "Enter a name.");
                    return;
                }
                if (folder)
                {
                    if (name.Contains("/") || name.Contains("\\"))
                    {
                        error.text = T("名称不能包含路径分隔符。", "Remove path separators.");
                        return;
                    }
                    foreach (var f in folders.Children(destination))
                        if (f.Id != id && string.Equals(name, f.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            error.text = T("该目录中已有同名文件夹。", "This folder name is taken.");
                            return;
                        }
                }
                Close();
                save(destination, name);
            }) { name = "apply-folder", text = folder ? T("确定", "OK") :
                copyMap ? T("复制", "Copy") : T("移动", "Move") };
            apply.AddToClassList("accent");
            actions.Add(apply);
            if (folder || copyMap) field.Focus();
        }
    }
}
