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
        [SerializeField] private TextAsset prism, tidegate, bellport, breakwater, skyreach, moonhook, quayDrill, triggerBridge;
        [SerializeField] private TextAsset inlet, inletPack;
        [SerializeField] private Material surface;
        [SerializeField] private Camera view;
        private Battle battle, suspended;
        private BoardView board;
        private readonly BattleButtons buttons = new BattleButtons();
        private PlayerActions actions;
        private LoadoutPanel loadout;
        private IntelPanel intel;
        private TutorialPanel lesson;
        private RoadNetwork quayNetwork;
        private Button beginLesson;
        private bool traded;
        private bool needsIntel;
        private int closedFrame = -1;
        internal event Action<PlayerActionResult> ActionProcessed;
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
        internal LoadoutPanel Loadout => loadout;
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
            // Author notes can still be Chinese when system instructions are forced to English.
            bool english = args.Contains("-hxlsEnglish");
            interfaceFont = PlayerText.Configure(english ? root.Q("lesson-task") : root, false);
            if (english) PlayerText.Configure(root, true);
            string storage = studioSmoke || smoke ? Path.Combine(Application.temporaryCachePath,
                "hx-studio-" + Guid.NewGuid().ToString("N")) : Application.persistentDataPath;
            var library = new DraftLibrary(storage, Path.GetDirectoryName(Application.dataPath), inletPack.text);
            StageDraft Read(TextAsset asset) => StageDraft.Parse(asset.text, library.Packs.Catalog);
            var quay = Read(quayDrill);
            InitializeHud(root.Q("battle"), quay);
            var sample = Read(stage);
            Studio = new StageStudio(root.Q("studio"), sample, Read(twinwake), Read(prism), library, ResumeGame,
                StartTrial, Read(inlet), Read(tidegate), Read(bellport), Read(breakwater), Read(skyreach),
                Read(moonhook), quay, Read(triggerBridge));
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

        internal void InitializeHud(VisualElement battleRoot, StageDraft quay = null)
        {
            hud = battleRoot;
            quayNetwork = quay?.Network ?? quay?.Sketch?.Preview;
            lesson = new TutorialPanel(hud, buttons, Process);
            var controls = hud.Q("battle-controls");
            hud.RegisterCallback<GeometryChangedEvent>(evt =>
                controls.EnableInClassList("compact", evt.newRect.width < 1100));
            loadout = new LoadoutPanel(hud, SyncTrade, buttons, Process);
            intel = new IntelPanel(hud, buttons, Process, () =>
            {
                closedFrame = Time.frameCount;
                RefreshOffer();
            });
            income = hud.Q<Label>("income");
            incomeFill = hud.Q("income-fill");
            readout = hud.Q<Label>("readout");
            prompt = hud.Q<Label>("prompt");
        }

        private void BindControls()
        {
            actions = battle.Actions;
            var bound = actions;
            buttons.IsCurrent = () => ReferenceEquals(actions, bound) && ReferenceEquals(battle.Actions, bound)
                && !lesson.Changed(battle) && Studio?.Visible != true;
            buttons.IgnoreMultiClick = battle.Tutorial != null;
            beginLesson = buttons.Replace(hud, "lesson-begin", () =>
            {
                if (CanOffer) Attach(NewTutorial());
            });
            beginLesson.text = T("开始教学", "Start tutorial");
            needsIntel = false;
            intel.Bind(battle);
            play = buttons.Replace(hud, "start", StartOrPause);
            // Only suppress a second pointer press on the button that just
            // changed from Start to Pause. Navigation submits are independent.
            bool startedHere = false;
            play.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                if (startedHere && battle.State == Phase.Running && evt.clickCount > 1)
                    evt.StopImmediatePropagation();
                startedHere = battle.State == Phase.Planning;
            }, TrickleDown.TrickleDown);
            play.RegisterCallback<NavigationSubmitEvent>(_ => startedHere = false, TrickleDown.TrickleDown);
            var reset = buttons.Replace(hud, "reset", ResetStage);
            reset.text = battle.Tutorial == null ? T("重置   R", "Reset   R") : T("重试   R", "Retry   R");
            workshop = buttons.Replace(hud, "workshop", OpenStudio);
            pace = buttons.Replace(hud, "pace", () =>
            {
                multiplier = multiplier == 4 ? 1 : multiplier * 2;
                Refresh();
            });
        }

        private bool CanOffer => InTrial && Studio?.Visible != true && battle.Tutorial == null &&
            battle.State == Phase.Planning && !actions.RequiresOpeningIntel && !traded && !intel.Visible &&
            (battle.Map.Tutorial != null || (Studio?.InCatalog == true && quayNetwork != null &&
                ReferenceEquals(battle.Map.Network, quayNetwork)));

        private Battle NewTutorial() => battle.Map.Tutorial != null
            ? Battle.CreateTutorial(battle.Map)
            : Battle.CreateTutorial(battle.Map, "post", "gate");

        private void RefreshOffer()
        {
            bool visible = CanOffer;
            beginLesson.SetEnabled(visible);
            beginLesson.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Process(PlayerActionResult result)
        {
            if (!ReferenceEquals(result.Source, actions) || !ReferenceEquals(result.Source, battle.Actions) ||
                Studio?.Visible == true) return;
            if (result.Kind == PlayerActionKind.ViewIntel)
            {
                loadout.ClearPreview();
                if (result.Accepted) needsIntel = false;
            }
            if (lesson.Changed(battle) || result.Kind == PlayerActionKind.ViewIntel)
                Refresh();
            ActionProcessed?.Invoke(result);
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
            buttons.CancelGestures();
            actions = null;
            hud.SetEnabled(false);
            hud.style.display = DisplayStyle.None;
            board?.SetVisible(false);
            Studio.Show();
        }

        internal void StartTrial(Stage map)
        {
            suspended = battle;
            suspendedDebt = debt;
            Attach(new Battle(map));
            ResumeGame();
        }

        private void ResumeGame()
        {
            hud.SetEnabled(true);
            hud.style.display = DisplayStyle.Flex;
            board?.SetVisible(true);
            enteredFrame = Time.frameCount;
            Refresh();
        }

        private void ResetStage()
        {
            Attach(battle.Tutorial == null ? new Battle(battle.Map, battle.Actions.RequiresOpeningIntel)
                : NewTutorial());
        }

        internal void Attach(Battle game, double remainder = 0)
        {
            if (battle != null) battle.DeploymentChanged -= OnDeploymentChanged;
            board?.Dispose();
            battle = game;
            traded = battle.DeploymentOrder.Count != 0;
            actions = null;
            gridHover = -1;
            enteredFrame = Time.frameCount;
            board = view == null ? null : new BoardView(battle, surface, view, hud.Q("combat-overlay"));
            board?.SyncDeployments();
            battle.DeploymentChanged += OnDeploymentChanged;
            deploymentsChanged = false;
            debt = remainder;
            Refresh();
        }

        private void OnDeploymentChanged(DeploymentChange change, Deployment previous, Deployment current)
        {
            deploymentsChanged = true;
            traded = change != DeploymentChange.Reset;
            if (change == DeploymentChange.Destroyed) loadout.Lost(previous.Slot);
        }

        private void SyncTrade()
        {
            deploymentsChanged = false;
            board?.SyncDeployments();
            Refresh();
        }

        private bool Trading => battle.State == Phase.Planning || battle.State == Phase.Running;

        private bool CanPick => Trading || battle.Tutorial?.Step == TutorialStep.InspectGuard;

        private void ShowIncome()
        {
            float left = battle.NextIncomeTick - battle.Tick;
            incomeFill.style.width = Length.Percent(100 * (1 - left / BattleEconomy.IncomeInterval));
        }

        private void StartOrPause()
        {
            if (actions != battle.Actions || intel.Visible) return;
            if (battle.State == Phase.Planning)
            {
                var result = actions.ConfirmStart();
                needsIntel = result.Issue == PlayerActionIssue.IntelRequired;
                Refresh();
                Process(result);
                return;
            }
            if (battle.State == Phase.Running) battle.SetPaused(!battle.PlayerPaused);
            else
            {
                if (battle.Tutorial?.ResultReleased != false) ResetStage();
                return;
            }
            Refresh();
        }

        private void Refresh()
        {
            if (battle.TriggerPaused) debt = 0;
            bool rebind = actions != battle.Actions;
            if (rebind) BindControls();
            lesson.Refresh(battle, rebind);
            RefreshOffer();
            loadout.Refresh(battle, rebind);
            intel.Refresh(Trading);
            string rate = $"+{BattleEconomy.IncomeAmount} / {BattleEconomy.IncomeInterval / (float)Battle.TickRate:0.##}";
            income.text = !Trading ? T("已结算", "Final balance")
                : battle.Balance == BattleEconomy.BalanceCap ? T("已达上限", "At capacity")
                : rate + T(" 秒", " s") + (battle.State == Phase.Planning ? T(" · 开战后", " · in battle")
                    : battle.IsPaused ? T(" · 暂停", " · paused") : T(" · 模拟时间", " · game time"));
            ShowIncome();
            hud.Q<Label>("title").text = battle.Map.Title;
            hud.Q<Label>("mode").text = InTrial ? T("关卡工坊    /    试玩", "STAGE STUDIO   /   PLAYTEST") : "HXLS   /   NEXT      +      01";
            workshop.text = !InTrial ? T("关卡工坊", "Stage Studio") : Studio?.InCatalog == true
                ? T("返回工坊   Esc", "Back to studio   Esc") : T("返回编辑   Esc", "Back to editor   Esc");
            pace.style.display = InTrial ? DisplayStyle.Flex : DisplayStyle.None;
            pace.text = T($"{multiplier}×  速度", $"{multiplier}×  Speed");
            readout.text = T($"核心  {battle.Health}    ·    击退  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}",
                $"CORE  {battle.Health}   ·   KOs  {battle.Defeated:D2}/{battle.Map.UnitCount:D2}");
            var guide = battle.Tutorial;
            bool pending = !Trading && guide?.ResultReleased == false;
            play.SetEnabled(!pending && (guide == null || battle.State != Phase.Planning || guide.Step == TutorialStep.Start));
            play.text = pending ? T("已结束", "Battle over") : battle.State switch
            {
                Phase.Planning => T("开始波次", "Start wave"),
                Phase.Running => battle.PlayerPaused ? T("继续", "Resume") : T("暂停", "Pause"),
                _ => T("再来一次", "Play again")
            };
            var net = battle.Map.Network;
            if (net != null)
            {
                string wave = $"{battle.WaveIndex+1} / {net.Waves.Count}";
                hud.Q<Label>("mode").text = T($"关卡工坊    /    试玩      ·      波次  {wave}", $"PLAYTEST    /    WAVE  {wave}");
                prompt.text = guide != null ? TutorialPanel.Status(battle)
                    : needsIntel ? T("请先查看敌情", "View enemy intel first") : RoadPrompt(battle);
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
            return !smoke && HandleTrialKeys(keys?.escapeKey.wasPressedThisFrame == true,
                keys?.rKey.wasPressedThisFrame == true);
        }

        internal bool HandleTrialKeys(bool escape, bool reset)
        {
            if (escape && (intel.Visible || InTrial))
            {
                if (intel.Visible) intel.Close();
                else OpenStudio();
                return true;
            }
            if (!reset) return false;
            ResetStage();
            return true;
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
            if (!smoke && CanPick && Mouse.current != null && enteredFrame != Time.frameCount)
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
            if (!CanPick || intel.Visible || closedFrame == Time.frameCount || Studio?.Visible == true ||
                actions != battle.Actions) return -1;
            if (board == null) return -1;
            var point = board.PanelPoint(hud.panel, cursor);
            if (loadout.HoverPanel(point)) return -1;
            var hit = hud.panel.Pick(point);
            if (hit != null && hud.Contains(hit)) return -1;
            board.FrameCamera();
            int cell = board.Pick(cursor);
            if (deploy) ClickCell(cell);
            return cell;
        }

        internal void ClickCell(int cell)
        {
            if (!CanPick || intel.Visible || Studio?.Visible == true || actions != battle.Actions ||
                lesson.Changed(battle)) return;
            if (battle.Map.Network != null) loadout.Select(cell);
            else if (battle.ToggleTower(cell)) SyncTrade();
        }

        internal void Advance(double ticks, int hover = -1)
        {
            if (actions != battle.Actions || lesson.Changed(battle))
            {
                if (actions != battle.Actions || battle.IsPaused) debt = 0;
                Refresh();
            }
            if (battle.State == Phase.Running && !battle.IsPaused)
            {
                int oldBalance = battle.Balance;
                int? oldLife = battle.DeploymentAt(loadout.Selected)?.Life;
                int? oldBlockUsed = battle.DeploymentAt(loadout.Selected)?.BlockUsed;
                int oldHealth = battle.Health, oldKills = battle.Defeated, oldSpawned = battle.Spawned;
                int oldBlocks = battle.Blocks, oldWave = battle.WaveIndex;
                debt += ticks * multiplier;
                while (debt >= 1 && battle.State == Phase.Running && !battle.IsPaused)
                {
                    int before = battle.Tick;
                    try { battle.Step(); }
                    catch when (battle.Tick > before)
                    {
                        // Observer errors are reported after commit. Consume that step
                        // once, including any pause it raised, before reporting it.
                        debt = battle.IsPaused || battle.State != Phase.Running ? 0 : debt - 1;
                        if (battle.State != Phase.Running) buttons.CancelGestures();
                        SyncTrade();
                        throw;
                    }
                    debt--;
                }
                if (battle.State != Phase.Running) buttons.CancelGestures();
                if (battle.TriggerPaused || (battle.Tutorial != null && (!Trading || battle.IsPaused))) debt = 0;
                if (!deploymentsChanged && (lesson.Changed(battle) ||
                    battle.State != Phase.Running || oldHealth != battle.Health ||
                    oldKills != battle.Defeated || oldSpawned != battle.Spawned || oldBalance != battle.Balance ||
                    oldLife != battle.DeploymentAt(loadout.Selected)?.Life || oldBlocks != battle.Blocks ||
                    oldBlockUsed != battle.DeploymentAt(loadout.Selected)?.BlockUsed ||
                    oldWave != battle.WaveIndex)) Refresh();
                else ShowIncome();
            }
            if (deploymentsChanged) SyncTrade();
            if (battle.Map.Network == null && gridHover != hover)
            {
                gridHover = hover;
                RefreshGrid();
            }
            if (board == null) return;
            int target = !Trading || intel.Visible ? -1 : loadout.Visible && hover < 0 ? loadout.Selected : hover;
            board.Draw(target, (float)Math.Min(1, debt), target == loadout.Selected ? loadout.Preview : null);
            loadout.ProjectSites(board);
            lesson.Project(battle, board, loadout);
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
