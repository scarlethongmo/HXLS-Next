using Hxls.Content;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    // Resolution-independent marks shared by the tools, route and miniature previews.
    internal static class StudioArt
    {
        public static readonly Color Mint = new Color32(103, 237, 201, 255);
        public static readonly Color Coral = new Color32(255, 145, 111, 255);
        public static readonly Color Ink = new Color32(12, 42, 52, 255);
        public static readonly Color Warning = new Color32(255, 108, 98, 255);
        public static readonly Color Blue = new Color32(115, 198, 255, 255);
        public static readonly Color FlightBlue = new Color32(111, 218, 255, 255);
        public static readonly Color Gold = new Color32(255, 207, 116, 255);

        private static readonly Color[] PathColors =
        {
            Coral, Blue, Gold, new Color32(193, 159, 255, 255), new Color32(156, 222, 125, 255),
            new Color32(253, 142, 192, 255), new Color32(112, 221, 228, 255), new Color32(242, 240, 176, 255)
        };
        public static Color PathColor(int index) => PathColors[index % PathColors.Length];

        public static Color RouteTint(RoadPlan plan, int index) =>
            plan.Routes[index].IsAir ? FlightBlue : PathColor(index);

        public static string RouteLabel(RoadRoute route) =>
            route.IsAir ? PlayerText.T("空 · ", "Air · ") + route.Name : route.Name;

        public static Color Branch(int index) => index % 2 == 0 ? Coral : Blue;

        public static void Junction(Painter2D p, Vector2 at, float size)
        {
            Dot(p, Mint, at, size);
            Dot(p, Ink, at, size * .73f);
            Dot(p, Mint, at, size * .4f);
        }

        public static void Post(Painter2D p, Vector2 at, float size, bool ground)
        {
            if (!ground)
            {
                Dot(p, Gold, at, size);
                Dot(p, Ink, at, size * .75f);
                Dot(p, Gold, at, size * .34f);
                return;
            }
            var x = Vector2.right * size;
            var y = Vector2.up * size;
            Polygon(p, Gold, at-x-y*.9f, at+x-y*.9f, at+x+y*.35f, at+y*1.1f, at-x+y*.35f);
            Line(p, Ink, size*.24f, at-x*.45f, at+x*.45f);
        }

        public static void Line(Painter2D p, Color color, float width, params Vector2[] points)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.Stroke();
        }

        public static void Dot(Painter2D p, Color color, Vector2 at, float r)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(at, r, Angle.Degrees(0), Angle.Degrees(360));
            p.Fill();
        }

        public static void Polygon(Painter2D p, Color color, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.ClosePath();
            p.Fill();
        }

        public static void Marker(Painter2D p, Vector2 at, float size, bool start)
        {
            if (start)
            {
                Dot(p, Coral, at, size);
                Dot(p, Ink, at, size * .54f);
                Dot(p, Coral, at, size * .24f);
            }
            else
            {
                var x = Vector2.right * size;
                var y = Vector2.up * size;
                Polygon(p, Mint, at - x, at - y, at + x, at + y);
                Polygon(p, Ink, at - x * .51f, at - y * .51f, at + x * .51f, at + y * .51f);
            }
        }

        public static void ButtonIcon(Button button, string icon, string caption)
        {
            button.text = "";
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("glyph");
            mark.generateVisualContent += ctx => Icon(ctx.painter2D, button.resolvedStyle.color, icon);
            button.Add(mark);
            if (caption.Length == 0) return;
            mark.AddToClassList("with-text");
            button.Add(new Label(caption) { pickingMode = PickingMode.Ignore });
        }

        public static void Logo(Painter2D p)
        {
            Line(p, Mint, 2.5f, new Vector2(3, 18), new Vector2(18, 26), new Vector2(33, 18));
            Line(p, Mint, 2.5f, new Vector2(3, 25), new Vector2(18, 33), new Vector2(33, 25));
            Polygon(p, Mint, new Vector2(2, 11), new Vector2(18, 2), new Vector2(34, 11), new Vector2(18, 20));
            Marker(p, new Vector2(18, 11), 6, false);
        }

        private static void Icon(Painter2D p, Color c, string icon)
        {
            Vector2 V(float x, float y) => new Vector2(x, y);
            void Draw(params Vector2[] pts) => Line(p, c, 1.9f, pts);
            switch (icon)
            {
                case "exit":
                    Draw(V(10,4), V(3,11), V(10,18)); Draw(V(3,11), V(20,11)); break;
                case "new":
                    Draw(V(11,3), V(11,19)); Draw(V(3,11), V(19,11)); break;
                case "twinwake":
                    Draw(V(2,4), V(6,4), V(12,11), V(20,11)); Draw(V(2,18), V(6,18), V(12,11));
                    Draw(V(17,8), V(20,11), V(17,14)); break;
                case "place-entry": Marker(p, V(11,11),9,true); break;
                case "place-core": Marker(p, V(11,11),10,false); break;
                case "plan-waves":
                    Draw(V(2,5), V(20,5)); Draw(V(2,11), V(20,11)); Draw(V(2,17), V(20,17));
                    Dot(p,c,V(7,5),2.8f); Dot(p,c,V(15,11),2.8f); Dot(p,c,V(10,17),2.8f); break;
                case "plan-routes":
                case "link":
                    Draw(V(3,17), V(11,5), V(19,13));
                    Dot(p,c,V(3,17),3); Dot(p,c,V(11,5),3); Dot(p,c,V(19,13),3); break;
                case "site-ground": Post(p, V(11,11), 9, true); break;
                case "site-platform": Post(p, V(11,11), 10, false); break;
                case "site-select": case "move-point":
                    Draw(V(11,2),V(11,20)); Draw(V(2,11),V(20,11));
                    Draw(V(8,5),V(11,2),V(14,5)); Draw(V(8,17),V(11,20),V(14,17));
                    Draw(V(5,8),V(2,11),V(5,14)); Draw(V(17,8),V(20,11),V(17,14)); break;
                case "sketch-snap": case "snap":
                    Draw(V(7,2), V(7,20)); Draw(V(15,2), V(15,20));
                    Draw(V(2,7), V(20,7)); Draw(V(2,15), V(20,15)); break;
                case "open":
                    Draw(V(2,18), V(2,4), V(9,4), V(11,7), V(19,7), V(19,10));
                    Draw(V(2,18), V(5,10), V(21,10), V(18,18), V(2,18)); break;
                case "save":
                    Draw(V(3,3), V(15,3), V(19,7), V(19,19), V(3,19), V(3,3));
                    Draw(V(7,3), V(7,8), V(14,8), V(14,3)); Draw(V(7,18), V(7,12), V(15,12), V(15,18)); break;
                case "save-copy":
                    Draw(V(7,7), V(19,7), V(19,19), V(7,19), V(7,7));
                    Draw(V(3,15), V(3,3), V(15,3)); Draw(V(10,13), V(16,13)); Draw(V(13,10), V(13,16)); break;
                case "test":
                    Polygon(p, c, V(5,2), V(20,11), V(5,20)); break;
                case "draw":
                    Draw(V(3,19), V(4,14), V(16,2), V(20,6), V(8,18), V(3,19)); Draw(V(13,5), V(17,9)); break;
                case "erase":
                    Draw(V(2,13), V(12,3), V(20,11), V(12,19), V(8,19), V(2,13));
                    Draw(V(7,8), V(15,16)); Draw(V(10,19), V(20,19)); break;
                case "undo": case "redo":
                    float X(float x) => icon == "undo" ? x : 22 - x;
                    Draw(V(X(9),3), V(X(3),9), V(X(9),15));
                    Draw(V(X(3),9), V(X(15),9), V(X(19),13), V(X(19),18)); break;
                case "remove": case "clear":
                    Draw(V(3,6), V(19,6)); Draw(V(8,3), V(14,3));
                    Draw(V(5,6), V(6,19), V(16,19), V(17,6));
                    Draw(V(9,10), V(9,15)); Draw(V(13,10), V(13,15)); break;
            }
        }
    }
}
