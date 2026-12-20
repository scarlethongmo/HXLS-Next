using UnityEngine.InputSystem;

namespace Hxls.Player
{
    internal enum StudioCommand
    {
        None, Guide, CancelTrace, ClosePage, Refresh, Leave, DeleteSite, Play, Save, SaveCopy, Undo, Redo
    }

    // Only the active workspace reads these shortcuts. Overlays and the catalog consume theirs first.
    internal sealed class StudioTools
    {
        private readonly RouteCanvas canvas;
        private readonly WaveTimeline lanes;
        private readonly StudioFields fields;

        public StudioTools(RouteCanvas canvas, WaveTimeline lanes, StudioFields fields)
        {
            this.canvas = canvas;
            this.lanes = lanes;
            this.fields = fields;
        }

        public void Commit()
        {
            fields.Commit();
            canvas.Finish();
        }

        public StudioCommand Read(Keyboard keys)
        {
            bool typing = fields.Typing;
            if (keys.escapeKey.wasPressedThisFrame) return Escape(typing);
            if (canvas.Tracing)
            {
                // A step back edits the unfinished path, never the draft's undo stack.
                if (!typing && keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame) canvas.StepBack();
                return StudioCommand.None;
            }
            if (!typing && canvas.EditingSites && keys.deleteKey.wasPressedThisFrame) return StudioCommand.DeleteSite;
            if (keys.f5Key.wasPressedThisFrame)
            {
                Commit();
                return StudioCommand.Play;
            }
            if (!keys.ctrlKey.isPressed) return StudioCommand.None;
            if (keys.sKey.wasPressedThisFrame)
            {
                Commit();
                return keys.shiftKey.isPressed ? StudioCommand.SaveCopy : StudioCommand.Save;
            }
            if (typing) return StudioCommand.None;
            if (keys.zKey.wasPressedThisFrame)
            {
                canvas.Finish();
                return keys.shiftKey.isPressed ? StudioCommand.Redo : StudioCommand.Undo;
            }
            if (keys.yKey.wasPressedThisFrame)
            {
                canvas.Finish();
                return StudioCommand.Redo;
            }
            return StudioCommand.None;
        }

        private StudioCommand Escape(bool typing)
        {
            if (typing)
            {
                Commit();
                return StudioCommand.None;
            }
            if (canvas.EndFlightDrag(false)) return StudioCommand.Guide;
            if (canvas.Tracing) return StudioCommand.CancelTrace;
            if (lanes.Cancel()) return StudioCommand.Guide;
            if (canvas.EditingSites || canvas.EditingPlan) return StudioCommand.ClosePage;
            if (canvas.Linking)
            {
                canvas.EndLink();
                return StudioCommand.Refresh;
            }
            canvas.Finish();
            return StudioCommand.Leave;
        }
    }
}
