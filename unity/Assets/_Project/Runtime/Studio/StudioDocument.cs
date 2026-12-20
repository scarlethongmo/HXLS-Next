using Hxls.Content;

namespace Hxls.Player
{
    // One identity per open document. The player can observe a revision, never edit it.
    public sealed class StudioDocument
    {
        internal DraftEditor Editor { get; }
        public StageDraft Current => Editor.Current;
        public bool Dirty => Editor.Dirty;
        public bool CanUndo => Editor.CanUndo;
        public bool CanRedo => Editor.CanRedo;
        public int RejectedCell => Editor.RejectedCell;

        internal StudioDocument(StageDraft draft) => Editor = new DraftEditor(draft);
    }
}
