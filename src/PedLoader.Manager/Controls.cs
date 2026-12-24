using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PedLoader.Installer;

namespace PedLoader.Manager
{
    internal enum ButtonVariant
    {
        Primary,
        Secondary,
        Danger,
        Ghost,
        Swatch
    }

    internal enum VectorIcon
    {
        None,
        Plus,
        Trash,
        Refresh,
        Folder,
        Shield,
        Build,
        Save,
        Sun,
        Moon,
        Copy,
        Clear,
        Reset
    }

    internal static class DwmHelper
    {
        private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaBorderColor = 34;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaTextColor = 36;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static int ToColorRef(Color color)
        {
            return color.R | (color.G << 8) | (color.B << 16);
        }

        public static void ApplyWindowTheme(Form form, Palette palette)
        {
            if (form == null || !form.IsHandleCreated) return;

            try
            {
                int useDark = palette.IsDark ? 1 : 0;
                if (DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkModeBefore20H1, ref useDark, sizeof(int));
                }

                int caption = ToColorRef(palette.Surface);
                int text = ToColorRef(palette.Text);
                int border = ToColorRef(palette.Border);
                DwmSetWindowAttribute(form.Handle, DwmwaCaptionColor, ref caption, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DwmwaTextColor, ref text, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DwmwaBorderColor, ref border, sizeof(int));
            }
            catch
            {
                // Older Windows versions ignore DWM title bar color attributes.
            }
        }
    }

    internal static class GdiHelper
    {
        public static Color ResolveParentBack(Control control)
        {
            var cur = control?.Parent;
            while (cur != null)
            {
                if (cur is CardPanel card) return card.SurfaceColor;
                if (cur.BackColor != Color.Transparent && cur.BackColor.A == 255) return cur.BackColor;
                cur = cur.Parent;
            }
            return Theme.Current.Window;
        }

        public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0f || bounds.Height <= 0f)
            {
                return path;
            }
            if (radius <= 0.1f)
            {
                path.AddRectangle(bounds);
                return path;
            }

            float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            var arc = new RectangleF(bounds.X, bounds.Y, d, d);

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRect(Graphics g, Color color, RectangleF bounds, float radius)
        {
            if (bounds.Width <= 0f || bounds.Height <= 0f) return;
            using (var path = CreateRoundedRect(bounds, radius))
            using (var brush = new SolidBrush(color))
            {
                var prev = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(brush, path);
                g.SmoothingMode = prev;
            }
        }

        public static void DrawRoundedRect(Graphics g, Color color, RectangleF bounds, float radius, float width = 1f)
        {
            if (bounds.Width <= 0f || bounds.Height <= 0f) return;
            using (var path = CreateRoundedRect(bounds, radius))
            using (var pen = new Pen(color, width))
            {
                var prev = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawPath(pen, path);
                g.SmoothingMode = prev;
            }
        }

        public static void DrawChevron(Graphics g, RectangleF box, Color color)
        {
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;
            using (var pen = new Pen(color, 1.4f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                var prev = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 3.5f, cy - 1.5f),
                    new PointF(cx, cy + 2f),
                    new PointF(cx + 3.5f, cy - 1.5f)
                });
                g.SmoothingMode = prev;
            }
        }

        public static void DrawCheckmark(Graphics g, RectangleF box, Color color)
        {
            using (var pen = new Pen(color, 1.8f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                var prev = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLines(pen, new[]
                {
                    new PointF(box.X + box.Width * 0.22f, box.Y + box.Height * 0.52f),
                    new PointF(box.X + box.Width * 0.42f, box.Y + box.Height * 0.72f),
                    new PointF(box.X + box.Width * 0.78f, box.Y + box.Height * 0.28f)
                });
                g.SmoothingMode = prev;
            }
        }

        public static void DrawIcon(Graphics g, VectorIcon icon, RectangleF box, Color color)
        {
            if (icon == VectorIcon.None) return;

            var prev = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float x = box.X;
            float y = box.Y;
            float s = Math.Min(box.Width, box.Height);
            float cx = x + box.Width / 2f;
            float cy = y + box.Height / 2f;

            using (var pen = new Pen(color, 1.35f))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (icon)
                {
                    case VectorIcon.Plus:
                    {
                        float r = s * 0.34f;
                        g.DrawLine(pen, cx - r, cy, cx + r, cy);
                        g.DrawLine(pen, cx, cy - r, cx, cy + r);
                        break;
                    }
                    case VectorIcon.Trash:
                    {
                        float l = cx - s * 0.28f;
                        float r = cx + s * 0.28f;
                        float t = cy - s * 0.22f;
                        float b = cy + s * 0.36f;
                        g.DrawLine(pen, cx - s * 0.36f, t, cx + s * 0.36f, t);
                        g.DrawLine(pen, cx - s * 0.14f, t - s * 0.12f, cx + s * 0.14f, t - s * 0.12f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(l, t),
                            new PointF(l + s * 0.05f, b),
                            new PointF(r - s * 0.05f, b),
                            new PointF(r, t)
                        });
                        g.DrawLine(pen, cx - s * 0.1f, t + s * 0.14f, cx - s * 0.09f, b - s * 0.12f);
                        g.DrawLine(pen, cx + s * 0.1f, t + s * 0.14f, cx + s * 0.09f, b - s * 0.12f);
                        break;
                    }
                    case VectorIcon.Refresh:
                    {
                        float r = s * 0.32f;
                        var arcRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
                        g.DrawArc(pen, arcRect, -40, 290);
                        // Small arrowhead on top-right
                        float ax = cx + r * 0.72f;
                        float ay = cy - r * 0.68f;
                        g.DrawLine(pen, ax, ay, ax, ay + s * 0.22f);
                        g.DrawLine(pen, ax, ay, ax - s * 0.22f, ay);
                        break;
                    }
                    case VectorIcon.Folder:
                    {
                        float l = cx - s * 0.38f;
                        float r = cx + s * 0.38f;
                        float t = cy - s * 0.28f;
                        float b = cy + s * 0.28f;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(l, b),
                            new PointF(l, t),
                            new PointF(l + s * 0.30f, t),
                            new PointF(l + s * 0.40f, t + s * 0.12f),
                            new PointF(r, t + s * 0.12f),
                            new PointF(r, b),
                            new PointF(l, b)
                        });
                        break;
                    }
                    case VectorIcon.Shield:
                    {
                        var pts = new[]
                        {
                            new PointF(cx, cy - s * 0.36f),
                            new PointF(cx + s * 0.32f, cy - s * 0.22f),
                            new PointF(cx + s * 0.26f, cy + s * 0.12f),
                            new PointF(cx, cy + s * 0.38f),
                            new PointF(cx - s * 0.26f, cy + s * 0.12f),
                            new PointF(cx - s * 0.32f, cy - s * 0.22f)
                        };
                        g.DrawPolygon(pen, pts);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - s * 0.12f, cy),
                            new PointF(cx - s * 0.02f, cy + s * 0.11f),
                            new PointF(cx + s * 0.15f, cy - s * 0.09f)
                        });
                        break;
                    }
                    case VectorIcon.Build:
                    {
                        // Crisp solid play/compile triangle
                        var pts = new[]
                        {
                            new PointF(cx - s * 0.22f, cy - s * 0.30f),
                            new PointF(cx + s * 0.28f, cy),
                            new PointF(cx - s * 0.22f, cy + s * 0.30f)
                        };
                        g.FillPolygon(brush, pts);
                        break;
                    }
                    case VectorIcon.Save:
                    {
                        float l = cx - s * 0.32f;
                        float r = cx + s * 0.32f;
                        float t = cy - s * 0.32f;
                        float b = cy + s * 0.32f;
                        g.DrawRectangle(pen, l, t, r - l, b - t);
                        g.DrawRectangle(pen, cx - s * 0.16f, t, s * 0.32f, s * 0.22f);
                        g.DrawLine(pen, cx - s * 0.16f, b - s * 0.18f, cx + s * 0.16f, b - s * 0.18f);
                        break;
                    }
                    case VectorIcon.Sun:
                    {
                        float r = s * 0.17f;
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                        for (int i = 0; i < 8; i++)
                        {
                            double ang = i * Math.PI / 4.0;
                            float cos = (float)Math.Cos(ang);
                            float sin = (float)Math.Sin(ang);
                            g.DrawLine(pen, cx + cos * s * 0.28f, cy + sin * s * 0.28f,
                                cx + cos * s * 0.38f, cy + sin * s * 0.38f);
                        }
                        break;
                    }
                    case VectorIcon.Moon:
                    {
                        float r = s * 0.32f;
                        using (var moonPath = new GraphicsPath())
                        {
                            moonPath.AddArc(cx - r, cy - r, r * 2f, r * 2f, 40, 250);
                            g.DrawPath(pen, moonPath);
                        }
                        var cutR = r * 0.85f;
                        using (var inner = new GraphicsPath())
                        {
                            inner.AddArc(cx - cutR * 0.25f, cy - cutR * 1.15f, cutR * 1.6f, cutR * 1.6f, 110, 145);
                            g.DrawPath(pen, inner);
                        }
                        break;
                    }
                    case VectorIcon.Copy:
                    {
                        g.DrawRectangle(pen, cx - s * 0.10f, cy - s * 0.32f, s * 0.40f, s * 0.48f);
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - s * 0.10f, cy + s * 0.26f),
                            new PointF(cx - s * 0.30f, cy + s * 0.26f),
                            new PointF(cx - s * 0.30f, cy - s * 0.18f),
                            new PointF(cx - s * 0.10f, cy - s * 0.18f)
                        });
                        break;
                    }
                    case VectorIcon.Clear:
                    {
                        float r = s * 0.24f;
                        g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                        g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                        break;
                    }
                    case VectorIcon.Reset:
                    {
                        float r = s * 0.30f;
                        g.DrawArc(pen, cx - r, cy - r, r * 2f, r * 2f, 200, 265);
                        float ax = cx - r * 0.86f;
                        float ay = cy - r * 0.25f;
                        g.DrawLine(pen, ax, ay, ax + s * 0.19f, ay - s * 0.04f);
                        g.DrawLine(pen, ax, ay, ax - s * 0.04f, ay - s * 0.20f);
                        break;
                    }
                }
            }

            g.SmoothingMode = prev;
        }
    }

    internal sealed class CardPanel : Panel
    {
        public float CornerRadius { get; set; } = 6f;
        public bool DrawBorder { get; set; } = true;
        public bool UseAltSurface { get; set; }
        public bool UseLogSurface { get; set; }
        public bool HighlightBorder { get; set; }
        public bool ShowTopBorderOnly { get; set; }
        public bool ShowBottomBorderOnly { get; set; }
        public Color? BorderOverride { get; set; }

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public Color SurfaceColor
        {
            get
            {
                var p = Theme.Current;
                if (UseLogSurface) return p.SurfaceLog;
                if (UseAltSurface) return p.SurfaceAlt;
                return p.Surface;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            var parentBack = GdiHelper.ResolveParentBack(this);
            g.Clear(parentBack);

            var rect = new RectangleF(0, 0, Width - 1, Height - 1);
            var surface = SurfaceColor;

            if (ShowTopBorderOnly || ShowBottomBorderOnly || CornerRadius <= 0.1f)
            {
                using (var brush = new SolidBrush(surface))
                {
                    g.FillRectangle(brush, 0, 0, Width, Height);
                }

                if (DrawBorder)
                {
                    var border = BorderOverride ?? (HighlightBorder ? Theme.Current.Accent : Theme.Current.Border);
                    using (var pen = new Pen(border, 1f))
                    {
                        if (ShowTopBorderOnly) g.DrawLine(pen, 0, 0, Width, 0);
                        else if (ShowBottomBorderOnly) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
                        else g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                    }
                }
                return;
            }

            GdiHelper.FillRoundedRect(g, surface, rect, CornerRadius);
            if (DrawBorder)
            {
                var border = BorderOverride ?? (HighlightBorder ? Theme.Current.Accent : Theme.Current.Border);
                GdiHelper.DrawRoundedRect(g, border, rect, CornerRadius, 1f);
            }
        }
    }

    internal sealed class FlatButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public ButtonVariant Variant { get; set; } = ButtonVariant.Secondary;
        public VectorIcon Icon { get; set; } = VectorIcon.None;
        public Color SwatchColor { get; set; } = Color.White;
        public float CornerRadius { get; set; } = 5f;
        public bool IconOnly { get; set; }

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            Height = 32;
            Font = Styling.Body;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) _pressed = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = Theme.Current;

            Color parentBack = GdiHelper.ResolveParentBack(this);
            g.Clear(parentBack);

            Color bg;
            Color fg;
            Color border;
            bool drawBorder = true;

            switch (Variant)
            {
                case ButtonVariant.Primary:
                    bg = p.Accent;
                    fg = p.OnAccent;
                    border = p.Accent;
                    drawBorder = false;
                    if (_pressed) bg = Theme.Blend(bg, p.IsDark ? Color.Black : Color.Black, 0.16f);
                    else if (_hover) bg = Theme.Blend(bg, p.IsDark ? Color.Black : Color.White, 0.10f);
                    break;

                case ButtonVariant.Danger:
                    bg = _pressed ? Theme.Blend(p.DangerBg, p.Danger, 0.25f)
                       : _hover ? p.DangerBg
                       : p.SurfaceAlt;
                    fg = p.Danger;
                    border = _hover ? Theme.WithAlpha(p.Danger, 150) : p.Border;
                    break;

                case ButtonVariant.Ghost:
                    bg = _pressed ? p.Selection
                       : _hover ? p.Hover
                       : parentBack;
                    fg = _hover ? p.Text : p.TextMuted;
                    border = Color.Transparent;
                    drawBorder = false;
                    break;

                case ButtonVariant.Swatch:
                case ButtonVariant.Secondary:
                default:
                    bg = _pressed ? p.Selection
                       : _hover ? p.Hover
                       : p.SurfaceAlt;
                    fg = p.Text;
                    border = _hover ? p.BorderFocus : p.Border;
                    break;
            }

            if (!Enabled)
            {
                bg = Theme.Blend(parentBack, p.SurfaceAlt, 0.45f);
                fg = p.TextDim;
                border = p.BorderSubtle;
                drawBorder = Variant != ButtonVariant.Ghost;
            }

            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            GdiHelper.FillRoundedRect(g, bg, rect, CornerRadius);
            if (drawBorder)
            {
                GdiHelper.DrawRoundedRect(g, border, rect, CornerRadius, 1f);
            }

            if (Focused && Enabled && ShowFocusCues)
            {
                GdiHelper.DrawRoundedRect(g, Theme.WithAlpha(p.Accent, 120),
                    new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f), Math.Max(2f, CornerRadius - 1f), 1f);
            }

            bool hasIcon = Icon != VectorIcon.None;
            bool hasSwatch = Variant == ButtonVariant.Swatch;
            int iconSize = 14;
            int swatchSize = 12;
            int gap = 6;

            if (IconOnly && hasIcon)
            {
                GdiHelper.DrawIcon(g, Icon, new RectangleF((Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize, iconSize), fg);
                return;
            }

            var textSize = TextRenderer.MeasureText(g, Text ?? string.Empty, Font,
                new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

            float leadWidth = hasSwatch ? swatchSize + gap : (hasIcon ? iconSize + gap : 0);
            float totalWidth = leadWidth + textSize.Width;
            float startX = (Width - totalWidth) / 2f;

            if (hasSwatch)
            {
                var sw = new RectangleF(startX, (Height - swatchSize) / 2f, swatchSize, swatchSize);
                GdiHelper.FillRoundedRect(g, Enabled ? SwatchColor : p.TextDim, sw, 3f);
                GdiHelper.DrawRoundedRect(g, p.IsDark ? Color.FromArgb(90, 255, 255, 255) : Color.FromArgb(70, 0, 0, 0), sw, 3f, 1f);
                startX += swatchSize + gap;
            }
            else if (hasIcon)
            {
                var ic = new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize);
                GdiHelper.DrawIcon(g, Icon, ic, fg);
                startX += iconSize + gap;
            }

            var textRect = new Rectangle((int)Math.Round(startX), 0, Math.Max(0, (int)Math.Ceiling(Width - startX - 4)), Height);
            TextRenderer.DrawText(g, Text ?? string.Empty, Font, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class InputFrame : Panel
    {
        public readonly TextBox Box;
        private bool _focused;
        private string _placeholder = string.Empty;
        private bool _isMono;

        public bool IsReadOnly
        {
            get { return Box.ReadOnly; }
            set
            {
                Box.ReadOnly = value;
                Box.TabStop = !value;
                ApplyColors();
            }
        }

        public bool IsMono
        {
            get { return _isMono; }
            set
            {
                _isMono = value;
                Box.Font = value ? Styling.Mono : Styling.Body;
            }
        }

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? string.Empty;
                SendCueBanner();
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private const int EmSetCueBanner = 0x1501;

        public InputFrame(TextBox existingBox = null)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            Box = existingBox ?? new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Styling.Body;
            Box.Dock = DockStyle.Fill;

            Padding = new Padding(10, 7, 10, 6);
            Height = 31;

            Box.GotFocus += (s, e) => { _focused = true; Invalidate(); };
            Box.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            Box.HandleCreated += (s, e) => SendCueBanner();

            Controls.Add(Box);
            ApplyColors();
        }

        private void SendCueBanner()
        {
            if (Box.IsHandleCreated && !string.IsNullOrEmpty(_placeholder))
            {
                try { SendMessage(Box.Handle, EmSetCueBanner, (IntPtr)1, _placeholder); } catch { }
            }
        }

        public void ApplyColors()
        {
            var p = Theme.Current;
            var bg = Box.ReadOnly ? p.SurfaceAlt : p.Input;
            BackColor = bg;
            Box.BackColor = bg;
            Box.ForeColor = Box.ReadOnly ? p.TextMuted : p.Text;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = Theme.Current;

            Color parentBack = GdiHelper.ResolveParentBack(this);
            g.Clear(parentBack);

            var bg = Box.ReadOnly ? p.SurfaceAlt : p.Input;
            var border = _focused && !Box.ReadOnly ? p.BorderFocus : p.Border;
            var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);

            GdiHelper.FillRoundedRect(g, bg, rect, 5f);
            GdiHelper.DrawRoundedRect(g, border, rect, 5f, 1f);
        }
    }

    internal sealed class ThemedComboBox : ComboBox
    {
        private bool _hover;
        private const int WmPaint = 0x000F;

        public ThemedComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = 24;
            Font = Styling.Body;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        public void ApplyColors()
        {
            var p = Theme.Current;
            BackColor = p.Input;
            ForeColor = p.Text;
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);

            if (m.Msg == WmPaint)
            {
                if (!IsHandleCreated || IsDisposed || Width <= 0 || Height <= 0) return;
                try
                {
                    using (var g = Graphics.FromHwnd(Handle))
                    {
                        var p = Theme.Current;
                        Color parentBack = GdiHelper.ResolveParentBack(this);
                        g.Clear(parentBack);

                        var bg = Enabled ? (_hover ? p.Hover : p.SurfaceAlt) : Theme.Blend(parentBack, p.SurfaceAlt, 0.45f);
                        var border = Focused ? p.BorderFocus : (_hover ? p.BorderFocus : p.Border);
                        var fg = Enabled ? p.Text : p.TextDim;

                        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
                        GdiHelper.FillRoundedRect(g, bg, rect, 5f);
                        GdiHelper.DrawRoundedRect(g, border, rect, 5f, 1f);

                        var text = SelectedItem != null ? SelectedItem.ToString() : string.Empty;
                        var textRect = new Rectangle(10, 0, Math.Max(0, Width - 34), Height);
                        TextRenderer.DrawText(g, text, Font, textRect, fg,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                        GdiHelper.DrawChevron(g, new RectangleF(Width - 24, 0, 18, Height), Enabled ? p.TextMuted : p.TextDim);
                    }
                }
                catch
                {
                    // Guard against transient HWND state during resize/minimize.
                }
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var p = Theme.Current;
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (var b = new SolidBrush(p.Input)) e.Graphics.FillRectangle(b, e.Bounds);
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isEditBox = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;

            var bg = isEditBox ? p.SurfaceAlt : (selected ? p.Selection : p.Surface);
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);

            var text = Items[e.Index]?.ToString() ?? string.Empty;
            var rect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, Font, rect, p.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class SegmentedToggle : Control
    {
        private string[] _items = Array.Empty<string>();
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public event EventHandler SelectedIndexChanged;

        public SegmentedToggle(params string[] items)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            _items = items ?? Array.Empty<string>();
            Font = Styling.Body;
            Height = 31;
            Cursor = Cursors.Hand;
        }

        public string[] Items
        {
            get { return _items; }
            set { _items = value ?? Array.Empty<string>(); Invalidate(); }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value < 0 || value >= _items.Length || value == _selectedIndex) return;
                _selectedIndex = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetSelectedIndexSilent(int index)
        {
            if (index < 0 || index >= _items.Length) return;
            _selectedIndex = index;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = IndexAt(e.X);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left)
            {
                Focus();
                int idx = IndexAt(e.X);
                if (idx >= 0) SelectedIndex = idx;
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && _items.Length > 0)
            {
                if (e.KeyCode == Keys.Left && _selectedIndex > 0) SelectedIndex = _selectedIndex - 1;
                else if (e.KeyCode == Keys.Right && _selectedIndex < _items.Length - 1) SelectedIndex = _selectedIndex + 1;
            }
            base.OnKeyDown(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        private int IndexAt(int x)
        {
            if (_items.Length == 0 || Width <= 0) return -1;
            float w = (float)Width / _items.Length;
            int idx = (int)(x / w);
            if (idx < 0 || idx >= _items.Length) return -1;
            return idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = Theme.Current;

            Color parentBack = GdiHelper.ResolveParentBack(this);
            g.Clear(parentBack);

            var outer = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            GdiHelper.FillRoundedRect(g, p.Input, outer, 5f);
            GdiHelper.DrawRoundedRect(g, p.Border, outer, 5f, 1f);

            if (_items.Length == 0) return;

            float segW = (Width - 6f) / _items.Length;
            for (int i = 0; i < _items.Length; i++)
            {
                var segRect = new RectangleF(3f + i * segW, 3f, segW, Height - 6f);
                bool active = i == _selectedIndex;
                bool hover = i == _hoverIndex && !active && Enabled;

                if (active)
                {
                    var fill = Enabled ? p.Selection : Theme.Blend(p.Input, p.Selection, 0.5f);
                    GdiHelper.FillRoundedRect(g, fill, segRect, 3.5f);
                    GdiHelper.DrawRoundedRect(g, Enabled ? p.BorderFocus : p.BorderSubtle, segRect, 3.5f, 1f);
                }
                else if (hover)
                {
                    GdiHelper.FillRoundedRect(g, p.Hover, segRect, 3.5f);
                }

                var fg = !Enabled ? p.TextDim : (active ? p.Text : p.TextMuted);
                var font = active ? Styling.BodyBold : Styling.Body;
                TextRenderer.DrawText(g, _items[i], font, Rectangle.Round(segRect), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal sealed class FlatCheckBox : CheckBox
    {
        private bool _hover;

        public FlatCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Height = 24;
            Cursor = Cursors.Hand;
            Font = Styling.Small;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var p = Theme.Current;

            Color parentBack = GdiHelper.ResolveParentBack(this);
            g.Clear(parentBack);

            float boxSize = 15f;
            var box = new RectangleF(1f, (Height - boxSize) / 2f, boxSize, boxSize);

            if (Checked)
            {
                var bg = Enabled ? p.Accent : p.TextDim;
                GdiHelper.FillRoundedRect(g, bg, box, 3.5f);
                GdiHelper.DrawCheckmark(g, box, p.OnAccent);
            }
            else
            {
                GdiHelper.FillRoundedRect(g, p.Input, box, 3.5f);
                GdiHelper.DrawRoundedRect(g, _hover && Enabled ? p.BorderFocus : p.Border, box, 3.5f, 1f);
            }

            var textRect = new Rectangle(23, 0, Math.Max(0, Width - 23), Height);
            var fg = Enabled ? (Checked || _hover ? p.Text : p.TextMuted) : p.TextDim;
            TextRenderer.DrawText(g, Text, Font, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class PedListBox : ListBox
    {
        private int _hoverIndex = -1;
        public Func<string, bool> IsAutoSpawn;
        public string EmptyTitle = "No peds installed";
        public string EmptyHint = "Click Add ped or drag a folder / .yft here.";

        public PedListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 56;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = IndexFromPoint(e.Location);
            if (idx != _hoverIndex)
            {
                if (_hoverIndex >= 0 && _hoverIndex < Items.Count) Invalidate(GetItemRectangle(_hoverIndex));
                _hoverIndex = idx;
                if (_hoverIndex >= 0 && _hoverIndex < Items.Count) Invalidate(GetItemRectangle(_hoverIndex));
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverIndex >= 0 && _hoverIndex < Items.Count) Invalidate(GetItemRectangle(_hoverIndex));
            _hoverIndex = -1;
            base.OnMouseLeave(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // Paint crisp empty state over blank list surface.
            if (m.Msg == 0x000F && Items.Count == 0 && IsHandleCreated && !IsDisposed && Width > 40 && Height > 40)
            {
                try
                {
                    using (var g = Graphics.FromHwnd(Handle))
                    {
                        var p = Theme.Current;
                        g.Clear(p.Surface);
                        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                        int iconSize = 26;
                        float cy = Height / 2f - 26;
                        GdiHelper.DrawIcon(g, VectorIcon.Folder,
                            new RectangleF((Width - iconSize) / 2f, cy, iconSize, iconSize), p.TextDim);

                        TextRenderer.DrawText(g, EmptyTitle, Styling.BodyBold,
                            new Rectangle(16, (int)(cy + 34), Width - 32, 22), p.TextMuted,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                        TextRenderer.DrawText(g, EmptyHint, Styling.Small,
                            new Rectangle(20, (int)(cy + 56), Width - 40, 38), p.TextDim,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    }
                }
                catch
                {
                    // Guard against transient HWND state during resize/minimize.
                }
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;

            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (var b = new SolidBrush(p.Surface)) g.FillRectangle(b, e.Bounds);
                return;
            }

            var ped = Items[e.Index] as PedDefinition;
            if (ped == null) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool hovered = e.Index == _hoverIndex && !selected;

            using (var bg = new SolidBrush(p.Surface))
            {
                g.FillRectangle(bg, e.Bounds);
            }

            var rowRect = new RectangleF(e.Bounds.X + 6, e.Bounds.Y + 3, e.Bounds.Width - 12, e.Bounds.Height - 6);
            if (selected)
            {
                GdiHelper.FillRoundedRect(g, p.Selection, rowRect, 5f);
                GdiHelper.DrawRoundedRect(g, p.Border, rowRect, 5f, 1f);
                // Crisp left accent indicator bar
                GdiHelper.FillRoundedRect(g, p.Accent,
                    new RectangleF(rowRect.X + 3, rowRect.Y + 10, 2.5f, rowRect.Height - 20), 1.5f);
            }
            else if (hovered)
            {
                GdiHelper.FillRoundedRect(g, p.Hover, rowRect, 5f);
            }

            bool hasError = !string.IsNullOrEmpty(ped.Error);
            bool isAnimal = string.Equals(ped.DetectedKind, "animal", StringComparison.OrdinalIgnoreCase);
            bool animalNoMeta = isAnimal && ped.SourceItem == null;
            bool autoSpawn = IsAutoSpawn != null && IsAutoSpawn(ped.Model);

            Color dotColor = hasError ? p.Danger : (animalNoMeta ? p.Warning : p.Success);
            var prevSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var dotBrush = new SolidBrush(dotColor))
            {
                g.FillEllipse(dotBrush, rowRect.X + 12, rowRect.Y + 15, 7, 7);
            }
            g.SmoothingMode = prevSmooth;

            // Badge on the right
            string badgeText = hasError ? "ERROR"
                : autoSpawn ? "STARTUP"
                : string.IsNullOrEmpty(ped.DetectedKind) ? "PED"
                : ped.DetectedKind.ToUpperInvariant();

            Color badgeFg = hasError ? p.Danger
                : (isAnimal ? p.Warning : p.TextMuted);
            Color badgeBg = hasError ? p.DangerBg
                : p.SurfaceAlt;
            Color badgeBorder = hasError ? Theme.WithAlpha(p.Danger, 100)
                : p.Border;

            var badgeMeasure = TextRenderer.MeasureText(g, badgeText, Styling.Badge,
                new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            int badgeW = badgeMeasure.Width + 12;
            int badgeH = 18;
            var badgeRect = new RectangleF(rowRect.Right - badgeW - 9, rowRect.Y + 9, badgeW, badgeH);
            GdiHelper.FillRoundedRect(g, badgeBg, badgeRect, 4f);
            GdiHelper.DrawRoundedRect(g, badgeBorder, badgeRect, 4f, 1f);
            TextRenderer.DrawText(g, badgeText, Styling.Badge, Rectangle.Round(badgeRect), badgeFg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // Title & mono subtitle
            string title = string.IsNullOrWhiteSpace(ped.DisplayName) ? ped.Model : ped.DisplayName;
            string subtitle = hasError ? ped.Error : ped.Model;

            int textX = (int)(rowRect.X + 26);
            int titleW = Math.Max(40, (int)(badgeRect.Left - textX - 8));
            int subW = Math.Max(40, (int)(rowRect.Right - textX - 10));

            TextRenderer.DrawText(g, title, Styling.BodyBold,
                new Rectangle(textX, (int)(rowRect.Y + 8), titleW, 20),
                p.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(g, subtitle, hasError ? Styling.Small : Styling.MonoSmall,
                new Rectangle(textX, (int)(rowRect.Y + 27), subW, 18),
                hasError ? p.Danger : p.TextMuted,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        }
    }
}
