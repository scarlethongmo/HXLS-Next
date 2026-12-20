using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    internal static class BattlePrompts
    {
        public static string Road(Battle battle)
        {
            var net = battle.Map.Network;
            int groundCount = net.Sites.Count(s => s.Kind == SiteKind.Ground);
            int groundUnits = battle.DeploymentOrder.Count(slot => net.Sites[slot].Kind == SiteKind.Ground);
            int built = battle.DeploymentOrder.Count - groundUnits, platforms = net.Sites.Count - groundCount;
            bool hasTowers = LoadoutPanel.HasMatchingSite(battle, SiteKind.Platform);
            bool hasSite = hasTowers || LoadoutPanel.HasMatchingSite(battle, SiteKind.Ground);
            return battle.State switch
            {
                Phase.Planning when !hasSite => LoadoutPanel.NoMatchingSite,
                Phase.Planning when net.Plan.HasAir && hasTowers => T($"蓝色虚线是航线    ·    部署远程塔对空    {built}/{platforms}",
                    $"Blue dashes mark flights   ·   Towers cover air   {built}/{platforms}"),
                Phase.Planning => T($"选点后在右侧部署     ·     地面  {groundUnits}/{groundCount}    高台  {built}/{platforms}",
                    $"Select a site   ·   Ground  {groundUnits}/{groundCount}    Platforms  {built}/{platforms}"),
                Phase.Running => battle.IsPaused ? T("已暂停", "Paused") :
                    battle.Tick < battle.WaveStartTick ? T("正在集结下一波…", "The next wave is gathering…") :
                    T($"已出发  {battle.Spawned}      ·      拦截  {battle.Blocks} 次",
                        $"Launched  {battle.Spawned}      ·      Interceptions  {battle.Blocks}"),
                Phase.Victory => T($"防守成功      ·      拦截 {battle.Blocks} 次", $"Victory      ·      Interceptions  {battle.Blocks}"),
                _ when !hasSite => T("核心失守 · ", "Defeat · ") + LoadoutPanel.NoMatchingSite,
                _ when !hasTowers => T("核心失守", "Core offline"),
                _ when net.Plan.HasAir && built == 0 => T("核心失守     /     在航线附近用高台部署远程塔。", "Core offline    /    Use towers beside the flight path."),
                _ when groundCount == 0 => T("核心失守     /     尝试延长高台射程内的路线。", "Core offline    /    Extend the path inside beacon range."),
                _ => T("核心失守     /     试试另一种防守组合。", "Core offline    /    Try a different lineup.")
            };
        }
    }
}
