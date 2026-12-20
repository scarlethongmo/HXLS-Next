using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hxls.Content;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioDialogs
    {
        public void EditRules(DraftEditor editor, Action refresh, DraftProblem problem = null)
        {
            if (editor.Current.IsGrid) return;
            var catalog = editor.Current.Catalog;
            bool expanded = catalog.Defenders.Count > UnitCatalog.BuiltIn.Defenders.Count;
            Show(T("初始余额与守方名册", "Starting balance and roster"), expanded);
            restoreFocus = workspace.Q<Button>("stage-rules");
            var form = window;
            var draft = editor.Current;
            var rules = draft.Rules;
            var row = new VisualElement();
            row.AddToClassList("section-head");
            var caption = new Label(T($"初始余额  (0–{StageRules.MaxInitialBalance})",
                $"Starting balance  (0–{StageRules.MaxInitialBalance})"));
            caption.AddToClassList("spacer");
            row.Add(caption);
            // Keep invalid input visible for correction instead of clamping it on blur.
            var balance = new TextField { name = "initial-balance" };
            balance.SetValueWithoutNotify(rules.InitialBalance.ToString(CultureInfo.InvariantCulture));
            row.Add(balance);
            Body(row);

            var groups = new VisualElement { name = "rule-options" };
            groups.AddToClassList("section-head");
            groups.EnableInClassList("pack-roster", expanded);
            Body(groups);
            var choices = new Dictionary<string, Toggle>();
            var error = new Label { name = "rules-error" };
            string minimum = T("至少保留一种守方。", "Keep at least one defender selected.");
            void Group(string title, SiteKind terrain)
            {
                var column = new VisualElement();
                column.AddToClassList("terrain");
                column.Add(new Label(title));
                groups.Add(column);
                var list = column;
                if (expanded)
                {
                    list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                    column.Add(list);
                }
                foreach (var unit in catalog.Defenders.Where(d => d.Terrain == terrain))
                {
                    // Only the original UI names are short. All stored selections use the complete ID.
                    string key = UnitCatalog.BuiltIn.TryGetDefender(unit.Id, out _) ? unit.Id.Substring("base:".Length) : unit.Id;
                    string titleText = T(unit.NameZh, unit.NameEn);
                    var toggle = new Toggle
                    {
                        name = "allow-" + key,
                        text = expanded ? titleText + T($"  ·  {unit.Price} 点", $"  ·  Cost {unit.Price}") + "\n" + unit.Id : titleText
                    };
                    var label = toggle.Q<Label>();
                    label.enableRichText = label.parseEscapeSequences = false;
                    toggle.SetValueWithoutNotify(rules.Allows(unit.Id));
                    choices.Add(unit.Id, toggle);
                    toggle.RegisterValueChangedCallback(change =>
                    {
                        if (!change.newValue && !choices.Values.Any(t => t.value))
                        {
                            toggle.SetValueWithoutNotify(true);
                            error.text = minimum;
                        }
                        else error.text = "";
                    });
                    list.Add(toggle);
                }
            }
            Group(T("地面", "Ground"), SiteKind.Ground);
            Group(T("高台", "Platform"), SiteKind.Platform);
            Message(T("至少保留一种。自由试玩可任选顺序。教学需信标塔和决斗员，先部署信标塔。",
                "Keep at least one unit. Free play allows any order. Tutorials require Beacon and Duelist, in that order."));
            Body(error);

            void Submit(int amount, IEnumerable<string> ids)
            {
                if (!CanSubmit(form, editor, draft)) return;
                var issue = editor.SetRules(amount, ids);
                if (issue != StageRuleIssue.None)
                {
                    error.text = issue switch
                    {
                        StageRuleIssue.InvalidBalance => ProblemText.BalanceAdvice,
                        StageRuleIssue.EmptyRoster => minimum,
                        StageRuleIssue.Unavailable => T("仅路网关卡支持该设置。", "Only road maps support these settings."),
                        StageRuleIssue.DuplicateDefender => T("请移除重复的守方。", "Remove duplicate defenders."),
                        _ => ProblemText.Advice(DraftProblemCode.UnknownDefender)
                    };
                    return;
                }
                Close();
                refresh();
            }

            actions.Add(new Button(() => Submit(StageRules.Default.InitialBalance, StageRules.Default.DefenderIds))
                { name = "rules-default", text = T("恢复默认", "Restore defaults") });
            ActionButton("cancel", T("取消", "Cancel"));
            var apply = new Button(() =>
            {
                if (!int.TryParse(balance.value, NumberStyles.None, CultureInfo.InvariantCulture, out int amount))
                {
                    error.text = ProblemText.BalanceAdvice;
                    return;
                }
                Submit(amount, choices.Where(pair => pair.Value.value).Select(pair => pair.Key));
            }) { name = "rules-apply", text = T("确认", "Apply") };
            apply.AddToClassList("accent");
            actions.Add(apply);
            if (problem != null)
            {
                error.text = ProblemText.Advice(problem.Code);
                VisualElement target = problem.Code == DraftProblemCode.TutorialBalance
                    ? balance : choices[problem.ReferenceId];
                target.AddToClassList("repair-target");
                target.Focus();
                var scroll = target.GetFirstAncestorOfType<ScrollView>();
                if (scroll != null) target.schedule.Execute(() => scroll.ScrollTo(target));
            }
        }
    }
}
