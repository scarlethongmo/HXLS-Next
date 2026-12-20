using Hxls.Content;

namespace Hxls.Player
{
    // One identity per open document. The player can observe a revision, never edit it.
    public sealed class StudioDocument
    {
        private DraftFile revision;
        private StageDraft restorePoint;

        internal DraftEditor Editor { get; }
        public StageDraft Current => Editor.Current;
        public bool Dirty => Editor.Dirty;
        public bool CanUndo => Editor.CanUndo;
        public bool CanRedo => Editor.CanRedo;
        public int RejectedCell => Editor.RejectedCell;

        // An untouched new map has no file yet, but does not need a discard prompt.
        internal string FileName => revision?.Name;
        internal bool Pending => revision == null || Dirty;
        internal bool LegacySites => revision?.LegacySites == true;

        internal StudioDocument(StageDraft draft) : this(draft, null) { }

        private StudioDocument(StageDraft draft, DraftFile saved)
        {
            revision = saved;
            restorePoint = draft;
            Editor = new DraftEditor(draft);
        }

        internal static StudioDocument Copy(StageDraft draft) =>
            new StudioDocument(draft.CopyAs(DraftLibrary.NewId()));

        internal static StudioDocument Open(DraftFile file) =>
            file.Owned ? new StudioDocument(file.Draft, file) : Copy(file.Draft);

        internal StudioDocument Discard() => new StudioDocument(restorePoint, revision);

        internal StudioDocument Save(DraftLibrary library, bool copy = false)
        {
            if (copy)
            {
                var saved = library.Save(Current.CopyAs(DraftLibrary.NewId()), null);
                return new StudioDocument(saved.Draft, saved);
            }

            // Only a successful write advances the checkpoint. Keep the existing undo stack.
            revision = library.Save(Current, revision);
            restorePoint = Current;
            Editor.MarkSaved();
            return this;
        }
    }
}
