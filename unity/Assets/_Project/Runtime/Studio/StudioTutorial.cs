using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    public sealed partial class StageStudio
    {
        private void ConfigureTutorial(DraftProblem problem = null)
        {
            dialogs.EditTutorial(Editor, problem, RefreshConfiguration, () => SitePage(true), () =>
            {
                waveIndex = groupIndex = 0;
                PlanPage(true);
            });
        }
    }

    internal sealed partial class StudioDialogs
    {
        public void EditTutorial(DraftEditor editor, DraftProblem problem, Action refresh, Action sites, Action waves)
        {
            var draft = editor.Current;
            if (draft.IsGrid) return;
            var plan = draft.Tutorial;
            Show(T("基础防守教学", "Basic defense tutorial"), true);
            var owner = window;
            owner.AddToClassList("tutorial-window");
            var enable = new Toggle { name = "tutorial-enable", text = T("启用固定教学", "Enable fixed tutorial") };
            enable.SetValueWithoutNotify(plan != null);
            Body(enable);

            var columns = new VisualElement { name = "tutorial-columns" };
            Body(columns);
            var preview = new VisualElement { name = "tutorial-preview" };
            columns.Add(preview);
            var map = new VisualElement { name = "tutorial-map" };
            preview.Add(map);
            MapPosition? marker = null;
            RouteCanvas.Thumbnail(map, draft, () => marker);
            var location = new Label { name = "tutorial-location", enableRichText = false };
            preview.Add(location);
            var help = new Label { name = "tutorial-help", enableRichText = false };
            preview.Add(help);
            var form = new ScrollView(ScrollViewMode.Vertical)
            {
                name = "tutorial-fields", horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            columns.Add(form);

            var fields = new Dictionary<string, VisualElement>();
            void Line(string text, bool heading = false)
            {
                var label = new Label(text);
                label.AddToClassList(heading ? "tutorial-step" : "body");
                form.Add(label);
            }

            var points = draft.Network?.Points ?? draft.Sketch.Points;
            var entries = draft.Network?.Entrances ?? draft.Sketch.Entrances;
            int core = draft.Network?.Core ?? draft.Sketch.Core;
            string[] SiteIds(SiteKind kind) => draft.Sites.Where(s => s.Kind == kind).Select(s => s.Id).ToArray();

            // The first click on an imported invalid value clears it. Only a deliberate choice can replace it.
            Func<string> Anchor(string key, string caption, string id, string[] options, bool site = false)
            {
                var button = new Button { name = "tutorial-" + key };
                fields.Add("tutorial." + key, button);
                form.Add(button);
                MapPosition? position = null;
                string detail = "";
                void PointTo()
                {
                    marker = position;
                    location.text = caption + "\n" + detail;
                    map.MarkDirtyRepaint();
                }
                void Describe()
                {
                    int choice = Array.IndexOf(options, id);
                    bool invalid = id != null && choice < 0;
                    string value = T("未指定", "Unset");
                    position = null;
                    if (id != null)
                    {
                        value = invalid ? T("失效", "Invalid") : key == "entry"
                            ? ((char)('A' + choice)).ToString() : T("已选", "Selected");
                        if (site)
                        {
                            for (int i = 0; i < draft.Sites.Count; i++)
                            {
                                var target = draft.Sites[i];
                                if (target.Id != id) continue;
                                position = draft.SitePosition(i);
                                value += $" #{i + 1}";
                                if (target.OnRoad) value += $" · {100f * target.Along / DeploymentSite.AlongScale:0.##}%";
                                break;
                            }
                        }
                        else
                            foreach (var point in points)
                                if (point.Id == id) { position = point.Position; break; }
                    }
                    if (position is MapPosition at)
                        value += $"  ({at.X / (float)MapPosition.Scale:0.##}, {at.Y / (float)MapPosition.Scale:0.##})";
                    detail = invalid ? value + "\n" + id : value;
                    button.text = $"{caption}    {value}   ›";
                    button.EnableInClassList("invalid", invalid);
                }
                Describe();
                button.RegisterCallback<FocusInEvent>(_ => PointTo());
                button.clicked += () =>
                {
                    int index = id == null ? -1 : Array.IndexOf(options, id);
                    id = (id != null && index < 0) || index + 1 >= options.Length ? null : options[index + 1];
                    Describe();
                    PointTo();
                };
                return () => id;
            }

            TextField Note(string key, string value)
            {
                // UI Toolkit's maxLength counts UTF-16 units. Let the editor validate complete scalars.
                var input = new TextField { name = "tutorial-note-" + key, multiline = false };
                input.SetValueWithoutNotify(value ?? "");
                fields.Add("tutorial." + key, input);
                form.Add(input);
                return input;
            }

            Line(T("点击切换指向，可留空保存。说明可选，按原文显示。", "Click to cycle targets. Save with gaps. Notes are optional and literal."));
            Line(ProblemText.NoteAdvice);
            Line(T("01  确认目标 → 查看敌情 → 手动开始", "01  Confirm goal → read intel → start manually"), true);
            Line(T("重点入口只作提示，首波需从这里出兵。", "Focus only. Wave 1 must use this entry."));
            var entry = Anchor("entry", T("重点入口", "Focus entry"), plan?.EntryId, entries.Select(i => points[i].Id).ToArray());
            var targetCore = Anchor("core", T("核心", "Core"), plan?.CoreId, core < 0 ? Array.Empty<string>() : new[] { points[core].Id });
            var briefing = Note("briefing", plan?.Briefing);

            Line(T("02  只在指定高台部署信标塔", "02  Beacon on this platform only"), true);
            if (draft.Sketch?.AutomaticSites == true)
                Line(T("先到「部署点」采用推荐，再回来选择。", "Go to Sites → Use layout before selecting."));
            var platform = Anchor("platform", T("高台", "Platform"), plan?.PlatformSiteId, SiteIds(SiteKind.Platform), true);
            var beacon = Note("beacon", plan?.Beacon);

            Line(T("03  资金足够后，只在指定位部署决斗员", "03  Once funded, place Duelist only here"), true);
            Line(T("须有地面编队经过，空中路线不计。", "A ground group must pass this site. Flights do not count."));
            var ground = Anchor("ground", T("地面位", "Ground"), plan?.GroundSiteId, SiteIds(SiteKind.Ground), true);
            var guard = Note("guard", plan?.Guard);
            Line(T("04  确认该决斗员首次拦截，继续观察", "04  Confirm this Duelist’s first block and observe"), true);
            var block = Note("block", plan?.Block);
            Line(T("05  战后查看该决斗员，确认总结", "05  Inspect the same Duelist after battle and confirm"), true);
            var summary = Note("summary", plan?.Summary);

            void UpdateMode()
            {
                form.SetEnabled(enable.value);
                help.text = !enable.value
                    ? T("关闭后点应用将移除全部绑定和说明。", "Applying while off removes all targets and notes.")
                    : problem != null ? problem.FieldPath + "\n" + ProblemText.Advice(problem.Code)
                    : T($"名册需信标塔和决斗员，初始余额至少 {TutorialPlan.MinimumOpeningBalance}。应用后点「检查」定位问题。",
                        $"Include Beacon and Duelist. Start with at least {TutorialPlan.MinimumOpeningBalance}. Apply, then use Check to locate issues.");
            }
            enable.RegisterValueChangedCallback(_ => UpdateMode());
            UpdateMode();
            void FocusField(string path)
            {
                foreach (var pair in fields) pair.Value.EnableInClassList("repair-target", pair.Key == path);
                var field = fields[path];
                field.Focus();
                form.schedule.Execute(() => form.ScrollTo(field));
            }
            if (problem != null) FocusField(problem.FieldPath);
            else if (enable.value) fields["tutorial.entry"].Focus();
            else enable.Focus();

            void Apply(Action next)
            {
                if (!CanSubmit(owner, editor, draft)) return;
                string invalid = null;
                var result = enable.value
                    ? editor.SetTutorial(entry(), targetCore(), platform(), ground(), briefing.value,
                        beacon.value, guard.value, block.value, summary.value, out invalid)
                    : editor.ClearTutorial();
                if (result != TutorialEditIssue.None)
                {
                    help.text = invalid + "\n" + (result == TutorialEditIssue.InvalidNote
                        ? ProblemText.NoteAdvice : ProblemText.Advice(DraftProblemCode.InvalidData));
                    if (invalid != null) FocusField(invalid);
                    return;
                }
                Close();
                refresh();
                next?.Invoke();
            }

            actions.Add(new Button(() => Apply(sites)) { name = "tutorial-sites", text = T("应用并去部署点", "Apply & open Sites") });
            if (draft.Plan != null)
                actions.Add(new Button(() => Apply(waves)) { name = "tutorial-waves", text = T("应用并去编排", "Apply & open Plan") });
            ActionButton("cancel", T("取消", "Cancel"));
            var apply = new Button(() => Apply(null)) { name = "tutorial-apply", text = T("应用", "Apply") };
            apply.AddToClassList("accent");
            actions.Add(apply);
        }
    }
}
