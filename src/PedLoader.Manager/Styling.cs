using System.Drawing;
using System.Windows.Forms;

namespace PedLoader.Manager
{
    internal static class Styling
    {
        public static readonly Font Body = new Font("Segoe UI", 9f, FontStyle.Regular);
        public static readonly Font BodyBold = new Font("Segoe UI", 9f, FontStyle.Bold);
        public static readonly Font Small = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        public static readonly Font Badge = new Font("Segoe UI", 6.75f, FontStyle.Bold);
        public static readonly Font Title = new Font("Segoe UI Semibold", 13.5f, FontStyle.Regular);
        public static readonly Font Section = new Font("Segoe UI", 7.75f, FontStyle.Bold);
        public static readonly Font Mono = new Font("Consolas", 8.5f, FontStyle.Regular);
        public static readonly Font MonoSmall = new Font("Consolas", 7.75f, FontStyle.Regular);

        public static FlatButton Primary(string text, VectorIcon icon = VectorIcon.None)
        {
            return new FlatButton
            {
                Text = text,
                Variant = ButtonVariant.Primary,
                Icon = icon,
                Font = BodyBold,
                Height = 36
            };
        }

        public static FlatButton Secondary(string text, VectorIcon icon = VectorIcon.None)
        {
            return new FlatButton
            {
                Text = text,
                Variant = ButtonVariant.Secondary,
                Icon = icon,
                Font = Body,
                Height = 30
            };
        }

        public static FlatButton Danger(string text, VectorIcon icon = VectorIcon.None)
        {
            return new FlatButton
            {
                Text = text,
                Variant = ButtonVariant.Danger,
                Icon = icon,
                Font = Body,
                Height = 30
            };
        }

        public static FlatButton Ghost(string text, VectorIcon icon = VectorIcon.None)
        {
            return new FlatButton
            {
                Text = text,
                Variant = ButtonVariant.Ghost,
                Icon = icon,
                Font = Small,
                Height = 24
            };
        }

        public static Label SectionLabel(string text)
        {
            return new Label
            {
                Text = text.ToUpperInvariant(),
                Font = Section,
                Tag = "muted",
                AutoSize = true,
                Margin = new Padding(0)
            };
        }

        public static Label FieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                Font = Small,
                Tag = "muted",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill
            };
        }

        public static TextBox Field()
        {
            return new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = Body,
                Dock = DockStyle.Fill
            };
        }

        public static void Apply(Control root)
        {
            var palette = Theme.Current;
            root.BackColor = palette.Window;
            root.ForeColor = palette.Text;
            ApplyTo(root, palette);
            root.Invalidate(true);
        }

        private static void ApplyTo(Control control, Palette palette)
        {
            if (control is InputFrame frame)
            {
                frame.ApplyColors();
                return;
            }

            if (control is ThemedComboBox combo)
            {
                combo.ApplyColors();
                return;
            }

            var children = new Control[control.Controls.Count];
            control.Controls.CopyTo(children, 0);
            foreach (var child in children)
            {
                ApplyTo(child, palette);
            }

            if (control is Form form)
            {
                form.BackColor = palette.Window;
                form.ForeColor = palette.Text;
                DwmHelper.ApplyWindowTheme(form, palette);
                return;
            }

            if (control is CardPanel card)
            {
                card.BackColor = card.SurfaceColor;
                card.Invalidate();
                return;
            }

            if (control is FlatButton || control is SegmentedToggle || control is FlatCheckBox)
            {
                control.Invalidate();
                return;
            }

            if (control is PedListBox pedList)
            {
                pedList.BackColor = palette.Surface;
                pedList.ForeColor = palette.Text;
                pedList.Invalidate();
                return;
            }

            if (control is TextBox textBox)
            {
                var kind = textBox.Tag as string;
                textBox.BackColor = kind == "log" ? palette.SurfaceLog : palette.Input;
                textBox.ForeColor = kind == "log" ? palette.Text : palette.Text;
                return;
            }

            if (control is ListBox listBox)
            {
                listBox.BackColor = palette.Surface;
                listBox.ForeColor = palette.Text;
                listBox.BorderStyle = BorderStyle.None;
                return;
            }

            if (control is RadioButton radio)
            {
                radio.BackColor = Color.Transparent;
                radio.ForeColor = palette.Text;
                return;
            }

            if (control is CheckBox check)
            {
                check.BackColor = Color.Transparent;
                check.ForeColor = palette.Text;
                return;
            }

            if (control is Label label)
            {
                label.BackColor = Color.Transparent;
                var kind = label.Tag as string;
                if (kind == "muted") label.ForeColor = palette.TextMuted;
                else if (kind == "dim") label.ForeColor = palette.TextDim;
                else if (kind == "accent") label.ForeColor = palette.Accent;
                else if (kind == "danger") label.ForeColor = palette.Danger;
                else if (kind == "warning") label.ForeColor = palette.Warning;
                else if (kind == "success") label.ForeColor = palette.Success;
                else label.ForeColor = palette.Text;
                return;
            }

            if (control is Panel panel)
            {
                var tag = panel.Tag as string;
                if (tag == "surface") panel.BackColor = palette.Surface;
                else if (tag == "log") panel.BackColor = palette.SurfaceLog;
                else if (tag == "divider") panel.BackColor = palette.Border;
                else if (tag == "transparent") panel.BackColor = Color.Transparent;
                else panel.BackColor = palette.Window;
                return;
            }

            if (control is TableLayoutPanel || control is FlowLayoutPanel)
            {
                control.BackColor = Color.Transparent;
            }
        }
    }
}
