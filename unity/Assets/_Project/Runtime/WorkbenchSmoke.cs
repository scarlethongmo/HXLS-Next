using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed partial class StudioSmoke
    {
        private IEnumerator CheckWorkbench(string left, string right, string center, string button,
            int leftWidth, int rightWidth)
        {
            var studio = root.Q("studio");
            Rect Bounds(string name) => root.Q(name).worldBound;
            void Docks()
            {
                Require(Mathf.Abs(Bounds(left).width - leftWidth) < 1 &&
                    Mathf.Abs(Bounds(right).width - rightWidth) < 1, "fixed tool widths " + left);
                Require(Bounds(left).xMax <= Bounds(center).xMin && Bounds(center).xMax <= Bounds(right).xMin,
                    "workspace between tools " + center);
            }
            Docks();
            var canvas = Bounds(center);
            var control = Bounds(button);
            var field = Bounds(center == "map" ? "map-title" : "map-card-0");
            studio.style.flexGrow = 0;
            studio.style.width = studio.worldBound.width - 80;
            studio.style.height = studio.worldBound.height - 48;
            yield return null;
            yield return null;
            Docks();
            var smaller = Bounds(center);
            Require(Mathf.Abs(canvas.width - smaller.width - 80) < 1 &&
                Mathf.Abs(canvas.height - smaller.height - 48) < 1 &&
                Vector2.Distance(control.size, Bounds(button).size) < 1 &&
                Vector2.Distance(field.size, Bounds(center == "map" ? "map-title" : "map-card-0").size) < 1,
                $"only canvas resizes: {center} {canvas.size} -> {smaller.size}, button {Bounds(button).size}");
            studio.style.width = StyleKeyword.Null;
            studio.style.height = StyleKeyword.Null;
            studio.style.flexGrow = StyleKeyword.Null;
            yield return null;
            yield return null;
            Docks();
            Require(Vector2.Distance(canvas.size, Bounds(center).size) < 1, "restore workspace");
            Debug.Log($"HXLS_DOCKS Passed {center} {canvas.size} -> {smaller.size} button={control.size}");
        }
    }
}
