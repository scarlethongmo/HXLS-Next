using System;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    // A held pointer belongs to the controls and selection it pressed. Navigation
    // submit is a fresh gesture even when the previous pointer never came up.
    internal sealed class BattleButtons
    {
        public Func<bool> IsCurrent { private get; set; }
        public bool IgnoreMultiClick { private get; set; }
        private int revision;
        public void CancelGestures() => revision++;

        public Button Replace(VisualElement root, string name, Action activate)
        {
            var old = root.Q<Button>(name);
            var parent = old.parent;
            var button = new Button { name = name };
            foreach (string style in old.GetClasses()) button.AddToClassList(style);
            parent.Insert(parent.IndexOf(old), button);
            old.SetEnabled(false);
            old.RemoveFromHierarchy();
            Bind(button, activate);
            return button;
        }

        internal void Bind(Button button, Action activate)
        {
            var current = IsCurrent;
            int pressed = -1;
            button.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                pressed = (IgnoreMultiClick || button.name == "lesson-confirm") &&
                    evt.clickCount > 1 && button.name != "pace" ? -1 : revision;
            }, TrickleDown.TrickleDown);
            button.RegisterCallback<NavigationSubmitEvent>(_ => pressed = revision, TrickleDown.TrickleDown);
            button.clicked += () =>
            {
                if (pressed != revision || current?.Invoke() == false || button.panel == null || !button.enabledInHierarchy) return;
                pressed = -1;
                activate();
            };
        }
    }
}
