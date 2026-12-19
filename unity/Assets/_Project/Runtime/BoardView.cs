using System;
using System.Collections.Generic;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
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
        private readonly Dictionary<int, Transform> units = new Dictionary<int, Transform>();
        private readonly Dictionary<int, Transform> deployedModels = new Dictionary<int, Transform>();
        private readonly Dictionary<int, Defender> displayed = new Dictionary<int, Defender>();
        private readonly HashSet<int> active = new HashSet<int>();
        private readonly Transform highlight;
        private const string Teal = "56F5D3", Gold = "FFC776", Coral = "FF795D";

        public BoardView(Battle battle, Material source, Camera camera)
        {
            this.battle = battle;
            this.source = source;
            this.camera = camera;
            map = battle.Map;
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

        private Vector3 Position(Runner unit, float alpha)
        {
            if (unit.Route != null)
            {
                var p = unit.Route.PositionAt(RouteDistance(unit, alpha), unit.Lateral);
                float y = unit.Airborne ? FlightHeight : unit.HeldAt < 0 ? .39f : .56f;
                return World(p) + Vector3.up * y;
            }
            int index = unit.Progress / map.TravelTicks;
            float t = (unit.Progress % map.TravelTicks + alpha) / map.TravelTicks;
            return Vector3.Lerp(Center(map.Route[index]), Center(map.Route[index+1]), t) + Vector3.up*.36f;
        }

        public float PixelsPerTile => camera.pixelHeight / (2 * camera.orthographicSize);
        public Vector2 ScreenPoint(int cell) => camera.WorldToScreenPoint(Placement(cell));

        public int Pick(Vector2 cursor)
        {
            if (map.Network != null) return PickSite(cursor);
            var ray = camera.ScreenPointToRay(cursor);
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float d)) return -1;
            var p = ray.GetPoint(d);
            int x = Mathf.FloorToInt(p.x + map.Width*.5f), y = Mathf.FloorToInt(map.Height*.5f - p.z);
            return x >= 0 && y >= 0 && x < map.Width && y < map.Height ? y*map.Width + x : -1;
        }

        public void Fire(int cell, Runner target)
        {
            var a = Placement(cell) + Vector3.up*.96f;
            var b = Position(target, 0);
            var beam = Shape("Pulse", PrimitiveType.Cube, (a+b)/2, new Vector3(.06f,.06f,(b-a).magnitude), Gold);
            beam.rotation = Quaternion.LookRotation(b-a);
            Object.Destroy(beam.gameObject, .09f);
        }

        public void Draw(int hover, float alpha, Defender preview = null)
        {
            // Reserve the deployment dock in screen pixels. Project and pick
            // through the same camera, including after a live window resize.
            float width = Mathf.Max(1, camera.pixelWidth);
            float height = Mathf.Max(1, camera.pixelHeight);
            float dock = map.Network != null && battle.State == Phase.Planning ? 288 : 0;
            float across = .96f * map.Width + .31f * map.Height + 1;
            float down = .96f * map.Height + .31f * map.Width + 1;
            camera.orthographicSize = Mathf.Max(down * .46f * height / Mathf.Max(1, height - 164),
                across * .54f * height / Mathf.Max(1, width - dock));
            camera.transform.position = -camera.transform.forward * 25 +
                camera.transform.right * (dock * camera.orthographicSize / height);
            if (map.Network != null) ShowSite(hover, preview);
            else
            {
                highlight.gameObject.SetActive(hover >= 0 && !map.Route.Contains(hover));
                if (hover >= 0) highlight.position = Center(hover);
            }
            DrawRunners(alpha);
        }

        public void SyncDeployments()
        {
            foreach (var cell in deployedModels.Keys.Where(i => !battle.DeploymentOrder.Contains(i) ||
                displayed[i] != battle.UnitAt(i)).ToArray())
            {
                deployedModels[cell].gameObject.SetActive(false);
                Object.Destroy(deployedModels[cell].gameObject);
                displayed.Remove(cell);
                deployedModels.Remove(cell);
            }
            foreach (int cell in battle.DeploymentOrder)
            {
                if (deployedModels.ContainsKey(cell)) continue;
                var c = Placement(cell);
                var unit = displayed[cell] = battle.UnitAt(cell);
                if (unit != null && unit.Role != DefenderRole.Tower)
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

        private void DrawRunners(float alpha)
        {
            active.Clear();
            // The life indicator must have the same size in both lanes and on the centerline.
            float scale = map.Network?.Plan.UsesFormations == true ? .8f : 1f;
            foreach (var enemy in battle.Runners)
            {
                if (!units.TryGetValue(enemy.Id, out var body))
                {
                    body = enemy.Airborne ? Glider() : Shape("Drifter", PrimitiveType.Sphere, Vector3.zero, Vector3.one,
                        enemy.Route == null ? Coral : RouteColor(enemy.Route));
                    units.Add(enemy.Id, body);
                }
                active.Add(enemy.Id);
                body.position = Position(enemy, alpha);
                float size = .27f + enemy.Life * .06f;
                body.localScale = Vector3.one * (size * scale);
                if (enemy.Airborne) OrientGlider(body, enemy, alpha);
            }
            foreach (var pair in units)
                if (pair.Value.gameObject.activeSelf && !active.Contains(pair.Key)) pair.Value.gameObject.SetActive(false);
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
            Object.Destroy(obj.GetComponent<Collider>());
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

        public void Dispose()
        {
            // Scene unload can destroy this independent root before the player.
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
            foreach (var material in palette.Values) Object.Destroy(material);
        }
    }
}
