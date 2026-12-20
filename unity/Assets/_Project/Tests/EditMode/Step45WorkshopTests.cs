using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Hxls.Content;
using Hxls.Editor;
using Hxls.Player;
using Hxls.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Hxls.Player.PlayerText;

namespace Hxls.Tests
{
    public sealed class Step45WorkshopTests
    {
        private const string Title = "双溪桥";
        private const string Briefing = "两溪汇入一座桥，先看南岸来敌。";
        private const string Beacon = "在桥北架塔，照亮桥面。";
        private const string Guard = "守在桥上，让塔多打几次。";
        private const string Block = "看盾牌上的占用，再继续。";
        private const string Summary = "查看守桥人的剩余耐久。";
        private static readonly MapPosition A = new MapPosition(50, 150), N = new MapPosition(450, 150),
            J = new MapPosition(450, 450), G = new MapPosition(750, 450), K = new MapPosition(1150, 450),
            B = new MapPosition(50, 750), S = new MapPosition(450, 750), P = new MapPosition(850, 350);

        private GameObject host;
        private Camera view;
        private PanelSettings settings;
        private RenderTexture texture;
        private VisualElement root;
        private TidewayPlayer player;
        private DraftLibrary library;
        private string folder;
        private readonly List<PlayerActionResult> actions = new List<PlayerActionResult>();
        private StageStudio Studio => player.Studio;
        private DraftEditor Editor => Studio.Editor;
        private StageDraft Map => Editor.Current;
        private Battle Game => player.ActiveBattle;
        private TutorialStatus Guide => Game.Tutorial;
        private static readonly FieldInfo Chinese = typeof(PlayerText).GetField("chinese",
            BindingFlags.Static | BindingFlags.NonPublic);
        private bool original;

        [SetUp]
        public void Setup()
        {
            original = (bool)Chinese.GetValue(null);
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp",
                "twin-brook-" + System.Guid.NewGuid().ToString("N")));
        }

        private void CloseHost()
        {
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(settings);
            Object.DestroyImmediate(texture);
        }

        [TearDown]
        public void TearDown()
        {
            CloseHost();
            Chinese.SetValue(null, original);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private void OpenHost(int width)
        {
            // Mirror the production HUD wiring, substituting only the temporary library and viewport.
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            StageDraft Read(string path) => StageDraft.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
            host = new GameObject("Twin Brook") { hideFlags = HideFlags.HideAndDontSave };
            view = host.AddComponent<Camera>();
            view.enabled = false;
            settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/Panel.asset"));
            texture = new RenderTexture(width, width * 5 / 8, 24);
            view.targetTexture = settings.targetTexture = texture;
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Hud.uxml");
            root = document.rootVisualElement;
            player = host.AddComponent<TidewayPlayer>();
            typeof(TidewayPlayer).GetField("view", instance).SetValue(player, view);
            typeof(TidewayPlayer).GetField("surface", instance).SetValue(player,
                AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Runtime/Surface.mat"));
            var quay = Read(ProjectBuild.QuayDrillAsset);
            player.InitializeHud(root.Q("battle"), quay);
            var sample = Read(ProjectBuild.StageAsset);
            library = new DraftLibrary(folder, Path.Combine(folder, "game"));
            var resume = (System.Action)typeof(TidewayPlayer).GetMethod("ResumeGame", instance)
                .CreateDelegate(typeof(System.Action), player);
            var studio = new StageStudio(root.Q("studio"), sample, Read(ProjectBuild.TwinwakeAsset),
                Read(ProjectBuild.PrismAsset), library, resume, player.StartTrial, quay);
            typeof(TidewayPlayer).GetProperty("Studio", instance).SetValue(player, studio);
            actions.Clear();
            player.ActionProcessed += result =>
            {
                Assert.AreSame(Game.Actions, result.Source);
                actions.Add(result);
            };
            player.Attach(new Battle(new Stage(sample)));
            Tap("workshop");
            Assert.IsTrue(Studio.Visible && Studio.InCatalog);
        }

        private void Layout()
        {
            // Resolve geometry callbacks and their resulting compact layout without a player loop.
            root.panel.Pick(Vector2.zero);
            root.panel.Pick(Vector2.zero);
            Assert.AreEqual(texture.width, root.worldBound.width, 1);
        }

        private Button Button(string name) => root.Q<Button>(name);
        private string Text(string name) => root.Q<Label>(name).text;

        private void Submit(string name)
        {
            var button = Button(name);
            Assert.IsNotNull(button, name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            Layout();
            for (VisualElement element = button; element != null; element = element.parent)
                Assert.AreNotEqual(DisplayStyle.None, element.resolvedStyle.display, name);
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void Click(VisualElement target, Vector2 at)
        {
            Assert.AreSame(target, root.panel.Pick(at), $"{target.name} at {at}");
            Event Mouse(EventType type) => new Event { type = type, mousePosition = at, button = 0, clickCount = 1 };
            using (var move = PointerMoveEvent.GetPooled(Mouse(EventType.MouseMove))) target.SendEvent(move);
            using (var down = PointerDownEvent.GetPooled(Mouse(EventType.MouseDown))) target.SendEvent(down);
            using (var up = PointerUpEvent.GetPooled(Mouse(EventType.MouseUp))) target.SendEvent(up);
        }

        private void Tap(string name)
        {
            Layout();
            var button = Button(name);
            Assert.IsTrue(button.enabledInHierarchy, name);
            Click(button, button.worldBound.center);
        }

        private void Point(MapPosition point)
        {
            Layout();
            Click(root.Q("map"), Studio.PanelPoint(point));
        }

        private void Number(string name, int value) => root.Q<IntegerField>(name).value = value;

        private void DrawBridge()
        {
            Submit("home-new");
            Submit("road-mode");
            Number("width", 12);
            Number("height", 9);
            Submit("create");
            Assert.IsEmpty(Map.Sketch.Points);
            Assert.IsEmpty(Map.Sketch.Roads);
            Assert.IsEmpty(Map.Sites);
            Assert.IsNull(Map.Tutorial);
            Assert.IsFalse(Map.IsPlayable || Button("test").enabledSelf);
            root.Q<TextField>("map-title").value = Title;
            Number("speed", 16);
            Number("health", 3);
            Submit("sketch-snap");
            Assert.IsTrue(Button("sketch-snap").ClassListContains("selected"));
            Submit("place-entry");
            Point(A);
            Point(N);
            Point(J);
            Point(G);
            Submit("place-core");
            Point(K);
            Submit("place-entry");
            Point(B);
            Point(S);
            Point(J);
            Assert.AreEqual(7, Map.Sketch.Points.Count);
            Assert.AreEqual(6, Map.Sketch.Roads.Count);
            Submit("edit-sites");
            Submit("site-empty");
            Assert.IsFalse(Map.Sketch.AutomaticSites);
            Assert.IsEmpty(Map.Sites);
            Submit("site-ground");
            Point(G);
            Assert.AreEqual(G, Map.SitePosition(0));
            Assert.IsFalse(Map.Sites.Single().OnRoad);
            Submit("site-platform");
            Point(P);
            Assert.AreEqual(P, Map.SitePosition(1));
        }

        private void SetGroup(MapPosition entrance, int delay)
        {
            // Pick the timeline label of the route from this entrance, independent of the current selection.
            var route = Map.Plan.Routes.Single(r => Map.Sketch.Points[r.Nodes[0]].Position.Equals(entrance));
            string number = (Map.Plan.Routes.ToList().IndexOf(route) + 1).ToString("00");
            Layout();
            var plot = root.Q("spawn-lanes");
            var label = plot.Query<Label>(className: "time-route").ToList()
                .Single(l => l.resolvedStyle.display != DisplayStyle.None && l.text.StartsWith(number + " "));
            Click(plot, label.worldBound.center);
            StringAssert.StartsWith(number + " ", Text("path-assignment"));
            Number("squad-count", 2);
            Number("squad-gap", 96);
            Number("squad-delay", delay);
        }

        [Test]
        public void CancelledSiteCaptureRestoresTheSavedRevisionAndRedo()
        {
            OpenHost(1440);
            DrawBridge();
            Submit("save");
            var saved = Map;
            Number("health", saved.Health + 1);
            Submit("undo");
            Assert.AreSame(saved, Map);
            Assert.IsTrue(Editor.CanRedo);
            Layout();
            var map = root.Q("map");
            var from = Studio.PanelPoint(P);
            var to = Studio.PanelPoint(new MapPosition(850, 250));
            using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = from });
            map.SendEvent(down);
            Assert.IsTrue(Editor.Drawing);
            using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = to });
            map.SendEvent(move);
            Assert.AreNotSame(saved, Map, "The site must have a valid preview before cancellation.");
            using var cancel = PointerCancelEvent.GetPooled((IPointerEvent)move);
            map.SendEvent(cancel);
            Assert.IsFalse(Editor.Drawing);
            Assert.AreSame(saved, Map);
            Assert.IsFalse(Editor.Dirty);
            Assert.IsTrue(Editor.CanRedo);
            Submit("redo");
            Assert.AreEqual(saved.Health + 1, Map.Health);
        }

        [Test]
        public void ADelayedReleaseFromTheTimelineCannotChangeAHiddenDocument()
        {
            OpenHost(1440);
            DrawBridge();
            Submit("edit-plan");
            Submit("path-adopt");
            Submit("plan-waves");
            Submit("save");
            Layout();
            var initial = Map;
            var plot = root.Q("spawn-lanes");
            var group = initial.Plan.Waves[0].Groups[0];
            Assert.AreEqual(0, group.Delay);
            var label = plot.Query<Label>(className: "time-mark").First();
            var row = plot.Query<Label>(className: "time-route").First();
            var at = new Vector2(label.worldBound.center.x, row.worldBound.center.y);
            using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = at });
            plot.SendEvent(down);
            Assert.IsTrue(plot.HasPointerCapture(down.pointerId), "Drag starts at the first group's time mark.");
            using var play = NavigationSubmitEvent.GetPooled();
            play.target = Button("test");
            Button("test").SendEvent(play);
            Assert.IsFalse(Studio.Visible);
            Assert.IsFalse(plot.HasPointerCapture(down.pointerId), "Release the drag before the next layout.");
            using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp,
                mousePosition = at + Vector2.right * 85 });
            plot.SendEvent(up);
            Assert.AreSame(initial, Map);
            Assert.IsFalse(Editor.Dirty);
            Assert.IsFalse(plot.HasPointerCapture(down.pointerId));
        }

        private void ConfigureLesson()
        {
            Submit("edit-plan");
            Submit("plan-routes");
            Submit("path-adopt");
            Assert.IsTrue(Map.Plan.IsCustom);
            Submit("plan-waves");
            Number("wave-wait", 0);
            SetGroup(A, 0);
            SetGroup(B, 48);
            Submit("stage-rules");
            root.Q<TextField>("initial-balance").value = "210";
            foreach (var toggle in root.Q("rule-options").Query<Toggle>().ToList())
                toggle.value = toggle.name == "allow-guard" || toggle.name == "allow-beacon";
            Submit("rules-apply");
            Submit("stage-tutorial");
            root.Q<Toggle>("tutorial-enable").value = true;
            void Target(string name, MapPosition position)
            {
                string location = $"({position.X / 100f:0.##}, {position.Y / 100f:0.##})";
                for (int i = 0; i < 2 && !Button(name).text.Contains(location); i++) Submit(name);
                StringAssert.Contains(location, Button(name).text);
                StringAssert.Contains(location, Text("tutorial-location"));
            }
            Target("tutorial-entry", B);
            Target("tutorial-core", K);
            Target("tutorial-platform", P);
            StringAssert.Contains("#2", Text("tutorial-location"));
            Target("tutorial-ground", G);
            StringAssert.Contains("#1", Text("tutorial-location"));
            root.Q<TextField>("tutorial-note-briefing").value = Briefing;
            root.Q<TextField>("tutorial-note-beacon").value = Beacon;
            root.Q<TextField>("tutorial-note-guard").value = Guard;
            root.Q<TextField>("tutorial-note-block").value = Block;
            root.Q<TextField>("tutorial-note-summary").value = Summary;
            Submit("tutorial-apply");
        }

        private static void CheckBridge(StageDraft draft, int balance = 210)
        {
            Assert.AreEqual(Title, draft.Title);
            Assert.AreEqual((12, 9, 16, 3), (draft.Width, draft.Height, draft.TravelTicks, draft.Health));
            var sketch = draft.Sketch;
            Assert.IsFalse(sketch.AutomaticSites || sketch.AutomaticPlan);
            var points = sketch.Points;
            CollectionAssert.AreEquivalent(new[] { A, N, J, G, K, B, S, P }, points.Select(p => p.Position));
            CollectionAssert.AreEquivalent(new[] { A, B }, sketch.Entrances.Select(i => points[i].Position));
            Assert.AreEqual(K, points[sketch.Core].Position);
            Assert.AreEqual(6, sketch.Roads.Count);
            var routes = draft.Plan.Routes;
            Assert.AreEqual(2, routes.Count);
            MapPosition Entry(int route) => points[routes[route].Nodes[0]].Position;
            foreach (var route in routes)
            {
                Assert.IsFalse(route.IsAir);
                var expected = points[route.Nodes[0]].Position.Equals(A)
                    ? new[] { A, N, J, G, K } : new[] { B, S, J, G, K };
                CollectionAssert.AreEqual(expected, route.Nodes.Select(i => points[i].Position));
                Assert.AreEqual(G, route.PositionAt(1000));
            }
            CollectionAssert.AreEqual(routes[0].Roads.Skip(2), routes[1].Roads.Skip(2));
            CollectionAssert.AreEqual(new[] { SiteKind.Ground, SiteKind.Platform }, draft.Sites.Select(s => s.Kind));
            Assert.IsFalse(draft.Sites.Any(s => s.OnRoad));
            Assert.AreEqual(G, draft.SitePosition(0));
            Assert.AreEqual(P, draft.SitePosition(1));

            var wave = draft.Plan.Waves.Single();
            Assert.AreEqual(0, wave.Delay);
            Assert.AreEqual(2, wave.Groups.Count);
            foreach (var group in wave.Groups)
            {
                Assert.AreEqual((2, 96, Entry(group.Route).Equals(A) ? 0 : 48),
                    (group.Count, group.Interval, group.Delay));
                Assert.AreEqual(SpawnPattern.Single, group.Pattern);
                Assert.AreEqual("base:raider", group.EnemyId);
            }
            CollectionAssert.AreEqual(new[] { (A, 0), (B, 48), (A, 96), (B, 144) },
                wave.Departures.Select(d => (Entry(d.Route), d.Tick)));
            Assert.IsTrue(wave.Departures.All(d => d.Lateral == 0));
            Assert.AreEqual(balance, draft.Rules.InitialBalance);
            CollectionAssert.AreEquivalent(new[] { "base:guard", "base:beacon" }, draft.Rules.DefenderIds);
            var plan = draft.Tutorial;
            Assert.AreEqual(points.Single(p => p.Position.Equals(B)).Id, plan.EntryId);
            Assert.AreEqual(points[sketch.Core].Id, plan.CoreId);
            Assert.AreEqual(draft.Sites[1].Id, plan.PlatformSiteId);
            Assert.AreEqual(draft.Sites[0].Id, plan.GroundSiteId);
            Assert.AreEqual((Briefing, Beacon, Guard, Block, Summary),
                (plan.Briefing, plan.Beacon, plan.Guard, plan.Block, plan.Summary));
            Assert.AreEqual(balance == 210, draft.IsPlayable);
        }

        private DraftFile Saved()
        {
            var file = library.Read(library.Files().Single().Name);
            Assert.IsTrue(file.Owned);
            Assert.AreEqual(Map.Id, file.Draft.Id);
            Assert.IsTrue(StageDraft.TryParse(file.Source, out _, out int version));
            Assert.AreEqual(9, version);
            return file;
        }

        private DraftFile RepairAndSave()
        {
            CheckBridge(Map);
            string id = Map.Id;
            Submit("stage-rules");
            root.Q<TextField>("initial-balance").value = "119";
            Submit("rules-apply");
            var issue = DraftDiagnostics.Inspect(Map).Single();
            Assert.AreEqual(DraftProblemCode.TutorialBalance, issue.Code);
            Assert.AreEqual("rules.initialBalance", issue.FieldPath);
            Assert.IsFalse(Button("test").enabledSelf);
            Submit("save");
            CheckBridge(Saved().Draft, 119);
            Assert.IsFalse(Editor.Dirty || Button("test").enabledSelf);
            Submit("check-map");
            var row = root.Query<Button>().ToList().Single(b => b.name?.StartsWith("issue-") == true &&
                b.Query<Label>().ToList().Any(l => l.text.Contains(issue.FieldPath)));
            Submit(row.name);
            var field = root.Q<TextField>("initial-balance");
            Assert.IsTrue(field.ClassListContains("repair-target"));
            Assert.AreEqual("119", field.value);
            field.value = "210";
            Submit("rules-apply");
            Assert.IsTrue(Editor.Dirty && Button("test").enabledSelf);
            CheckBridge(Map);
            Submit("save");
            Assert.AreEqual(id, Map.Id);
            Assert.IsFalse(Editor.Dirty);
            var saved = Saved();
            CheckBridge(saved.Draft);
            Debug.Log($"B1 {id} v9 119 -> {issue.FieldPath} -> 210, B/K/P/G = " +
                $"{Map.Tutorial.EntryId}/{Map.Tutorial.CoreId}/{Map.Tutorial.PlatformSiteId}/{Map.Tutorial.GroundSiteId}");
            Submit("exit");
            Assert.IsTrue(Studio.InCatalog);
            return saved;
        }

        private void Reopen(StageDraft before)
        {
            Submit("dir-all");
            var card = root.Q("home-list").Query<Button>(className: "card").ToList()
                .Single(c => c.Q<Label>(className: "name").text == Title);
            Submit(card.name);
            Assert.AreEqual(T("可选教学", "Tutorial optional"), card.Q<Label>(className: "tutorial-state").text);
            Assert.AreEqual(T("继续编辑", "Edit"), Button("home-edit").text);
            Submit("home-edit");
            Assert.IsFalse(Studio.InCatalog || Editor.CanUndo || Editor.CanRedo || Editor.Dirty);
            Assert.AreNotSame(before, Map);
            Assert.AreEqual(before.Id, Map.Id);
            CheckBridge(Map);
            CollectionAssert.AreEqual(before.Sketch.Points, Map.Sketch.Points);
            CollectionAssert.AreEqual(before.Sketch.Roads, Map.Sketch.Roads);
            CollectionAssert.AreEqual(before.Sites, Map.Sites);
            CollectionAssert.AreEqual(before.Plan.Routes.Select(r => (r.Id, r.Name)),
                Map.Plan.Routes.Select(r => (r.Id, r.Name)));
            CollectionAssert.AreEqual(before.Plan.Waves.Single().Groups.Select(g => g.Route),
                Map.Plan.Waves.Single().Groups.Select(g => g.Route));
        }

        private void Marker(string name, MapPosition position, float elevation = 0)
        {
            player.Advance(0);
            Layout();
            var marker = root.Q<Label>(name);
            Assert.AreEqual(DisplayStyle.Flex, marker.resolvedStyle.display, name);
            var screen = view.WorldToScreenPoint(new Vector3(position.X / 100f - 6, elevation, 4.5f - position.Y / 100f));
            var expected = new Vector2(screen.x, texture.height - screen.y);
            var actual = marker.worldBound.position + (Vector2)marker.userData;
            Assert.Less(Vector2.Distance(expected, actual), 1.5f, $"{name} {actual} vs {expected}");
            Debug.Log($"B1 {texture.width} {name} {marker.text} ({position.X},{position.Y}) -> {actual}");
        }

        private void Step(TutorialStep expected, string note = null)
        {
            Assert.AreEqual(expected, Guide.Step);
            string task = Text("lesson-task");
            if (note != null) StringAssert.EndsWith("\n" + note, task);
            if (expected == TutorialStep.Completed) Assert.IsEmpty(task);
            else Assert.IsNotEmpty(task.Split('\n')[0]);
            Debug.Log($"B1 {expected} tick={Game.Tick} funds={Game.Balance} health={Game.Health} " +
                $"KO={Game.Defeated} blocks={Game.Blocks} guard={Guide.GuardInstanceId} life={Guide.Guard?.Life} " +
                $"released={Guide.ResultReleased} task={task.Replace('\n', '|')}");
        }

        private PlayerActionResult Last(PlayerActionKind kind)
        {
            var result = actions.Last();
            Assert.IsTrue(result.Accepted, result.Issue.ToString());
            Assert.AreEqual(kind, result.Kind);
            return result;
        }

        private void BeginLesson()
        {
            Submit("test");
            Assert.IsFalse(Studio.Visible);
            Assert.AreEqual(Title, Text("title"));
            Assert.AreEqual(Phase.Planning, Game.State);
            Assert.IsNull(Guide);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.AreEqual((0, 210), (Game.Tick, Game.Balance));
            Assert.AreEqual(Map.Id, Game.Map.Id);
            Assert.AreSame(Map.Sketch.Preview, Game.Map.Network);
            Assert.AreSame(Map.Tutorial, Game.Map.Tutorial);
            StringAssert.Contains(T("返回编辑", "Back to editor"), Button("workshop").text);
            var ordinary = Game;
            Tap("lesson-begin");
            Assert.AreNotSame(ordinary, Game);
            Assert.AreSame(ordinary.Map, Game.Map);
            Assert.AreSame(Map.Tutorial, Guide.Plan);
            Step(TutorialStep.Briefing, Briefing);
            Marker("lesson-entry", B);
            Marker("lesson-core", K);
            Assert.IsFalse(Button("start").enabledSelf || Button("intel-open").enabledSelf);
            Tap("lesson-confirm");
            Step(TutorialStep.Intel);
            Assert.IsFalse(Button("start").enabledSelf);
            Tap("intel-open");
            var all = Last(PlayerActionKind.ViewIntel).Intel;
            Assert.AreEqual((4, 4), (all.WaveTotal, all.Count));
            Assert.IsFalse(Button("start").enabledInHierarchy);
            var filter = root.Q("intel-filters").Query<Button>().ToList()
                .Single(b => b.text.EndsWith("  " + Guide.Plan.EntryId));
            Tap(filter.name);
            var south = Last(PlayerActionKind.ViewIntel).Intel;
            Assert.AreEqual((4, 2), (south.WaveTotal, south.Count));
            Debug.Log($"B1 intel {all.Count} -> {south.EntranceId} {Text("intel-summary")}");
            Assert.AreEqual(Guide.Plan.EntryId, south.EntranceId);
            StringAssert.Contains(Guide.Plan.EntryId, Text("intel-group-" + south.Groups.Single().GroupIndex));
            StringAssert.Contains(T("当前筛选 2 人", "Showing  2"), Text("intel-summary"));
            Tap("intel-close");
            Step(TutorialStep.Start);
            Assert.AreEqual(Phase.Planning, Game.State);
            Assert.IsEmpty(Game.DeploymentOrder);
            Tap("start");
            Last(PlayerActionKind.ConfirmStart);
            Assert.AreEqual(Phase.Running, Game.State);
            Step(TutorialStep.PlaceBeacon, Beacon);
        }

        private Deployment Buy(int slot, string unit)
        {
            Tap("slot-" + slot);
            Tap("unit-" + unit);
            var result = Last(PlayerActionKind.Deploy);
            var placed = Game.DeploymentAt(slot);
            Assert.AreEqual("base:" + unit, placed.Unit.Id);
            Assert.AreEqual(Game.Map.Network.Sites[slot].Id, result.SiteId);
            Assert.AreEqual(placed.InstanceId, result.InstanceId);
            return placed;
        }

        private void Spawn(int tick, MapPosition from)
        {
            player.Advance(tick - Game.Tick);
            Assert.AreEqual(tick, Game.Tick);
            int before = Game.Spawned;
            player.Advance(1);
            Assert.AreEqual(before + 1, Game.Spawned);
            var runner = Game.Runners.Single(r => r.Id == Game.Spawned);
            Assert.AreEqual(from, runner.Route.PositionAt(0));
            Debug.Log($"B1 tick={tick} runner #{runner.InstanceId} from ({from.X},{from.Y}) via {runner.Route.Id}");
            Assert.AreEqual(0, runner.Lateral);
            Assert.AreEqual("base:raider", runner.EnemyId);
        }

        private Deployment Defend()
        {
            Marker("lesson-site", P, .25f);
            Assert.AreEqual(T("站位 2", "Site 2"), Text("lesson-site"));
            Tap("slot-0");
            Assert.IsFalse(Button("unit-beacon").enabledSelf);
            Tap("slot-1");
            Tap("cancel-selection");
            Last(PlayerActionKind.CancelSelection);
            Assert.AreEqual(-1, player.Loadout.Selected);
            Step(TutorialStep.PlaceBeacon, Beacon);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.AreEqual((0, 210), (Game.Tick, Game.Balance));
            var tower = Buy(1, "beacon");
            Assert.AreEqual(tower.InstanceId, Guide.BeaconInstanceId);
            Assert.AreEqual((0, 90), (Game.Tick, Game.Balance));
            Step(TutorialStep.WaitForFunds);
            Spawn(0, A);
            player.Advance(28);
            Assert.AreEqual((29, 90), (Game.Tick, Game.Balance));
            player.Advance(999);
            Step(TutorialStep.PlaceGuard, Guard);
            Assert.IsTrue(Guide.PausesClock);
            Assert.AreEqual((30, 100), (Game.Tick, Game.Balance));
            Marker("lesson-site", G, .09f);
            Assert.AreEqual(T("站位 1", "Site 1"), Text("lesson-site"));
            var guard = Buy(0, "guard");
            Assert.AreEqual(guard.InstanceId, Guide.GuardInstanceId);
            Assert.AreEqual((1L, 2L, 3L), (tower.InstanceId, Game.Runners.Single().InstanceId, guard.InstanceId));
            Assert.AreEqual((30, 0), (Game.Tick, Game.Balance));
            Step(TutorialStep.WaitForBlock);
            Spawn(48, B);
            Spawn(96, A);
            Spawn(144, B);
            player.Advance(14);
            Assert.AreEqual((159, 0, 0), (Game.Tick, Game.Blocks, Guide.Guard.Occupied));
            player.Advance(999);
            Step(TutorialStep.ExplainBlock, Block);
            Assert.IsTrue(Guide.PausesClock);
            Assert.AreEqual((160, 1, 1), (Game.Tick, Game.Blocks, Guide.Guard.Occupied));
            Assert.AreEqual(1, Game.Runners.Single(r => r.HeldAt == guard.Slot).Id);
            StringAssert.Contains("1/1", Text("lesson-task"));
            Tap("lesson-confirm");
            Step(TutorialStep.Observe);
            Assert.IsFalse(Game.IsPaused);
            player.Advance(999);
            return guard;
        }

        private void FinishAndRetry(Deployment guard)
        {
            Step(TutorialStep.InspectGuard);
            Assert.AreEqual(Phase.Victory, Game.State);
            Assert.AreEqual((338, 3, 4, 4, 6, 100),
                (Game.Tick, Game.Health, Game.Defeated, Game.Blocks, guard.Life, Game.Balance));
            Assert.AreSame(guard, Game.DeploymentAt(0));
            Assert.AreEqual(guard.InstanceId, Guide.Guard.InstanceId);
            Assert.IsFalse(Guide.ResultReleased || Button("start").enabledSelf);
            Marker("lesson-site", G, .09f);
            Tap("slot-1");
            Assert.AreEqual(PlayerActionIssue.WrongTarget, actions.Last().Issue);
            Step(TutorialStep.InspectGuard);
            Tap("slot-0");
            var inspected = Last(PlayerActionKind.InspectGuard);
            Assert.AreEqual(guard.InstanceId, inspected.InstanceId);
            Assert.AreEqual(Guide.Plan.GroundSiteId, inspected.SiteId);
            Step(TutorialStep.Summary, Summary);
            Assert.IsFalse(Guide.ResultReleased || Button("start").enabledSelf);
            StringAssert.Contains("#" + guard.InstanceId, Text("selected-slot"));
            StringAssert.Contains(T("耐久  6", "Life  6"), Text("choice-help"));
            StringAssert.Contains(T("核心耐久  3", "Core health  3"), Text("choice-help"));
            StringAssert.Contains(T("无法撤回", "Cannot withdraw"), Text("choice-help"));
            Assert.AreEqual(DisplayStyle.None, root.Q("unit-options").style.display.value);
            Assert.AreEqual(DisplayStyle.None, Button("withdraw").style.display.value);
            Assert.AreSame(guard, Game.DeploymentAt(0));
            Assert.AreEqual(100, Game.Balance);
            var confirm = Button("lesson-confirm");
            Tap("lesson-confirm");
            Step(TutorialStep.Completed);
            Assert.IsTrue(Guide.ResultReleased);
            Assert.IsNull(confirm.panel);
            Assert.AreEqual(3, actions.Count(a => a.Kind == PlayerActionKind.AdvanceTutorial && a.Accepted));
            Assert.AreEqual(T("再来一次", "Play again"), Button("start").text);
            var finished = Game;
            Tap("start");
            Assert.AreNotSame(finished.Actions, Game.Actions);
            Assert.AreSame(finished.Map, Game.Map);
            Step(TutorialStep.Briefing, Briefing);
            Assert.IsFalse(Guide.ResultReleased || Game.Actions.OpeningIntelViewed);
            Assert.IsNull(Guide.GuardInstanceId);
            Assert.IsNull(Guide.BeaconInstanceId);
            Assert.IsEmpty(Game.DeploymentOrder);
            Assert.AreEqual((0, 210), (Game.Tick, Game.Balance));
        }

        [TestCase(true, 1440)]
        [TestCase(false, 960)]
        public void TwinBrookRoundTrip(bool chinese, int width)
        {
            Chinese.SetValue(null, chinese);
            OpenHost(width);
            DrawBridge();
            ConfigureLesson();
            var saved = RepairAndSave();
            var before = Map;
            CloseHost();
            OpenHost(width);
            Reopen(before);

            var suspended = Game;
            var session = Editor;
            var reopened = Map;
            root.Q<TextField>("map-title").value = Title + " · 续编";
            var edited = Map;
            Assert.IsTrue(Editor.Dirty);
            Submit("undo");
            Assert.AreSame(reopened, Map);
            Assert.IsTrue(Editor.CanRedo && !Editor.Dirty);
            BeginLesson();
            var guard = Defend();
            FinishAndRetry(guard);
            Tap("workshop");
            Assert.IsTrue(Studio.Visible && !Studio.InCatalog);
            Assert.AreSame(suspended, Game);
            Assert.AreSame(session, Editor);
            Assert.AreSame(reopened, Map);
            Assert.IsTrue(Editor.CanRedo && !Editor.Dirty);
            Assert.AreEqual(T("已保存", "Saved"), Text("saved"));
            Submit("redo");
            Assert.AreSame(edited, Map);
            Assert.AreEqual(Title + " · 续编", root.Q<TextField>("map-title").value);
            Assert.IsTrue(Editor.Dirty);
            Assert.AreEqual(T("未保存", "Unsaved"), Text("saved"));
            Assert.AreEqual(saved.Source, Saved().Source);
            Submit("undo");
            Assert.AreSame(reopened, Map);
            Assert.AreEqual(Title, root.Q<TextField>("map-title").value);
            Assert.IsTrue(Editor.CanRedo && !Editor.CanUndo && !Editor.Dirty);
            Debug.Log($"B1 {Map.Id} returned to editor, redo + undo: {Map.Title} {Text("saved")}");
            Assert.AreEqual(T("已保存", "Saved"), Text("saved"));
            Assert.AreEqual(saved.Source, Saved().Source);
        }
    }
}
