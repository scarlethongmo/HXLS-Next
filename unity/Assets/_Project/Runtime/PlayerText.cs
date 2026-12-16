using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    internal static class PlayerText
    {
        private static bool chinese;
        public static string T(string zh, string en) => chinese ? zh : en;

        // Use an installed font, never package a font from the host machine.
        public static Font Configure(VisualElement root, bool english)
        {
            chinese = false;
            if (english) return null;
            var installed = Font.GetOSInstalledFontNames();
            foreach (var name in new[] { "Microsoft YaHei", "微软雅黑", "Microsoft YaHei UI", "Noto Sans SC", "SimHei" })
            {
                if (Array.IndexOf(installed, name) < 0) continue;
                var font = Font.CreateDynamicFontFromOSFont(name, 20);
                if (font != null && font.HasCharacter('关'))
                {
                    root.style.unityFontDefinition = FontDefinition.FromFont(font);
                    chinese = true;
                    return font;
                }
                if (font != null) UnityEngine.Object.Destroy(font);
            }
            return null;
        }
    }
}
