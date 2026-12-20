using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StageStudio
    {
        private void ConfigureTriggers()
        {
            if (canvas.Tracing || Editor.Current.IsGrid) return;
            lanes.Cancel();
            dialogs.EditTriggers(Editor, RefreshConfiguration);
        }
    }

    internal sealed partial class StudioDialogs
    {
        private Button restoreFocus;
        // Use the same overlay, shortcut lock and close path as the other
        // editors. A detached workbench never owns the live draft.
        private VisualElement FullPage(string name, Button opener)
        {
            OpenOverlay();
            restoreFocus = opener;
            var host = new VisualElement { name = name };
            host.style.position = Position.Absolute;
            host.style.top = host.style.bottom = host.style.left = host.style.right = 0;
            overlay.Add(host);
            return host;
        }

        public void ShowUnitLibrary()
        {
            var host = FullPage("unit-library", catalog.Q<Button>("home-units"));
            new UnitLibraryPanel(host, () => { if (host.parent == overlay) Close(); }, library.Packs.Catalog);
        }

        public void EditTriggers(DraftEditor editor, Action refresh)
        {
            var draft = editor.Current;
            var rows = draft.Triggers.Select(rule => new TriggerRow
            {
                Id = rule.Id, Event = rule.Event.ToString(), SiteId = rule.SiteId, Text = rule.Text,
                Pause = rule.Pause, Highlight = rule.Highlight
            }).ToArray();
            var host = FullPage("trigger-editor", workspace.Q<Button>("stage-triggers"));

            string Apply(IReadOnlyList<TriggerRow> edited)
            {
                if (host.parent != overlay || draft != editor.Current)
                    return T("地图已变化，请重新打开触发器。", "The map changed. Open the trigger editor again.");
                var next = new List<TriggerRule>(edited.Count);
                string invalid;
                try
                {
                    foreach (var row in edited)
                    {
                        if (!Enum.TryParse(row.Event, out TriggerEvent kind) || kind.ToString() != row.Event ||
                            !Enum.IsDefined(typeof(TriggerEvent), kind))
                            return T("请选择有效的事件。", "Choose an event.");
                        next.Add(new TriggerRule(row.Id, kind, row.SiteId, row.Text, row.Pause, row.Highlight));
                    }
                    if (!editor.SetTriggers(next, out invalid))
                        return T($"请检查规则字段 {invalid}", $"Check the rule field {invalid}");
                }
                catch (ArgumentException)
                {
                    return T("请检查标识、站位条件和提示文本。", "Check the ID, site condition and hint text.");
                }
                Close();
                refresh();
                return null;
            }

            new TriggerWorkbench(host, draft, rows, Apply, () => { if (host.parent == overlay) Close(); });
        }
    }
}
