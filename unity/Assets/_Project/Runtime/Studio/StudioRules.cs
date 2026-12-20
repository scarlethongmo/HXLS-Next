using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal sealed partial class StudioDialogs
    {
        public void EditRules(DraftEditor editor, Action refresh, DraftProblem problem = null)
        {
            if (editor.Current.IsGrid) return;
            Show(T("初始余额与守方名册", "Starting balance and roster"));
            var rules = editor.Current.Rules;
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
                foreach (var unit in Roster.For(terrain))
                {
                    var toggle = new Toggle { name = "allow-" + unit.Id.Split(':')[1], text = DefenderName(unit) };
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
                    column.Add(toggle);
                }
            }
            Group(T("地面", "Ground"), SiteKind.Ground);
            Group(T("高台", "Platform"), SiteKind.Platform);
            Message(T("至少保留一种。自由试玩可任选顺序。教学需信标塔和决斗员，先部署信标塔。",
                "Keep at least one unit. Free play allows any order. Tutorials require Beacon and Duelist, in that order."));
            Body(error);

            void Submit(int amount, IEnumerable<string> ids)
            {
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
            }
        }

        private static string DefenderName(Defender unit)
        {
            if (unit == Roster.Snare) return T("迟滞陷阱", "Snare");
            if (unit == Roster.Guard) return T("决斗员", "Duelist");
            if (unit == Roster.Beacon) return T("信标塔", "Beacon");
            if (unit == Roster.Watch) return T("瞭望塔", "Watchtower");
            return unit.Id;
        }
    }
}
