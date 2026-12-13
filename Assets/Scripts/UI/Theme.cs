using UnityEngine;

namespace DrivingClass
{
    public static class Theme
    {
        public static Color Hex(string hex)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(hex, out c)) c = Color.magenta;
            return c;
        }

        public static readonly Color Bg = Hex("#0E141C");
        public static readonly Color Panel = Hex("#1A2331");
        public static readonly Color PanelAlt = Hex("#253146");
        public static readonly Color Accent = Hex("#FFB703");
        public static readonly Color Blue = Hex("#2A9FD6");
        public static readonly Color Green = Hex("#3DBE8B");
        public static readonly Color Red = Hex("#E5484D");
        public static readonly Color DangerBg = Hex("#4A2630");
        public static readonly Color Fg = Hex("#F2F5F9");
        public static readonly Color Dim = Hex("#9AA9BD");
        public static readonly Color Dark = Hex("#10141A");
        public static readonly Color Road = Hex("#171C25");
        public static readonly Color Overlay = new Color(0f, 0f, 0f, 0.72f);
    }
}
