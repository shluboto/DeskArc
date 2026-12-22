// MagicBridge - how its windows look: as large, as light or dark and as rich in contrast as
// the user set Windows. The installer uses this file too.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MagicBridge
{
    static class Theme
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string list);

        const string Personalize =
            "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";

        static bool alwaysLight;
        public static bool Dark;
        public static bool Contrast;
        // 1 at 100 % display scaling and normal text size
        public static float Scale;
        public static Color Page, Card, Line, Text, Quiet, Accent, OnAccent;

        static Theme() { Read(); }

        // Reads what the user set in Windows. True when open windows look wrong now.
        public static bool Read()
        {
            bool dark = Dark;
            bool contrast = Contrast;
            float scale = Scale;
            Contrast = SystemInformation.HighContrast;
            Dark = !Contrast && !alwaysLight && !IsOn(Personalize, "AppsUseLightTheme", true);
            Scale = ReadScale();
            if (Contrast) UseContrastColors();
            else if (Dark) UseDarkColors();
            else UseLightColors();

            return dark != Dark || contrast != Contrast || scale != Scale;
        }

        // For the installer, whose windows have no dark colours.
        public static void StayLight()
        {
            alwaysLight = true;
            Read();
        }

        // The taskbar has a light or dark setting of its own.
        public static bool LightTaskbar()
        {
            return IsOn(Personalize, "SystemUsesLightTheme", false);
        }

        // A switch Windows keeps in the registry, or the value it has when nothing is there.
        static bool IsOn(string path, string name, bool otherwise)
        {
            object value = Number(path, name);

            return value == null ? otherwise : 1.Equals(value);
        }

        static object Number(string path, string name)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
                    return key == null ? null : key.GetValue(name);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Display scaling times the text size from Settings > Accessibility, as far as the
        // widest window (the Settings) still fits on the screen.
        static float ReadScale()
        {
            object percent = Number("Software\\Microsoft\\Accessibility", "TextScaleFactor");
            float text = percent is int ? (int)percent / 100f : 1;
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                float display = screen.DpiX / 96;
                float widest = Screen.PrimaryScreen.WorkingArea.Width / 660f;

                return Math.Max(display, Math.Min(display * text, widest));
            }
        }

        static void UseLightColors()
        {
            Page = Color.FromArgb(243, 243, 243);
            Card = Color.White;
            Line = Color.FromArgb(229, 229, 229);
            Text = Color.Black;
            Quiet = Color.FromArgb(96, 96, 96);
            Accent = Color.FromArgb(0, 95, 184);
            OnAccent = Color.White;
        }

        static void UseDarkColors()
        {
            Page = Color.FromArgb(32, 32, 32);
            Card = Color.FromArgb(43, 43, 43);
            Line = Color.FromArgb(58, 58, 58);
            Text = Color.White;
            Quiet = Color.FromArgb(200, 200, 200);
            Accent = Color.FromArgb(96, 205, 255);
            OnAccent = Color.Black;
        }

        static void UseContrastColors()
        {
            Page = SystemColors.Window;
            Card = SystemColors.Window;
            Line = SystemColors.WindowText;
            Text = SystemColors.WindowText;
            Quiet = SystemColors.WindowText;
            Accent = SystemColors.Highlight;
            OnAccent = SystemColors.HighlightText;
        }

        // A length on a screen without scaling, in this screen's pixels.
        public static int Px(int length) { return (int)Math.Round(length * Scale); }

        public static Size Px(int width, int height)
        {
            return new Size(Px(width), Px(height));
        }

        public static void Place(Control control, int x, int y, int width, int height)
        {
            control.SetBounds(Px(x), Px(y), Px(width), Px(height));
        }

        public static Font Font(float points) { return Font("Segoe UI", points); }

        public static Font Font(string family, float points)
        {
            return new Font(family, points * 96 / 72 * Scale, GraphicsUnit.Pixel);
        }

        // Colours, font and title bar of a window. Call it before adding the controls.
        public static void Apply(Form window)
        {
            window.AutoScaleMode = AutoScaleMode.None; // Px does it
            window.Font = Font(9.75f);
            window.BackColor = Page;
            window.ForeColor = Text;
            window.HandleCreated += delegate
            {
                int dark = Dark ? 1 : 0;
                // 20: DWMWA_USE_IMMERSIVE_DARK_MODE
                DwmSetWindowAttribute(window.Handle, 20, ref dark, 4);
            };

            DarkParts(window, "DarkMode_Explorer");
        }

        // Lets Windows draw a control's own parts, such as scroll bars, dark as well.
        public static void DarkParts(Control control, string style)
        {
            if (!Dark) return;

            control.HandleCreated += delegate
            {
                SetWindowTheme(control.Handle, style, null);
            };
        }

        // A list or text box: its usual frame would be bright white on a dark window.
        public static void Field(Control field)
        {
            field.BackColor = Card;
            field.ForeColor = Text;
            DarkParts(field, "DarkMode_Explorer");
            if (!Dark) return;

            if (field is ListBox) ((ListBox)field).BorderStyle = BorderStyle.None;
            if (field is TextBox) ((TextBox)field).BorderStyle = BorderStyle.None;
        }

        // Windows draws the buttons, except in dark mode, where it has only light ones for us.
        public static Button Button(string text)
        {
            Button button = Dark ? new DarkButton() : new Button();
            if (!Dark) button.FlatStyle = FlatStyle.System;
            button.Text = text;

            return button;
        }

        public static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = radius * 2;
            int right = bounds.Right - diameter;
            int bottom = bounds.Bottom - diameter;
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(right, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(right, bottom, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bottom, diameter, diameter, 90, 90);
            path.CloseFigure();

            return path;
        }
    }

    // A button for dark windows, in the shape and colours of Windows 11's own.
    class DarkButton : Button
    {
        bool over;
        bool down;

        public DarkButton()
        {
            MouseEnter += delegate { Show(true, down); };
            MouseLeave += delegate { Show(false, false); };
            MouseDown += delegate { Show(over, true); };
            MouseUp += delegate { Show(over, false); };
        }

        void Show(bool nowOver, bool nowDown)
        {
            over = nowOver;
            down = nowDown;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Parent == null ? Theme.Page : Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool main = IsDefault && Enabled;
            Color fill = main ? Theme.Accent
                : down ? Color.FromArgb(50, 50, 50)
                : over ? Color.FromArgb(69, 69, 69)
                : Color.FromArgb(58, 58, 58);
            bool ring = Focused && ShowFocusCues;
            Rectangle edge = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath path = Theme.Rounded(edge, Theme.Px(4)))
            using (Brush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(
                ring ? Color.White : Color.FromArgb(75, 75, 75),
                ring ? 2 : 1))
            {
                graphics.FillPath(brush, path);
                graphics.DrawPath(pen, path);
            }

            TextRenderer.DrawText(
                graphics,
                Text,
                Font,
                ClientRectangle,
                main ? Theme.OnAccent : Enabled ? Theme.Text : Color.FromArgb(135, 135, 135),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // The icon's menu in dark mode and in a contrast theme.
    class ThemeMenu : ToolStripProfessionalRenderer
    {
        public ThemeMenu() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
        {
            TextRenderer.DrawText(
                args.Graphics,
                args.Text,
                args.TextFont,
                args.TextRectangle,
                Theme.Contrast && args.Item.Selected && args.Item.Enabled ? Theme.OnAccent
                    : args.Item.Enabled ? Theme.Text
                    : Theme.Quiet,
                args.TextFormat);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs args)
        {
            Rectangle box = args.ImageRectangle;
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool filled = Theme.Contrast && args.Item.Selected;
            Color color = filled ? Theme.OnAccent : Theme.Text;
            using (Pen pen = new Pen(color, Math.Max(1.5f, box.Width / 10f)))
            {
                args.Graphics.DrawLines(pen, new PointF[]
                {
                    new PointF(box.X + box.Width * 0.2f, box.Y + box.Height * 0.55f),
                    new PointF(box.X + box.Width * 0.42f, box.Y + box.Height * 0.75f),
                    new PointF(box.X + box.Width * 0.82f, box.Y + box.Height * 0.28f)
                });
            }
        }

        class Colors : ProfessionalColorTable
        {
            static Color Selected
            {
                get { return Theme.Contrast ? Theme.Accent : Color.FromArgb(61, 61, 61); }
            }

            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.Line; } }
            public override Color MenuItemBorder { get { return Selected; } }
            public override Color MenuItemSelected { get { return Selected; } }
            public override Color SeparatorDark { get { return Theme.Line; } }
            public override Color SeparatorLight { get { return Theme.Card; } }
        }
    }
}
