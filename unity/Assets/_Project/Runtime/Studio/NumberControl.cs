using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal sealed class NumberControl
    {
        private readonly int min;
        private int max;
        private readonly IntegerField field;
        private readonly Label description;
        private readonly Button less, more;
        private readonly Action changed;
        public int Value => field.value;

        public NumberControl(VisualElement parent, string id, string caption, int min, int max, Action changed = null)
        {
            this.min = min;
            this.max = max;
            this.changed = changed;
            var row = new VisualElement { name = id + "-row" };
            row.AddToClassList("stepper");
            var title = new VisualElement();
            title.AddToClassList("spacer");
            title.Add(new Label(caption) { name = id + "-caption" });
            description = new Label($"{min} – {max}");
            description.AddToClassList("caption");
            title.Add(description);
            row.Add(title);
            less = new Button(() => Change(Value - 1)) { name = id + "-minus", text = "−" };
            more = new Button(() => Change(Value + 1)) { name = id + "-plus", text = "+" };
            row.Add(less);
            field = new IntegerField { name = id, isDelayed = true, maxLength = 6 };
            field.RegisterValueChangedCallback(e =>
            {
                // A delayed event can outlive a silent refresh for another document or group.
                if (e.newValue == field.value) Change(e.newValue);
            });
            row.Add(field);
            row.Add(more);
            parent.Add(row);
        }

        private void Change(int value)
        {
            Set(value);
            changed?.Invoke();
        }

        public void Set(int value, string note = null, int? maximum = null)
        {
            if (maximum.HasValue) max = maximum.Value;
            value = Mathf.Clamp(value, min, max);
            field.SetValueWithoutNotify(value);
            less.SetEnabled(value > min);
            more.SetEnabled(value < max);
            description.text = note ?? $"{min} – {max}";
        }
    }
}
