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
        private readonly FloatField decimalField;
        private readonly int scale;
        private readonly Label description;
        private readonly Button less, more;
        private readonly Action changed;
        public int Value => field != null ? field.value : ToUnits(decimalField.value);

        private int ToUnits(float value) => float.IsFinite(value)
            ? Mathf.RoundToInt(Mathf.Clamp(value * scale, min, max)) : min;

        public NumberControl(VisualElement parent, string id, string caption, int min, int max, Action changed = null,
            int scale = 1, int step = 1)
        {
            this.min = min;
            this.scale = scale;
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
            less = new Button(() => Change(Value - step)) { name = id + "-minus", text = "−" };
            more = new Button(() => Change(Value + step)) { name = id + "-plus", text = "+" };
            row.Add(less);
            if (scale == 1)
            {
                field = new IntegerField { name = id, isDelayed = true, maxLength = 6 };
                field.RegisterValueChangedCallback(e => Change(e.newValue));
                row.Add(field);
            }
            else
            {
                // The player enters tiles. Only integer map units enter the draft.
                decimalField = new FloatField { name = id, isDelayed = true, maxLength = 6, formatString = "0.00" };
                decimalField.RegisterValueChangedCallback(e => Change(ToUnits(e.newValue)));
                row.Add(decimalField);
            }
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
            if (field != null) field.SetValueWithoutNotify(value);
            else decimalField.SetValueWithoutNotify((float)value / scale);
            less.SetEnabled(value > min);
            more.SetEnabled(value < max);
            description.text = note ?? (scale == 1 ? $"{min} – {max}" : $"{(float)min/scale:0.00} – {(float)max/scale:0.00}");
        }
    }
}
