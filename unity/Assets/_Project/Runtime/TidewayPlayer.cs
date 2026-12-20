using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Player
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class TidewayPlayer : MonoBehaviour
    {
        [SerializeField] private TextAsset stage;
        [SerializeField] private TextAsset twinwake;
        [SerializeField] private TextAsset prism, lantern, tidegate, bellport, breakwater, skyreach, moonhook, quayDrill;
        [SerializeField] private Material surface;
        [SerializeField] private Camera view;
        private Battle battle, suspended;
        private BoardView board;
        private LoadoutPanel loadout;
        private Label readout, prompt, income;
        private VisualElement incomeFill;
        private int gridHover = -1;
        private Button play, workshop, pace;
        private int multiplier = 1;
        private VisualElement hud;
        private double debt, suspendedDebt;
        private bool deploymentsChanged;
        private bool smoke, studioSmoke;
        private enum QuitState { Idle, Queued, Exiting }
        private QuitState quitState;
        private int enteredFrame;
        private RenderTexture preview;
        private Font interfaceFont;

        internal StageStudio Studio { get; private set; }
        internal Battle ActiveBattle => battle;
        private bool InTrial => suspended != null;

        private void Start()
        {
            Application.targetFrameRate = 60;
            var args = Environment.GetCommandLineArgs();
            smoke = args.Contains("-hxlsSmoke");
            studioSmoke = args.Contains("-hxlsStudioSmoke");
            if (smoke || studioSmoke) Application.runInBackground = true;
            var document = GetComponent<UIDocument>();
            if ((smoke || studioSmoke) && args.Contains("-hxlsPreview"))
            {
                // Hidden windows may not have a readable back buffer.
                preview = new RenderTexture(Screen.width, Screen.height, 24);
                view.enabled = false;
                view.targetTexture = preview;
                document.panelSettings.targetTexture = preview;
            }

            var root = document.rootVisualElement;
            interfaceFont = PlayerText.Configure(root, args.Contains("-hxlsEnglish"));
            hud = root.Q("battle");
            hud.RegisterCallback<GeometryChangedEvent>(evt =>
                hud.EnableInClassList("compact", evt.newRect.width < 1100));
            loadout = new LoadoutPanel(hud, SyncTrade);
            income = hud.Q<Label>("income");
            incomeFill = hud.Q("income-fill");
            readout = hud.Q<Label>("readout");
            prompt = hud.Q<Label>("prompt");
            play = hud.Q<Button>("start");
            play.clicked += StartOrPause;
            var reset = hud.Q<Button>("reset");
            reset.text = T("重置   R", "Reset   R");
            reset.clicked += ResetStage;
            workshop = hud.Q<Button>("workshop");
            workshop.clicked += OpenStudio;
            pace = hud.Q<Button>("pace");
            pace.clicked += () =>
            {
                multiplier = multiplier == 4 ? 1 : multiplier * 2;
                Refresh();
            };

            var sample = StageDraft.Parse(stage.text);
            string storage = studioSmoke ? Path.Combine(Application.temporaryCachePath,
                "hx-studio-" + Guid.NewGuid().ToString("N")) : Application.persistentDataPath;
            var library = new DraftLibrary(storage, Path.GetDirectoryName(Application.dataPath));
            Studio = new StageStudio(root.Q("studio"), sample, StageDraft.Parse(twinwake.text),
                StageDraft.Parse(prism.text), library, ResumeGame, StartTrial,
                StageDraft.Parse(lantern.text), StageDraft.Parse(tidegate.text), StageDraft.Parse(bellport.text),
                StageDraft.Parse(breakwater.text), StageDraft.Parse(skyreach.text), StageDraft.Parse(moonhook.text),
                StageDraft.Parse(quayDrill.text));
            Attach(new Battle(new Stage(sample)));
            if (studioSmoke)
                StartCoroutine(new StudioSmoke(this, root, library, preview != null).Run());
            else if (smoke)
            {
                battle.ToggleTower(21);
                battle.ToggleTower(24);
                SyncTrade();
                StartOrPause();
            }
            else if (!Application.isEditor) Application.wantsToQuit += WantsToQuit;
        }

        // On Windows, accepting WM_CLOSE inline can crash Unity 6000.3.30f1 in
        // PlatformAccessibilityManager::NotifyUIADestroy. Exit from the player loop instead.
        internal bool WantsToQuit()
        {
            if (quitState == QuitState.Exiting) return true;
            if (quitState == QuitState.Idle && Studio.CanQuit(OpenStudio, QueueQuit)) QueueQuit();
            return false;
        }

        private void QueueQuit()
        {
            quitState = QuitState.Queued;
            // A close request may arrive after the window has lost focus.
            Application.runInBackground = true;
        }

        private void OpenStudio()
        {
            if (InTrial)
            {
                var original = suspended;
                suspended = null;
                multiplier = 1;
                Attach(original, suspendedDebt);
            }
            hud.style.display = DisplayStyle.None;
            board.SetVisible(false);
            Studio.Show();
        }

        private void StartTrial(Stage map)
        {
            suspended = battle;
            suspendedDebt = debt;
            Attach(new Battle(map));
            ResumeGame();
        }

        private void ResumeGame()
        {
            hud.style.display = DisplayStyle.Flex;
            board.SetVisible(true);
            enteredFrame = Time.frameCount;
            Refresh();
        }

        private void ResetStage() => Attach(new Battle(battle.Map));

        private void Attach(Battle game, double remainder = 0)
        {
            if (board != null)
            {
                battle.DeploymentChanged -= OnDeploymentChanged;
                board.Dispose();
            }
            battle = game;
            gridHover = -1;
            enteredFrame = Time.frameCount;
            board = new BoardView(battle, surface, view, hud.Q("combat-overlay"));
            board.SyncDeployments();
            battle.DeploymentChanged += OnDeploymentChanged;
            deploymentsChanged = false;
            debt = remainder;
            Refresh();
        }

        private void OnDeploymentChanged(DeploymentChange change, Deployment previous, Deployment current)
        {
            deploymentsChanged = true;
            if (change == DeploymentChange.Destroyed) loadout.Lost(previous.Slot);
        }

        private void SyncTrade()
        {
            deploymentsChanged = false;
            board.SyncDeployments();
            Refresh();
        }

        private bool Trading => battle.State == Phase.Planning || battle.State == Phase.Running;

        private void ShowIncome()
        {
            float left = battle.NextIncomeTick - battle.Tick;
            incomeFill.style.width = Length.Percent(100 * (1 - left / BattleEconomy.IncomeInterval));
        }

        private void StartOrPause()
        {
            if (battle.State == Phase.Planning) battle.Start();
            else if (battle.State == Phase.Running) battle.SetPaused(!battle.IsPaused);
            else { ResetStage(); return; }
            Refresh();
        }

        private void Refresh()
        {
            loadout.Refresh(battle);
            string rate = $"+{BattleEconomy.IncomeAmount} / {BattleEconomy.IncomeInterval / (float)Battle.TickRate:0.##}";
            income.text = !Trading ? T("已结算", "Final balance")
                : battle.Balance == BattleEconomy.BalanceCap ? T("已达上限", "At capacity")
                : rate + T(" 秒", " s") + (battle.State == Phase.Planning ? T(" · 开战后", " · in battle")
                    : battle.IsPaused ? T(" · 暂停", " · paused") : T(" · 模拟时间", " · game time"));
            ShowIncome();
            hud.Q<Label>("title").text = battle.Map.Title;
            hud.Q<Label>("mode").text = InTrial ? T("关卡工坊    /    试玩", "STAGE STUDIO   /   PLAYTEST") : "HXLS   /   NEXT      +      01";
            workshop.text = !InTrial ? T("关卡工坊", "Stage Studio") : Studio.InCatalog
                ? T("返回工坊   Esc", "Back to studio   Esc") : T("返回编辑   Esc", "Back to editor   Esc");
            pace.style.display = InTrial ? DisplayStyle.Flex : DisplayStyle.None;
            pace.text = T($"{multiplier}×  速度", $"{multiplier}×  Speed");
            readout.text = T($"核心  {battle.Health}    ·    击退  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}",
                $"CORE  {battle.Health}   ·   KOs  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}");
            play.text = battle.State switch
            {
                Phase.Planning => T("开始波次", "Start wave"),
                Phase.Running => battle.IsPaused ? T("继续", "Resume") : T("暂停", "Pause"),
                _ => T("再来一次", "Play again")
            };
            var net = battle.Map.Network;
            if (net != null)
            {
                string wave = $"{battle.WaveIndex+1} / {net.Waves.Count}";
                hud.Q<Label>("mode").text = T($"关卡工坊    /    试玩      ·      波次  {wave}", $"PLAYTEST    /    WAVE  {wave}");
                prompt.text = RoadPrompt(battle);
                return;
            }
            RefreshGrid();
        }

        internal static string RoadPrompt(Battle battle)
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

        private void RefreshGrid()
        {
            if (!Trading)
            {
                prompt.text = battle.State == Phase.Victory ? T("防守成功", "Route secured    /    Victory")
                    : T("核心失守     /     试试覆盖更多弯道。", "Core offline    /    Try covering more bends.");
                return;
            }
            string count = $"{battle.DeploymentOrder.Count}/{Battle.TowerLimit}";
            string prefix = battle.IsPaused ? T("暂停   ·   ", "Paused   ·   ") : "";
            string hint = T("点击空地部署，再次点击撤回", "Click open tiles to place or remove");
            if (gridHover >= 0)
            {
                var quote = battle.QuoteToggleTower(gridHover);
                hint = !quote.Allowed ? LoadoutPanel.Reason(quote)
                    : battle.DeploymentAt(gridHover) != null ? LoadoutPanel.Refund(quote.Trade.Value)
                    : T($"部署  {quote.Trade.Value.NewPrice}", $"Deploy  {quote.Trade.Value.NewPrice}");
                hint = $"#{gridHover}   {hint}";
            }
            prompt.text = prefix + T($"信标 {count}   ·   ", $"Beacons {count}   ·   ") + hint;
        }

        // A studio shortcut can open a trial. Do not also advance it on that frame.
        internal bool HandleShortcuts(Keyboard keys)
        {
            if (Studio.Visible)
            {
                Studio.Shortcuts(keys);
                return true;
            }
            if (!smoke && InTrial && keys?.escapeKey.wasPressedThisFrame == true)
            {
                OpenStudio();
                return true;
            }
            if (!smoke && keys?.rKey.wasPressedThisFrame == true) ResetStage();
            return false;
        }

        private void Update()
        {
            if (quitState == QuitState.Queued)
            {
                quitState = QuitState.Exiting;
                Application.Quit();
                return;
            }
            if (battle == null || studioSmoke || HandleShortcuts(Keyboard.current)) return;
            int hover = -1;
            if (!smoke && Trading && Mouse.current != null && enteredFrame != Time.frameCount)
            {
                var mouse = Mouse.current;
                Vector2 cursor = mouse.position.ReadValue();
                hover = PointAtBoard(cursor, mouse.leftButton.wasPressedThisFrame);
            }
            Advance(smoke ? 12 : Time.unscaledDeltaTime * Battle.TickRate, hover);
            if (preview != null && battle.Tick == 180)
                StartCoroutine(CapturePreview("tideway"));
            if (smoke && battle.State != Phase.Running)
            {
                Debug.Log($"HXLS_SMOKE {battle.State} tick={battle.Tick} defeated={battle.Defeated} health={battle.Health}");
                Application.Quit(battle.State == Phase.Victory && battle.Tick == 395 && battle.Defeated == 8 && battle.Health == 3 ? 0 : 1);
            }
        }

        internal Vector2 ScreenPoint(int cell) => board.ScreenPoint(cell);

        internal int PointAtBoard(Vector2 cursor, bool deploy)
        {
            if (!Trading || Studio.Visible) return -1;
            var point = RuntimePanelUtils.ScreenToPanel(hud.panel, new Vector2(cursor.x, Screen.height - cursor.y));
            if (loadout.HoverPanel(point)) return -1;
            var hit = hud.panel.Pick(point);
            if (hit != null && hud.Contains(hit)) return -1;
            board.FrameCamera();
            int cell = board.Pick(cursor);
            if (deploy && battle.Map.Network != null) loadout.Select(cell);
            else if (deploy && battle.ToggleTower(cell)) SyncTrade();
            return cell;
        }

        internal void Advance(double ticks, int hover = -1)
        {
            if (battle.State == Phase.Running && !battle.IsPaused)
            {
                int oldBalance = battle.Balance;
                int? oldLife = battle.DeploymentAt(loadout.Selected)?.Life;
                int oldHealth = battle.Health, oldKills = battle.Defeated, oldSpawned = battle.Spawned;
                int oldBlocks = battle.Blocks, oldWave = battle.WaveIndex;
                debt += ticks * multiplier;
                while (debt >= 1 && battle.State == Phase.Running)
                {
                    battle.Step();
                    debt--;
                }
                if (!deploymentsChanged && (battle.State != Phase.Running || oldHealth != battle.Health ||
                    oldKills != battle.Defeated || oldSpawned != battle.Spawned || oldBalance != battle.Balance ||
                    oldLife != battle.DeploymentAt(loadout.Selected)?.Life || oldBlocks != battle.Blocks ||
                    oldWave != battle.WaveIndex)) Refresh();
                else ShowIncome();
            }
            if (deploymentsChanged) SyncTrade();
            if (battle.Map.Network == null && gridHover != hover)
            {
                gridHover = hover;
                RefreshGrid();
            }
            int target = !Trading ? -1 : loadout.Visible && hover < 0 ? loadout.Selected : hover;
            board.Draw(target, (float)Math.Min(1, debt), target == loadout.Selected ? loadout.Preview : null);
            loadout.ProjectSites(board);
        }

        internal IEnumerator CapturePreview(string name)
        {
            // A hidden player can skip the regular camera pass, but still renders UI.
            view.Render();
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(preview.width, preview.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            RenderTexture.active = preview;
            image.ReadPixels(new Rect(0, 0, preview.width, preview.height), 0, 0);
            RenderTexture.active = previous;
            Directory.CreateDirectory("local");
            File.WriteAllBytes("local/" + name + ".png", image.EncodeToPNG());
            Destroy(image);
            Debug.Log("HXLS_PREVIEW " + name);
        }

        private void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            if (battle != null) battle.DeploymentChanged -= OnDeploymentChanged;
            board?.Dispose();
            if (interfaceFont != null) Destroy(interfaceFont);
            if (preview != null)
            {
                if (view != null) view.targetTexture = null;
                var document = GetComponent<UIDocument>();
                if (document != null && document.panelSettings != null)
                    document.panelSettings.targetTexture = null;
                Destroy(preview);
            }
        }
    }
}
