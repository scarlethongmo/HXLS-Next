using System;
using System.Collections;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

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

        private readonly PlayerLifetime lifetime = new PlayerLifetime();
        private readonly PlaySession session = new PlaySession();
        private BattleDriver driver => session.Active;
        private Battle battle => driver?.Game;
        private BattleHud hud;
        private RoadNetwork quayNetwork;
        private bool needsIntel;
        private int enteredFrame, closedFrame = -1;

        internal event Action<PlayerActionResult> ActionProcessed;
        internal StageStudio Studio { get; private set; }
        internal Battle ActiveBattle => battle;
        internal LoadoutPanel Loadout => hud.Loadout;

        private void Start()
        {
            var document = GetComponent<UIDocument>();
            var library = lifetime.Start(document, view, inletPack.text);
            var root = document.rootVisualElement;
            StageDraft Read(TextAsset asset) => StageDraft.Parse(asset.text, library.Packs.Catalog);
            var quay = Read(quayDrill);
            InitializeHud(root.Q("battle"), quay);
            var sample = Read(stage);
            Studio = new StageStudio(root.Q("studio"), sample, Read(twinwake), Read(prism), library, ResumeGame,
                StartTrial, Read(inlet), Read(tidegate), Read(bellport), Read(breakwater), Read(skyreach),
                Read(moonhook), quay, Read(triggerBridge));
            Attach(new Battle(new Stage(sample)));
            if (lifetime.StudioSmoke)
                StartCoroutine(new StudioSmoke(this, root, library, lifetime.Preview).Run());
            else if (lifetime.Smoke)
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
            quayNetwork = quay?.Network ?? quay?.Sketch?.Preview;
            hud = new BattleHud(battleRoot, SyncTrade, Process, () =>
            {
                closedFrame = Time.frameCount;
                hud.ShowOffer(CanOffer);
            });
        }

        private void BindControls()
        {
            driver.Bind();
            var bound = driver.Input;
            needsIntel = false;
            hud.Bind(() => driver?.Input == bound && driver.Bound && !hud.GuidanceChanged && Studio?.Visible != true,
                () => { if (CanOffer) Attach(NewTutorial()); },
                StartOrPause, ResetStage, OpenStudio, () => { session.CycleSpeed(); Refresh(); });
        }

        private bool CanOffer => session.InTrial && Studio?.Visible != true && battle.Tutorial == null &&
            battle.State == Phase.Planning && !driver.Input.RequiresOpeningIntel && !driver.Traded && !hud.IntelVisible &&
            (battle.Map.Tutorial != null || (session.FromCatalog && quayNetwork != null &&
                ReferenceEquals(battle.Map.Network, quayNetwork)));

        private Battle NewTutorial() => battle.Map.Tutorial != null
            ? Battle.CreateTutorial(battle.Map)
            : Battle.CreateTutorial(battle.Map, "post", "gate");

        private void Process(PlayerActionResult result)
        {
            if (!ReferenceEquals(result.Source, driver.Input) || !ReferenceEquals(result.Source, battle.Actions) ||
                Studio?.Visible == true) return;
            if (result.Kind == PlayerActionKind.ViewIntel)
            {
                Loadout.ClearPreview();
                if (result.Accepted) needsIntel = false;
            }
            if (hud.GuidanceChanged || result.Kind == PlayerActionKind.ViewIntel)
                Refresh();
            ActionProcessed?.Invoke(result);
        }

        internal bool WantsToQuit() => lifetime.RequestQuit(Studio, OpenStudio);

        private void OpenStudio()
        {
            bool returning = session.InTrial;
            session.ReturnToStudio(Loadout.Lost);
            if (returning)
            {
                hud.Attach(battle, surface, view);
                // Replace tutorial, intel and deployment bindings before hiding the retired trial.
                Refresh();
                driver.Unbind();
            }
            hud.SetVisible(false);
            Studio.Show();
        }

        internal void StartTrial(Stage map)
        {
            session.BeginTrial(map, Studio?.InCatalog == true, Loadout.Lost);
            hud.Attach(battle, surface, view);
            ResumeGame();
        }

        private void ResumeGame()
        {
            hud.SetVisible(true);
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
            session.Replace(game, Loadout.Lost, remainder);
            hud.Attach(battle, surface, view);
            enteredFrame = Time.frameCount;
            Refresh();
        }

        private void SyncTrade()
        {
            driver.MarkSynced();
            hud.SyncDeployments();
            Refresh();
        }

        private bool CanPick => battle.State == Phase.Planning || battle.State == Phase.Running ||
            battle.Tutorial?.Step == TutorialStep.InspectGuard;

        private void StartOrPause()
        {
            if (!driver.Bound || hud.IntelVisible) return;
            if (battle.State == Phase.Planning)
            {
                var result = driver.Input.ConfirmStart();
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
            if (battle.TriggerPaused) driver.DiscardTime();
            bool rebind = !driver.Bound;
            if (rebind) BindControls();
            hud.Refresh(rebind, CanOffer, session.InTrial, session.FromCatalog, session.Speed, needsIntel);
        }

        // A studio shortcut can open a trial. Do not also advance it on that frame.
        internal bool HandleShortcuts(Keyboard keys)
        {
            if (Studio.Visible)
            {
                Studio.Shortcuts(keys);
                return true;
            }
            return !lifetime.Smoke && HandleTrialKeys(keys?.escapeKey.wasPressedThisFrame == true,
                keys?.rKey.wasPressedThisFrame == true);
        }

        internal bool HandleTrialKeys(bool escape, bool reset)
        {
            if (escape && (hud.IntelVisible || session.InTrial))
            {
                if (hud.IntelVisible) hud.CloseIntel();
                else OpenStudio();
                return true;
            }
            if (!reset) return false;
            ResetStage();
            return true;
        }

        private void Update()
        {
            if (lifetime.TakeQuitRequest())
            {
                Application.Quit();
                return;
            }
            if (battle == null || lifetime.StudioSmoke || HandleShortcuts(Keyboard.current)) return;
            int hover = -1;
            if (!lifetime.Smoke && CanPick && Mouse.current != null && enteredFrame != Time.frameCount)
            {
                var mouse = Mouse.current;
                Vector2 cursor = mouse.position.ReadValue();
                hover = PointAtBoard(cursor, mouse.leftButton.wasPressedThisFrame);
            }
            Advance(lifetime.Smoke ? 12 : Time.unscaledDeltaTime * Battle.TickRate, hover);
            if (lifetime.Preview && battle.Tick == 180)
                StartCoroutine(CapturePreview("tideway"));
            if (lifetime.Smoke && battle.State != Phase.Running)
            {
                Debug.Log($"HXLS_SMOKE {battle.State} tick={battle.Tick} defeated={battle.Defeated} health={battle.Health}");
                Application.Quit(battle.State == Phase.Victory && battle.Tick == 395 && battle.Defeated == 8 && battle.Health == 3 ? 0 : 1);
            }
        }

        internal Vector2 ScreenPoint(int cell) => hud.ScreenPoint(cell);

        internal int PointAtBoard(Vector2 cursor, bool deploy)
        {
            if (!CanPick || hud.IntelVisible || closedFrame == Time.frameCount ||
                Studio?.Visible == true || !driver.Bound) return -1;
            if (!hud.TryPick(cursor, out int cell)) return -1;
            if (deploy) ClickCell(cell);
            return cell;
        }

        internal void ClickCell(int cell)
        {
            if (!CanPick || hud.IntelVisible || Studio?.Visible == true || !driver.Bound ||
                hud.GuidanceChanged) return;
            if (battle.Map.Network != null) Loadout.Select(cell);
            else if (battle.ToggleTower(cell)) SyncTrade();
        }

        private void SyncCommittedStep()
        {
            if (battle.State != Phase.Running) hud.CancelGestures();
            SyncTrade();
        }

        internal void Advance(double ticks, int hover = -1)
        {
            if (Studio?.Visible == true) return;
            if (!driver.Bound || hud.GuidanceChanged)
            {
                if (!driver.Bound || battle.IsPaused) driver.DiscardTime();
                Refresh();
            }
            if (battle.State == Phase.Running && !battle.IsPaused)
            {
                var before = hud.Readout();
                var advancing = driver;
                advancing.Advance(ticks * session.Speed, SyncCommittedStep);
                if (driver != advancing || Studio?.Visible == true) return;
                if (battle.State != Phase.Running) hud.CancelGestures();
                if (!driver.DeploymentsChanged && (hud.GuidanceChanged ||
                    battle.State != Phase.Running || before != hud.Readout())) Refresh();
                else hud.ShowIncome();
            }
            if (driver.DeploymentsChanged) SyncTrade();
            hud.Draw(hover, driver.Remainder);
        }

        internal IEnumerator CapturePreview(string name) => lifetime.CapturePreview(name);

        private void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            session.Dispose();
            hud?.Dispose();
            lifetime.Dispose();
        }
    }
}
