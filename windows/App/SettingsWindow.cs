// MagicBridge - the Settings window, laid out like Windows 11 Settings: one page of
// cards. The tray menu keeps the everyday actions.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MagicBridge
{
    class SettingsWindow : Form
    {
        static readonly Color Page = Color.FromArgb(243, 243, 243),
            Line = Color.FromArgb(229, 229, 229),
            Grey = Color.FromArgb(96, 96, 96);
        const int CardWidth = 560;

        readonly Settings settings;
        readonly Action changed;
        readonly FlowLayoutPanel page = new FlowLayoutPanel();
        readonly Label status = new Label();
        readonly FlowLayoutPanel devices = new FlowLayoutPanel();
        string shownDevices;
        readonly Func<Hotkey, string> setKey;
        readonly Action<bool> keyActive;

        // changed: called after every change. macActions: Connect, Test, Bring here,
        // Report, Help. startsWithWindows / startWithWindows: read and write. setKey:
        // returns why a key can't be used, or null; keyActive(false) pauses the switch key
        // while a new one is pressed.
        public SettingsWindow(
            Settings settings,
            Action changed,
            Action[] macActions,
            Func<bool> startsWithWindows,
            Action<bool> startWithWindows,
            string key,
            Func<Hotkey, string> setKey,
            Action<bool> keyActive)
        {
            this.settings = settings;
            this.changed = changed;
            this.setKey = setKey;
            this.keyActive = keyActive;
            Text = "MagicBridge Settings";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Page;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception) { }

            page.FlowDirection = FlowDirection.TopDown;
            page.WrapContents = false;
            page.AutoSize = true;
            page.Padding = new Padding(24, 8, 24, 24);
            Controls.Add(page);

            AddMacCards(key, macActions);
            AddMouseCards();
            AddGeneralCards(startsWithWindows, startWithWindows, macActions);
        }

        void AddMacCards(string key, Action[] macActions)
        {
            Heading("Mac");
            status.AutoSize = true;
            status.ForeColor = Grey;
            page.Controls.Add(Card("Connection", null, status));
            devices.FlowDirection = FlowDirection.TopDown;
            devices.WrapContents = false;
            devices.AutoSize = true;
            devices.Margin = new Padding(0);
            page.Controls.Add(devices);
            page.Controls.Add(Card(
                "Switch key",
                "Moves keyboard and mouse to the other computer",
                SwitchKey(key)));
            Control buttons = Buttons(
                new string[] { "Connect to Mac...", "Test connection", "Bring here" },
                macActions[0],
                macActions[1],
                macActions[2]);

            page.Controls.Add(Card("", null, buttons));
        }

        void AddMouseCards()
        {
            Heading("Mouse");
            Control reverse = Switch(settings.ReverseScroll, delegate(bool on)
            {
                settings.ReverseScroll = on;
                changed();
            });

            page.Controls.Add(Card(
                "Reverse scroll direction",
                "Scroll the other way round",
                reverse));
        }

        void AddGeneralCards(
            Func<bool> startsWithWindows,
            Action<bool> startWithWindows,
            Action[] macActions)
        {
            Heading("General");
            page.Controls.Add(Card(
                "Start with Windows",
                null,
                Switch(startsWithWindows(), startWithWindows)));
            page.Controls.Add(Card(
                "Diagnosis report",
                "Copies what both computers logged, to send with a question",
                Buttons(new string[] { "Copy" }, macActions[3])));
            page.Controls.Add(Card(
                "Help",
                "Keys, shortcuts and what to do when something doesn't work",
                Buttons(new string[] { "Open" }, macActions[4])));
        }

        // Called every second while the window is open.
        public void ShowState(string connection, string[] deviceLines)
        {
            status.Text = connection;
            string all = string.Join("\n", deviceLines);
            if (all == shownDevices) return;

            shownDevices = all;
            devices.SuspendLayout();
            devices.Controls.Clear();
            if (deviceLines.Length == 0)
            {
                devices.Controls.Add(Card(
                    "Devices",
                    "None known yet: move them here once while the Mac is on",
                    null));
            }

            foreach (string line in deviceLines)
            {
                int cut = line.LastIndexOf(": ");
                Label where = new Label();
                where.AutoSize = true;
                where.ForeColor = Grey;
                where.Text = cut < 0 ? "" : line.Substring(cut + 2);
                string name = cut < 0 ? line : line.Substring(0, cut);
                devices.Controls.Add(Card(name, null, where));
            }

            devices.ResumeLayout();
        }

        void Heading(string text)
        {
            Label heading = new Label();
            heading.Text = text;
            heading.AutoSize = true;
            heading.Font = new Font("Segoe UI Semibold", 10.5f);
            heading.Margin = new Padding(0, 16, 0, 6);
            page.Controls.Add(heading);
        }

        // A white card with a title, an optional explanation and a control on the right.
        static Panel Card(string title, string explanation, Control right)
        {
            Panel card = new Panel();
            card.BackColor = Color.White;
            card.Margin = new Padding(0, 0, 0, 4);
            card.Size = new Size(CardWidth, explanation == null ? 52 : 64);
            Label titleLabel = new Label();
            titleLabel.Text = title;
            titleLabel.AutoSize = true;
            titleLabel.Location = new Point(16, explanation == null ? 16 : 12);
            card.Controls.Add(titleLabel);
            if (explanation != null)
            {
                Label explanationLabel = new Label();
                explanationLabel.Text = explanation;
                explanationLabel.AutoSize = true;
                explanationLabel.ForeColor = Grey;
                explanationLabel.Font = new Font("Segoe UI", 8.75f);
                explanationLabel.Location = new Point(16, 34);
                card.Controls.Add(explanationLabel);
            }

            if (right != null) PlaceRight(card, right);
            RoundCorners(card);

            return card;
        }

        // Keeps the control at the card's right edge, centred, also when its size changes.
        static void PlaceRight(Panel card, Control right)
        {
            card.Controls.Add(right);
            Action place = delegate
            {
                right.Location = new Point(
                    CardWidth - 16 - right.Width,
                    (card.Height - right.Height) / 2);
            };

            right.SizeChanged += delegate { place(); };
            place();
        }

        static void RoundCorners(Panel card)
        {
            card.Paint += delegate(object sender, PaintEventArgs args)
            {
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle edge = new Rectangle(0, 0, card.Width - 1, card.Height - 1);
                using (GraphicsPath path = Rounded(edge, 6))
                using (Pen pen = new Pen(Line))
                    args.Graphics.DrawPath(pen, path);
            };

            card.Resize += delegate { ClipCorners(card); };
            ClipCorners(card);
        }

        static void ClipCorners(Panel card)
        {
            Rectangle bounds = new Rectangle(0, 0, card.Width, card.Height);
            using (GraphicsPath path = Rounded(bounds, 6))
                card.Region = new Region(path);
        }

        static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = radius * 2;
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(
                bounds.Right - diameter,
                bounds.Bottom - diameter,
                diameter,
                diameter,
                0,
                90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();

            return path;
        }

        // Buttons get their size from their text here: an auto-sized row would be
        // measured before its buttons are.
        static Control Buttons(string[] names, params Action[] actions)
        {
            Panel row = new Panel();
            row.BackColor = Color.White;
            int x = 0;
            Font font = new Font("Segoe UI", 9.75f);
            for (int i = 0; i < names.Length; i++)
            {
                Button button = new Button();
                button.Text = names[i];
                button.Font = font;
                button.FlatStyle = FlatStyle.System;
                int width = Math.Max(80, TextRenderer.MeasureText(names[i], font).Width + 28);
                button.Size = new Size(width, 30);
                button.Location = new Point(x, 0);
                Action action = actions[i];
                button.Click += delegate { action(); };
                row.Controls.Add(button);
                x += button.Width + 8;
            }

            row.Size = new Size(x - 8, 30);

            return row;
        }

        // A Windows 11 style on/off switch with its state written beside it.
        static Control Switch(bool on, Action<bool> set)
        {
            Control control = new Control();
            control.Size = new Size(84, 22);
            control.Cursor = Cursors.Hand;
            control.BackColor = Color.White;
            typeof(Control)
                .GetProperty(
                    "DoubleBuffered",
                    System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic)
                .SetValue(control, true, null);
            control.Paint += delegate(object sender, PaintEventArgs args)
            {
                PaintSwitch(args.Graphics, control, on);
            };

            control.Click += delegate
            {
                on = !on;
                control.Invalidate();
                set(on);
            };

            return control;
        }

        static void PaintSwitch(Graphics graphics, Control control, bool on)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            TextRenderer.DrawText(
                graphics,
                on ? "On" : "Off",
                control.Font,
                new Rectangle(0, 0, 36, control.Height),
                Color.Black,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            Rectangle track = new Rectangle(42, 1, 40, 20);
            using (GraphicsPath path = Rounded(track, 10))
            {
                if (on)
                {
                    using (Brush fill = new SolidBrush(Color.FromArgb(0, 95, 184)))
                        graphics.FillPath(fill, path);
                }
                else
                {
                    using (Pen pen = new Pen(Color.FromArgb(138, 138, 138)))
                        graphics.DrawPath(pen, path);
                }
            }

            int x = on ? track.Right - 16 : track.X + 4;
            Color knobColor = on ? Color.White : Color.FromArgb(96, 96, 96);
            using (Brush knob = new SolidBrush(knobColor))
                graphics.FillEllipse(knob, x, track.Y + 4, 12, 12);
        }

        // The dropdown of switch keys; its last entry records any combination.
        Control SwitchKey(string now)
        {
            ComboBox box = new ComboBox();
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Width = 190;
            Action<string> fill = null;
            bool filling = false;
            fill = delegate(string current)
            {
                filling = true;
                box.Items.Clear();
                foreach (Hotkey hotkey in Hotkey.Choices) box.Items.Add(hotkey.ToString());
                if (!box.Items.Contains(current)) box.Items.Add(current);
                box.Items.Add("Press a combination...");
                box.SelectedItem = current;
                filling = false;
            };

            fill(now);
            box.SelectedIndexChanged += delegate
            {
                if (filling) return;

                string before = settings.SwitchKey;
                string why = ChooseKey(box);
                if (!string.IsNullOrEmpty(why)) MessageBox.Show(this, why, "MagicBridge");
                fill(settings.SwitchKey);
                if (settings.SwitchKey != before) changed();
            };

            return box;
        }

        // Sets the key picked in the dropdown, or records one. Returns why it can't be
        // used, null, or "" when the recording was cancelled.
        string ChooseKey(ComboBox box)
        {
            if (box.SelectedIndex != box.Items.Count - 1)
                return setKey(Hotkey.Parse((string)box.SelectedItem));

            keyActive(false);
            Hotkey? recorded = Record();
            keyActive(true);

            return recorded == null ? "" : setKey(recorded.Value);
        }

        // Waits for one key or combination; null when cancelled with Esc.
        Hotkey? Record()
        {
            Hotkey? got = null;
            using (Form window = new Form())
            {
                window.Text = "Switch key";
                window.ClientSize = new Size(380, 120);
                window.StartPosition = FormStartPosition.CenterParent;
                window.FormBorderStyle = FormBorderStyle.FixedDialog;
                window.MaximizeBox = false;
                window.MinimizeBox = false;
                window.KeyPreview = true;
                window.Font = Font;
                window.BackColor = Color.White;
                Label text = new Label();
                text.Text = "Press the key or combination that should move keyboard and mouse."
                    + "\n\nEsc cancels.";
                text.SetBounds(16, 16, 348, 90);
                window.Controls.Add(text);
                window.KeyDown += delegate(object sender, KeyEventArgs args)
                {
                    args.SuppressKeyPress = true;
                    args.Handled = true;
                    uint vk = (uint)args.KeyCode;
                    // wait for the actual key
                    if (IsModifier(vk)) return;

                    if (args.KeyCode == Keys.Escape && args.Modifiers == Keys.None)
                    {
                        window.Close();
                        return;
                    }

                    got = new Hotkey(Modifiers(args), vk);
                    window.Close();
                };

                window.ShowDialog(this);
            }

            return got;
        }

        static bool IsModifier(uint vk)
        {
            return vk == 0x10
                || vk == 0x11
                || vk == 0x12
                || vk == 0x5B
                || vk == 0x5C;
        }

        // The modifiers held with the key, as RegisterHotKey counts them.
        static uint Modifiers(KeyEventArgs args)
        {
            bool win = (Native.GetKeyState(0x5B) & 0x8000) != 0
                || (Native.GetKeyState(0x5C) & 0x8000) != 0;

            return (args.Alt ? Hotkey.Alt : 0)
                | (args.Control ? Hotkey.Ctrl : 0)
                | (args.Shift ? Hotkey.Shift : 0)
                | (win ? Hotkey.Win : 0);
        }
    }
}
