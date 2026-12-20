using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed class TriggerRow
    {
        internal string Id, Event, SiteId, Text;
        internal bool Pause, Highlight;

        internal TriggerRow Copy() => (TriggerRow)MemberwiseClone();
    }

    internal sealed class TriggerWorkbench
    {
        private const int Limit = 16;
        private static readonly string[] Events = { "Started", "Deployed", "Hit", "Blocked", "Income", "Spawned" };
        private readonly StageDraft draft;
        private readonly List<TriggerRow> rows;
        private readonly Func<IReadOnlyList<TriggerRow>, string> apply;
        private readonly ScrollView list, sites, form, feedback;
        private readonly VisualElement map;
        private readonly Label count, location, condition, message, preview, empty;
        private readonly TextField id, note;
        private readonly Toggle pause, highlight;
        private readonly Button add, up, down, remove, any;
        private readonly List<Button> events = new List<Button>();
        private int index;
        private MapPosition? marker;
        private VisualElement problem;
        private TriggerRow Current => rows[index];

        internal TriggerWorkbench(VisualElement host, StageDraft draft, IReadOnlyList<TriggerRow> rows,
            Func<IReadOnlyList<TriggerRow>, string> apply, Action cancel)
        {
            this.draft = draft;
            this.rows = rows.Select(row => row.Copy()).ToList();
            this.apply = apply;

            var root = Add(host, new VisualElement(), "root");
            root.AddToClassList("studio");
            var header = Add(root, new VisualElement(), "bar");
            Add(header, new Label(T("触发器", "Triggers")), "title");
            Add(header, new Label(T("按列表顺序执行，每条规则每局只在首次匹配时生效。",
                "Rules run in order, once per battle on the first match.")), "hint");

            var body = Add(root, new VisualElement(), "body");
            var left = Add(body, new VisualElement(), "panel");
            left.AddToClassList("tw46-left");
            count = Add(left, new Label(), "heading", "count");
            add = Command(left, "add", T("+  新增规则", "+  Add rule"), NewRule);
            list = Scroll(left, "rules");
            var moves = Add(left, new VisualElement(), "row");
            up = Command(moves, "up", T("上移", "Up"), () => Move(-1));
            down = Command(moves, "down", T("下移", "Down"), () => Move(1));
            remove = Command(left, "delete", T("删除规则", "Delete rule"), Delete);
            remove.AddToClassList("tw46-delete");

            var middle = Add(body, new VisualElement(), "panel");
            middle.AddToClassList("tw46-middle");
            Add(middle, new Label(T("站位定位", "Site locator")), "heading");
            map = Add(middle, new VisualElement(), "map");
            RouteCanvas.Thumbnail(map, draft, () => marker);
            location = Add(middle, new Label(), "location");
            sites = Scroll(middle, "sites");
            for (int i = 0; i < draft.Sites.Count; i++)
            {
                var site = draft.Sites[i];
                var button = Command(sites, "site-" + i, $"{SiteName(i)}   {site.Id}", () => SetSite(site.Id));
                button.AddToClassList("tw46-item");
                button.tooltip = site.Id;
            }

            var right = Add(body, new VisualElement(), "panel");
            right.AddToClassList("tw46-right");
            empty = Add(right, new Label(T("新增规则后，在这里设置事件、条件和动作。",
                "Add a rule to set its event, condition and actions.")), "hint");
            form = Scroll(right, "form");
            Add(form, new Label(T("规则 ID", "Rule ID")), "heading");
            id = Add(form, new TextField(), "input", "id");
            id.RegisterValueChangedCallback(e =>
            {
                Current.Id = e.newValue;
                UpdateCaption();
                ClearError();
            });
            Add(form, new Label(T("01   事件", "01   Event")), "heading");
            VisualElement pair = null;
            foreach (string kind in Events)
            {
                if (events.Count % 2 == 0) pair = Add(form, new VisualElement(), "row");
                events.Add(Command(pair, "event-" + kind, EventName(kind), () => SetEvent(kind)));
            }
            Add(form, new Label(T("02   条件 · 守方站位", "02   Condition · Defender site")), "heading");
            condition = Add(form, new Label(), "hint", "condition");
            any = Command(form, "any", T("不限站位", "Any site"), () => SetSite(null));
            Add(form, new Label(T("03   动作 · 显示说明", "03   Action · Show message")), "heading");
            note = Add(form, new TextField(), "input", "text");
            note.RegisterValueChangedCallback(e =>
            {
                Current.Text = e.newValue;
                UpdatePreview();
                ClearError();
            });
            preview = Add(form, new Label(), "hint", "preview");
            pause = Add(form, new Toggle { text = T("暂停并等待确认", "Pause for confirmation") }, "toggle", "pause");
            highlight = Add(form, new Toggle { text = T("高亮来源站位", "Highlight source site") }, "toggle", "highlight");
            pause.RegisterValueChangedCallback(e => { Current.Pause = e.newValue; ClearError(); });
            highlight.RegisterValueChangedCallback(e => { Current.Highlight = e.newValue; ClearError(); });

            var footer = Add(root, new VisualElement(), "bar");
            feedback = Scroll(footer, "feedback");
            message = Add(feedback, new Label(), "hint", "message");
            Command(footer, "cancel", T("取消", "Cancel"), cancel);
            Command(footer, "apply", T("全部应用", "Apply all"), Apply).AddToClassList("tw46-apply");
            Rebuild(0);
        }

        private static TElement Add<TElement>(VisualElement parent, TElement element, string style, string name = null)
            where TElement : VisualElement
        {
            element.AddToClassList("tw46-" + style);
            element.name = "tw46-" + (name ?? style);
            if (element is TextElement text) text.enableRichText = false;
            parent.Add(element);
            return element;
        }

        private static Button Command(VisualElement parent, string name, string caption, Action action) =>
            Add(parent, new Button(action) { text = caption }, "button", name);

        private static ScrollView Scroll(VisualElement parent, string name) =>
            Add(parent, new ScrollView(ScrollViewMode.Vertical)
                { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "scroll", name);

        private static string EventName(string kind) => kind switch
        {
            "Started" => T("开战成功", "Battle started"),
            "Deployed" => T("部署已成交", "Unit deployed"),
            "Hit" => T("造成实际伤害", "Damage dealt"),
            "Blocked" => T("开始拦截", "Block started"),
            "Income" => T("收入入账", "Income received"),
            "Spawned" => T("敌人生成", "Enemy spawned"),
            _ => T("未知事件", "Unknown event")
        };

        private string SiteName(int i) => $"#{i + 1}  " + (draft.Sites[i].Kind == SiteKind.Ground
            ? T("地面位", "Ground") : T("高台", "Platform"));

        private void NewRule()
        {
            int n = 1;
            while (rows.Any(row => row.Id == "rule-" + n)) n++;
            rows.Add(new TriggerRow { Id = "rule-" + n, Event = "Started", Text = "" });
            Rebuild(rows.Count - 1);
            note.Focus();
        }

        private void Move(int delta)
        {
            int next = index + delta;
            (rows[index], rows[next]) = (rows[next], rows[index]);
            Rebuild(next);
        }

        private void Delete()
        {
            rows.RemoveAt(index);
            Rebuild(Math.Min(index, rows.Count - 1));
        }

        private void Rebuild(int selected)
        {
            list.Clear();
            count.text = T("规则", "Rules") + $"   {rows.Count} / {Limit}";
            add.SetEnabled(rows.Count < Limit);
            remove.SetEnabled(rows.Count > 0);
            for (int i = 0; i < rows.Count; i++)
            {
                int slot = i;
                var button = Command(list, "rule-" + i, Caption(i), () => Select(slot));
                button.AddToClassList("tw46-item");
                button.tooltip = rows[i].Id;
            }
            Select(rows.Count == 0 ? -1 : selected);
        }

        private string Caption(int i) => $"{i + 1:00}   {rows[i].Id}\n{EventName(rows[i].Event)}";

        private void UpdateCaption()
        {
            var button = (Button)list.contentContainer[index];
            button.text = Caption(index);
            button.tooltip = Current.Id;
        }

        private void Select(int selected)
        {
            ClearError();
            index = selected;
            up.SetEnabled(index > 0);
            down.SetEnabled(index >= 0 && index + 1 < rows.Count);
            empty.style.display = index < 0 ? DisplayStyle.Flex : DisplayStyle.None;
            form.style.display = index < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < rows.Count; i++)
                list.contentContainer[i].EnableInClassList("tw46-chosen", i == index);
            if (index >= 0)
            {
                Reveal(list, list.contentContainer[index]);
                id.SetValueWithoutNotify(Current.Id ?? "");
                note.SetValueWithoutNotify(Current.Text ?? "");
                pause.SetValueWithoutNotify(Current.Pause);
                UpdatePreview();
            }
            UpdateCondition();
        }

        private static void Reveal(ScrollView scroll, VisualElement target)
        {
            scroll.schedule.Execute(() =>
            {
                if (scroll.Contains(target)) scroll.ScrollTo(target);
            });
        }

        private static bool Filters(string kind) => kind is "Deployed" or "Hit" or "Blocked";

        private int FindSite(string siteId)
        {
            for (int i = 0; i < draft.Sites.Count; i++)
                if (draft.Sites[i].Id == siteId) return i;
            return -1;
        }

        private void SetEvent(string kind)
        {
            Current.Event = kind;
            UpdateCaption();
            int site = FindSite(Current.SiteId);
            if (!Filters(kind) || (kind == "Blocked" && site >= 0 && draft.Sites[site].Kind != SiteKind.Ground))
                SetSite(null);
            else
                SetSite(Current.SiteId);
        }

        private void SetSite(string siteId)
        {
            ClearError();
            Current.SiteId = siteId;
            if (siteId == null) Current.Highlight = false;
            UpdateCondition();
        }

        private void UpdateCondition()
        {
            var row = index < 0 ? null : Current;
            bool filter = Filters(row?.Event);
            bool ground = row?.Event == "Blocked";
            int site = FindSite(row?.SiteId);
            for (int i = 0; i < events.Count; i++)
                events[i].EnableInClassList("tw46-chosen", Events[i] == row?.Event);
            for (int i = 0; i < draft.Sites.Count; i++)
            {
                var choice = sites.contentContainer[i];
                choice.SetEnabled(filter && (!ground || draft.Sites[i].Kind == SiteKind.Ground));
                choice.EnableInClassList("tw46-chosen", i == site);
            }
            marker = site < 0 ? (MapPosition?)null : draft.SitePosition(site);
            map.MarkDirtyRepaint();
            if (marker is MapPosition at)
            {
                location.text = $"{SiteName(site)}   ({at.X / (float)MapPosition.Scale:0.##}, {at.Y / (float)MapPosition.Scale:0.##})";
                Reveal(sites, sites.contentContainer[site]);
            }
            else location.text = draft.Sites.Count == 0
                ? T("暂无手动站位。请先到「部署点」设置。", "No authored sites. Set them in Sites first.")
                : !filter ? T("部署、伤害或拦截事件可指定站位。", "Choose deployment, damage or block to filter by site.")
                : ground ? T("选择一个地面位。", "Select a ground site.")
                : T("选择一个守方站位。", "Select a defender site.");
            condition.text = row?.SiteId != null
                ? (site < 0 ? T("失效站位", "Missing site") : SiteName(site)) + "   " + row.SiteId
                : filter ? T("可在地图下方选择站位。", "Choose a site below the map.")
                : T("此事件不筛选站位。", "No site filter for this event.");
            any.SetEnabled(filter || row?.SiteId != null);
            any.EnableInClassList("tw46-chosen", filter && row.SiteId == null);
            highlight.SetValueWithoutNotify(row?.Highlight == true);
            highlight.SetEnabled((filter && site >= 0) || row?.Highlight == true);
        }

        // TextField.maxLength counts UTF-16 units. Keep the entire input available for correction.
        private static int Length(string text)
        {
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsSurrogatePair(text, i)) i++;
                else if (char.IsSurrogate(text[i]) || char.IsControl(text[i])) return -1;
                count++;
            }
            return count;
        }

        private void UpdatePreview()
        {
            string text = Current.Text ?? "";
            int length = Length(text);
            preview.text = length < 0 ? T("含无效字符", "Invalid character") : $"{length} / 64   {text}";
        }

        private void ClearError()
        {
            problem?.RemoveFromClassList("tw46-error");
            problem = null;
            message.RemoveFromClassList("tw46-error");
            message.text = T("一次应用全部规则，取消会放弃本次编辑。", "Apply the whole list or cancel to discard edits.");
        }

        private void Error(int slot, string field, string reason)
        {
            if (slot >= 0 && slot < rows.Count)
            {
                Select(slot);
                problem = field switch
                {
                    "id" => id, "event" => events[0], "siteId" or "site" => any,
                    "pause" => pause, "highlight" => highlight, "text" => note, _ => null
                };
                if (problem != null)
                {
                    problem.AddToClassList("tw46-error");
                    problem.Focus();
                    Reveal(form, problem);
                }
                reason = $"#{slot + 1}   {reason}";
            }
            message.AddToClassList("tw46-error");
            message.text = reason;
            feedback.verticalScroller.value = 0;
        }

        private void Apply()
        {
            ClearError();
            if (rows.Count > Limit)
            {
                Error(Limit, null, T($"每张地图最多 {Limit} 条规则，请删除多余规则。",
                    $"Remove extra rules. Each map supports up to {Limit}."));
                return;
            }
            var ids = new HashSet<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                int site = FindSite(row.SiteId);
                if (!Regex.IsMatch(row.Id ?? "", @"\A[a-z][a-z0-9_-]{0,31}\z"))
                    Error(i, "id", T("ID 须以小写字母开头，仅用 a–z、0–9、_、-，最多 32 位。",
                        "Start the ID with a–z. Use only a–z, 0–9, _ or - (32 max)."));
                else if (!ids.Add(row.Id))
                    Error(i, "id", T("规则 ID 重复。", "Use a unique rule ID."));
                else if (!Events.Contains(row.Event))
                    Error(i, "event", T("请选择事件。", "Choose an event."));
                else if (row.SiteId != null && !Filters(row.Event))
                    Error(i, "siteId", T("请清除站位条件。", "Clear the site filter."));
                else if (row.Event == "Blocked" && site >= 0 &&
                    draft.Sites[site].Kind != SiteKind.Ground)
                    Error(i, "siteId", T("拦截只可指定地面位。", "Blocking requires a ground site."));
                else if (row.Highlight && row.SiteId == null)
                    Error(i, "highlight", T("请指定站位或关闭高亮。", "Select a site or turn off highlighting."));
                else if (string.IsNullOrWhiteSpace(row.Text) || Length(row.Text) is < 1 or > 64)
                    Error(i, "text", T("请填写 1–64 个字符的说明，不可全为空白或含控制字符。",
                        "Enter 1–64 characters. Avoid blank messages and control characters."));
                else continue;
                return;
            }

            // A host may retain the batch even on rejection. Keep the editable copies private.
            string error = apply(rows.Select(row => row.Copy()).ToArray());
            if (error == null) return;
            var path = Regex.Match(error, @"triggers\[([0-9]+)\](?:\.([a-zA-Z]+))?");
            int slot = int.TryParse(path.Groups[1].Value, out int n) ? n : -1;
            Error(slot, path.Groups[2].Value, error);
        }
    }
}
