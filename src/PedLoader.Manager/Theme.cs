using System.Drawing;

namespace PedLoader.Manager
{
    internal sealed class Palette
    {
        public string Name;
        public bool IsDark;
        public Color Window;
        public Color Surface;
        public Color SurfaceAlt;
        public Color SurfaceLog;
        public Color Border;
        public Color BorderSubtle;
        public Color BorderFocus;
        public Color Text;
        public Color TextMuted;
        public Color TextDim;
        public Color Accent;
        public Color OnAccent;
        public Color Danger;
        public Color DangerBg;
        public Color Warning;
        public Color Success;
        public Color Input;
        public Color Selection;
        public Color Hover;
    }

    internal static class Theme
    {
        public static readonly Palette Dark = new Palette
        {
            Name = "dark",
            IsDark = true,
            Window = Color.FromArgb(9, 9, 11),
            Surface = Color.FromArgb(17, 17, 20),
            SurfaceAlt = Color.FromArgb(24, 24, 28),
            SurfaceLog = Color.FromArgb(12, 12, 15),
            Border = Color.FromArgb(39, 39, 44),
            BorderSubtle = Color.FromArgb(30, 30, 34),
            BorderFocus = Color.FromArgb(96, 96, 108),
            Text = Color.FromArgb(244, 244, 245),
            TextMuted = Color.FromArgb(148, 148, 158),
            TextDim = Color.FromArgb(98, 98, 108),
            Accent = Color.FromArgb(244, 244, 245),
            OnAccent = Color.FromArgb(9, 9, 11),
            Danger = Color.FromArgb(228, 100, 92),
            DangerBg = Color.FromArgb(38, 20, 20),
            Warning = Color.FromArgb(229, 164, 59),
            Success = Color.FromArgb(74, 210, 128),
            Input = Color.FromArgb(13, 13, 16),
            Selection = Color.FromArgb(34, 34, 40),
            Hover = Color.FromArgb(27, 27, 32)
        };

        public static readonly Palette Light = new Palette
        {
            Name = "light",
            IsDark = false,
            Window = Color.FromArgb(244, 244, 246),
            Surface = Color.FromArgb(255, 255, 255),
            SurfaceAlt = Color.FromArgb(236, 236, 240),
            SurfaceLog = Color.FromArgb(250, 250, 252),
            Border = Color.FromArgb(218, 218, 226),
            BorderSubtle = Color.FromArgb(232, 232, 238),
            BorderFocus = Color.FromArgb(156, 156, 168),
            Text = Color.FromArgb(24, 24, 28),
            TextMuted = Color.FromArgb(100, 100, 112),
            TextDim = Color.FromArgb(142, 142, 154),
            Accent = Color.FromArgb(24, 24, 28),
            OnAccent = Color.FromArgb(255, 255, 255),
            Danger = Color.FromArgb(190, 56, 48),
            DangerBg = Color.FromArgb(252, 238, 236),
            Warning = Color.FromArgb(166, 110, 18),
            Success = Color.FromArgb(31, 138, 76),
            Input = Color.FromArgb(255, 255, 255),
            Selection = Color.FromArgb(232, 232, 238),
            Hover = Color.FromArgb(242, 242, 246)
        };

        private static Color? _customAccent;
        private static Color? _customText;

        public static Palette Current { get; private set; } = Dark;

        public static void Use(string name)
        {
            bool useLight = string.Equals(name, "light", System.StringComparison.OrdinalIgnoreCase);
            Current = useLight ? Light : Dark;

            // Default accent mirrors cleanly between monochrome dark (white) and
            // monochrome light (near-black) unless the user chose a custom accent.
            if (_customAccent.HasValue)
            {
                Current.Accent = _customAccent.Value;
                Current.OnAccent = ContrastFor(_customAccent.Value);
            }
            else
            {
                Current.Accent = useLight ? Color.FromArgb(24, 24, 28) : Color.FromArgb(244, 244, 245);
                Current.OnAccent = useLight ? Color.FromArgb(255, 255, 255) : Color.FromArgb(9, 9, 11);
            }

            // Reset text to the active theme default on mode switch so dark-mode
            // white text can never become invisible on a light background.
            Current.Text = useLight ? Color.FromArgb(24, 24, 28) : Color.FromArgb(244, 244, 245);
            if (_customText.HasValue)
            {
                bool textIsLight = PerceivedLuminance(_customText.Value) > 0.55f;
                if (textIsLight == Current.IsDark)
                {
                    Current.Text = _customText.Value;
                }
            }
        }

        public static bool HasCustomAccent { get { return _customAccent.HasValue; } }
        public static bool HasCustomText { get { return _customText.HasValue; } }

        /// <summary>Applies the accent/text colours chosen by the user to the active palette.</summary>
        public static void ApplyCustomColors(Color? accent, Color? text)
        {
            if (accent.HasValue)
            {
                // Ignore pure monochrome defaults so switching themes cleanly mirrors them
                // instead of placing white buttons on a light background (or vice versa).
                bool isDefaultDarkWhite = accent.Value.R >= 242 && accent.Value.G >= 242 && accent.Value.B >= 242;
                bool isDefaultLightBlack = accent.Value.R <= 30 && accent.Value.G <= 30 && accent.Value.B <= 30;
                if (isDefaultDarkWhite || isDefaultLightBlack)
                {
                    _customAccent = null;
                    Current.Accent = Current.IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(24, 24, 28);
                    Current.OnAccent = Current.IsDark ? Color.FromArgb(9, 9, 11) : Color.FromArgb(255, 255, 255);
                }
                else
                {
                    _customAccent = accent.Value;
                    Current.Accent = accent.Value;
                    Current.OnAccent = ContrastFor(accent.Value);
                }
            }

            if (text.HasValue)
            {
                bool isDefaultDarkWhite = text.Value.R >= 242 && text.Value.G >= 242 && text.Value.B >= 242;
                bool isDefaultLightBlack = text.Value.R <= 30 && text.Value.G <= 30 && text.Value.B <= 30;
                if (isDefaultDarkWhite || isDefaultLightBlack)
                {
                    _customText = null;
                    Current.Text = Current.IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(24, 24, 28);
                }
                else
                {
                    _customText = text.Value;
                    bool textIsLight = PerceivedLuminance(text.Value) > 0.55f;
                    Current.Text = (textIsLight == Current.IsDark)
                        ? text.Value
                        : (Current.IsDark ? Color.FromArgb(244, 244, 245) : Color.FromArgb(24, 24, 28));
                }
            }
        }

        public static void ResetColors()
        {
            _customAccent = null;
            _customText = null;
            if (Current == Light)
            {
                Current.Accent = Color.FromArgb(24, 24, 28);
                Current.OnAccent = Color.FromArgb(255, 255, 255);
                Current.Text = Color.FromArgb(24, 24, 28);
            }
            else
            {
                Current.Accent = Color.FromArgb(244, 244, 245);
                Current.OnAccent = Color.FromArgb(9, 9, 11);
                Current.Text = Color.FromArgb(244, 244, 245);
            }
        }

        private static Color ContrastFor(Color accent)
        {
            return PerceivedLuminance(accent) > 0.56f
                ? Color.FromArgb(9, 9, 11)
                : Color.FromArgb(255, 255, 255);
        }

        public static Color Blend(Color a, Color b, float amount)
        {
            if (amount <= 0f) return a;
            if (amount >= 1f) return b;
            int r = (int)(a.R + (b.R - a.R) * amount);
            int g = (int)(a.G + (b.G - a.G) * amount);
            int bl = (int)(a.B + (b.B - a.B) * amount);
            return Color.FromArgb(r, g, bl);
        }

        public static Color WithAlpha(Color c, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        private static float PerceivedLuminance(Color c)
        {
            return (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
        }
    }
}
