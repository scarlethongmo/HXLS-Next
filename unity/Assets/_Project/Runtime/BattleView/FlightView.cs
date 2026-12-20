using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;

namespace Hxls.Player
{
    internal sealed partial class BoardView
    {
        private const string FlightColor = "79DEFF";
        private const float FlightHeight = 1.95f;

        // Both the flight dashes and the range circle show map-space distance.
        // Altitude only affects the model and the endpoint of the beam.
        private void FlightMark(Vector3 a, Vector3 b, float width)
        {
            var bar = Bar("Flight path", a, b, width, .022f, FlightColor);
            bar.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void DrawFlightPath(RoadRoute route)
        {
            var up = Vector3.up * .105f;
            int stride = Mathf.Max(44, (route.Length + 95) / 96);
            for (int d = 0; d < route.Length; d += stride)
            {
                var a = World(route.PositionAt(d)) + up;
                var b = World(route.PositionAt(d + stride * 3 / 5)) + up;
                if ((b-a).sqrMagnitude < .0001f) continue;
                FlightMark(a, b, .067f);
            }
            if (route.Length < 240) return;
            foreach (int d in new[] { route.Length / 4, route.Length * 3 / 4 })
            {
                var along = (World(route.PositionAt(d+15)) - World(route.PositionAt(d-15))).normalized;
                if (along == Vector3.zero) continue;
                var side = Vector3.Cross(along, Vector3.up) * .145f;
                var tip = World(route.PositionAt(d)) + up + Vector3.up * .017f + along * .12f;
                FlightMark(tip - along * .22f + side, tip, .057f);
                FlightMark(tip - along * .22f - side, tip, .057f);
            }
        }

        private Transform Glider(bool striker)
        {
            var body = new GameObject(striker ? "Striker" : "Glider").transform;
            body.SetParent(root.transform, false);
            // The first child follows the ground while the rest turn with the hull.
            var shadow = Disk("Projection", Vector3.zero, .78f, .03f, "103042");
            shadow.SetParent(body, false);
            Disk("Locator", Vector3.up * .025f, .29f, .03f, FlightColor).SetParent(shadow, true);
            Shape("Hull", PrimitiveType.Sphere, Vector3.zero,
                new Vector3(.43f, .38f, 1.48f), striker ? "DC5576" : "DCFBFF").SetParent(body, false);
            Shape("Canopy", PrimitiveType.Sphere, new Vector3(0, .13f, .19f),
                new Vector3(.35f, .32f, .49f), Coral).SetParent(body, false);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var tip = new Vector3(.55f * sign, .09f, -.4f);
                Bar("Wing", tip, new Vector3(0, 0, .22f), .278f, .138f,
                    striker ? Gold : FlightColor).SetParent(body, false);
                if (striker)
                    Shape("Pod", PrimitiveType.Cube, new Vector3(.5f * sign, .12f, -.06f),
                        new Vector3(.24f, .23f, 1.1f), "FF804E").SetParent(body, false);
            }
            return body;
        }

        private void OrientGlider(Transform body, Runner unit, float alpha, bool fresh)
        {
            // A batch can first reveal an already stationary attacker.
            if (fresh || unit.LastAdvance > 0)
            {
                int d = (unit.RoadProgress - Mathf.RoundToInt((1 - alpha) * unit.LastAdvance)) / map.TravelTicks;
                var tangent = World(unit.Route.PositionAt(d + 12, unit.Lateral)) -
                    World(unit.Route.PositionAt(d - 12, unit.Lateral));
                if (tangent.sqrMagnitude > .0001f) body.rotation = Quaternion.LookRotation(tangent);
            }
            body.GetChild(0).position = body.position - Vector3.up * (FlightHeight - .133f);
        }
    }
}
