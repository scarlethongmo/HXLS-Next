using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Hxls.Player
{
    // The Unity adapter converts both row-major cells and road coordinates into world space.
    internal sealed partial class BoardView : IDisposable
    {
        private readonly Battle battle;
        private readonly Stage map;
        private readonly Camera camera;
        private readonly GameObject root = new GameObject("Tideway • board");
        private readonly Material source;
        private readonly Dictionary<string, Material> palette = new Dictionary<string, Material>();
        private readonly Dictionary<long, Transform> units = new Dictionary<long, Transform>();
        private readonly Dictionary<int, Transform> deployedModels = new Dictionary<int, Transform>();
        private readonly Dictionary<int, long> displayed = new Dictionary<int, long>();
        private readonly HashSet<long> active = new HashSet<long>();
        private readonly Transform highlight;
        private const string Teal = "56F5D3", Gold = "FFC776", Coral = "FF795D";

        public BoardView(Battle battle, Material source, Camera camera, VisualElement overlay)
        {
            this.battle = battle;
            this.source = source;
            this.camera = camera;
            map = battle.Map;
            this.overlay = overlay;
            overlay.generateVisualContent += PaintCombat;
            battle.Hit += RecordHit;
            camera.orthographic = true;
            camera.transform.rotation = Quaternion.Euler(56, -18, 0);
            camera.transform.position = -camera.transform.forward * 25;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ColorOf("0D1929");
            if (map.Network != null)
            {
                BuildHarbor(map.Network);
                highlight = Shape("Cursor", PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.18f,.018f,1.18f), Teal);
                Draw(-1, 0);
                return;
            }
            Shape("Shelf", PrimitiveType.Cube, new Vector3(0,-0.52f,0), new Vector3(map.Width + .2f,.45f,map.Height + .2f), "152C42");
            for (int i = 0; i < map.Width * map.Height; i++)
            {
                bool path = map.Route.Contains(i);
                var center = Center(i);
                Shape($"Tile {i}", PrimitiveType.Cube, center - Vector3.up * .16f, new Vector3(.95f,.31f,.95f),
                    path ? "18767F" : (i + i / map.Width) % 2 == 0 ? "315069" : "37576F");
                if (!path) Shape("Anchor", PrimitiveType.Cylinder, center, new Vector3(.08f,.013f,.08f), "81A3B1");
            }
            for (int i = 1; i < map.Route.Count; i++)
            {
                var a = Center(map.Route[i - 1]);
                var b = Center(map.Route[i]);
                var line = Shape("Flow", PrimitiveType.Cube, (a+b)/2, new Vector3(.07f,.03f,1.03f), "60C9BE");
                line.rotation = Quaternion.LookRotation(b-a);
            }
            Landmark(Center(map.Route[0]), "Inlet", Coral);
            Landmark(Center(map.Route[map.Route.Count-1]), "Core", Teal);
            highlight = Shape("Cursor", PrimitiveType.Cube, Vector3.zero, new Vector3(.92f,.025f,.92f), "7DC8CA");
            Draw(-1, 0);
        }

        private void Landmark(Vector3 at, string name, string color)
        {
            Shape(name, PrimitiveType.Cylinder, at + Vector3.up*.12f, new Vector3(.79f,.13f,.79f), "122D47");
            Shape(name, PrimitiveType.Cylinder, at + Vector3.up*.26f, new Vector3(.72f,.03f,.72f), color);
            var crystal = Shape(name, PrimitiveType.Cube, at + Vector3.up*.68f, Vector3.one*.45f, color);
            crystal.rotation = Quaternion.Euler(45, 25, 45);
        }

        private Vector3 Center(int i) => new Vector3(i % map.Width - (map.Width-1)*.5f, 0,
            (map.Height-1)*.5f - i / map.Width);

        // Interpolate the last completed step only. Never extrapolate across
        // a new block, a flight windup, a corner or the end of a route.
        private Vector3 Position(Runner unit, float alpha)
        {
            var p = World(unit.Position);
            if (unit.LastAdvance > 0)
                p = Vector3.Lerp(World(unit.PreviousPosition), p, alpha);
            float y = unit.Airborne ? FlightHeight : unit.HeldAt < 0 ? .39f : .56f;
            return p + Vector3.up * y;
        }

        internal Vector2Int ViewSize => new Vector2Int(camera.pixelWidth, camera.pixelHeight);

        public Vector2 PanelPoint(IPanel panel, Vector2 screen) =>
            RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, camera.pixelHeight - screen.y));

        internal float PixelsPerTile => camera.pixelHeight / (2 * camera.orthographicSize);
        public Vector2 ScreenPoint(int cell) => camera.WorldToScreenPoint(Placement(cell));

        internal Vector2 NodeScreenPoint(int index) => camera.WorldToScreenPoint(Node(index));

        public int Pick(Vector2 cursor)
        {
            if (map.Network != null) return PickSite(cursor);
            var ray = camera.ScreenPointToRay(cursor);
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float d)) return -1;
            var p = ray.GetPoint(d);
            int x = Mathf.FloorToInt(p.x + map.Width*.5f), y = Mathf.FloorToInt(map.Height*.5f - p.z);
            return x >= 0 && y >= 0 && x < map.Width && y < map.Height ? y*map.Width + x : -1;
        }

        // Keep the board fixed across steps, even when the authored note is empty.
        internal const int LessonTop = 184, Footer = 82;

        public void FrameCamera()
        {
            // Reserve the deployment dock in screen pixels. Project and pick
            // through the same camera, including after a live window resize.
            float width = Mathf.Max(1, camera.pixelWidth);
            float height = Mathf.Max(1, camera.pixelHeight);
            float dock = map.Network != null ? 288 : 0;
            float across = .96f * map.Width + .31f * map.Height + 1;
            float down = .96f * map.Height + .31f * map.Width + 1;
            float top = battle.Tutorial?.Plan != null || map.Triggers.Count > 0 ? LessonTop : Footer;
            camera.orthographicSize = Mathf.Max(down * .46f * height / Mathf.Max(1, height - top - Footer),
                across * .54f * height / Mathf.Max(1, width - dock));
            camera.transform.position = -camera.transform.forward * 25 +
                (camera.transform.right * dock + camera.transform.up * (top - Footer)) * (camera.orthographicSize / height);
        }

        public void Draw(int hover, float alpha, Defender preview = null)
        {
            FrameCamera();
            if (map.Network != null) ShowSite(hover, preview);
            else
            {
                highlight.gameObject.SetActive(hover >= 0 && !map.Route.Contains(hover));
                if (hover >= 0) highlight.position = Center(hover);
            }
            DrawRunners(alpha);
            RefreshCombat();
        }

        public void SyncDeployments()
        {
            foreach (var cell in deployedModels.Keys.Where(i => !battle.DeploymentOrder.Contains(i) ||
                displayed[i] != battle.DeploymentAt(i)?.InstanceId).ToArray())
            {
                deployedModels[cell].gameObject.SetActive(false);
                Release(deployedModels[cell].gameObject);
                displayed.Remove(cell);
                deployedModels.Remove(cell);
            }
            foreach (int cell in battle.DeploymentOrder)
            {
                if (deployedModels.ContainsKey(cell)) continue;
                var c = Placement(cell);
                var post = battle.DeploymentAt(cell);
                displayed[cell] = post.InstanceId;
                var unit = post.Unit;
                if (unit.Role != DefenderRole.Tower)
                {
                    deployedModels.Add(cell, unit.Role == DefenderRole.Duelist ? BuildGuard(c) : BuildBarrier(c));
                    continue;
                }
                if (unit == Roster.Watch)
                {
                    deployedModels.Add(cell, BuildWatchtower(c));
                    continue;
                }
                var stand = Shape("Beacon", PrimitiveType.Cylinder, c+Vector3.up*.28f, new Vector3(.57f,.28f,.57f), "143147");
                Shape("Lens", PrimitiveType.Cylinder, c+Vector3.up*.62f, new Vector3(.68f,.08f,.68f), Gold).SetParent(stand, true);
                Shape("Light", PrimitiveType.Sphere, c+Vector3.up*.93f, Vector3.one*.4f, "FFF1BB").SetParent(stand, true);
                deployedModels.Add(cell, stand);
            }
            if (map.Network != null)
                for (int i = 0; i < vacant.Length; i++) vacant[i].gameObject.SetActive(!deployedModels.ContainsKey(i));
        }

        private Transform BuildEnemy(Runner enemy)
        {
            if (enemy.Airborne) return Glider(enemy.Enemy == EnemyCatalog.Striker);
            if (enemy.Enemy != EnemyCatalog.Brute)
                return Shape("Raider", PrimitiveType.Sphere, Vector3.zero, Vector3.one, Coral);

            var armor = Shape("Brute", PrimitiveType.Cube, Vector3.zero, Vector3.one, "BE4675");
            Shape("Crest", PrimitiveType.Cube, Vector3.up * .52f,
                new Vector3(.3f, .12f, .94f), Gold).SetParent(armor, false);
            return armor;
        }

        private void DrawRunners(float alpha)
        {
            active.Clear();
            float scale = map.Network?.Plan.UsesFormations == true ? .8f : 1f;
            foreach (var enemy in battle.Runners)
            {
                long id = enemy.InstanceId;
                bool fresh = !units.TryGetValue(id, out var body);
                if (fresh)
                {
                    body = BuildEnemy(enemy);
                    float size = enemy.Enemy == EnemyCatalog.Brute ? .58f : .49f;
                    body.localScale = Vector3.one * (size * scale);
                    units.Add(id, body);
                }
                active.Add(id);
                body.position = Position(enemy, alpha);
                if (enemy.Airborne) OrientGlider(body, enemy, alpha, fresh);
            }
            if (active.Count == units.Count) return;
            foreach (long id in units.Keys.Where(id => !active.Contains(id)).ToArray())
            {
                units[id].gameObject.SetActive(false);
                Release(units[id].gameObject);
                units.Remove(id);
            }
        }

        private static Color ColorOf(string hex)
        {
            ColorUtility.TryParseHtmlString("#"+hex, out var color);
            return color;
        }

        private Transform Shape(string name, PrimitiveType type, Vector3 pos, Vector3 scale, string color)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            Release(obj.GetComponent<Collider>());
            obj.transform.SetParent(root.transform, false);
            obj.transform.position = pos;
            obj.transform.localScale = scale;
            if (!palette.TryGetValue(color, out var mat))
            {
                mat = new Material(source) { color = ColorOf(color) };
                palette.Add(color, mat);
            }
            obj.GetComponent<Renderer>().sharedMaterial = mat;
            return obj.transform;
        }

        public void SetVisible(bool visible) => root.SetActive(visible);

        // EditMode panels have no end-of-frame destruction pass.
        private static void Release(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            battle.Hit -= RecordHit;
            overlay.generateVisualContent -= PaintCombat;
            // Scene unload can destroy this independent root before the player.
            if (root != null)
            {
                root.SetActive(false);
                Release(root);
            }
            foreach (var material in palette.Values) Release(material);
        }
    }
}
