// MagicBridge - the Settings window, laid out like Windows 11 Settings: one page of
// cards, which scrolls on a small screen. The icon's menu keeps the everyday actions.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MagicBridge
{
    class SettingsWindow : Form
    {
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
        // Report, Help, Project page. startsWithWindows / startWithWindows: read and write.
        // setKey: returns why a key can't be used, or null; keyActive(false) pauses the
        // switch key while a new one is pressed.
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
            StartPosition = FormStartPosition.Manual; // FitScreen centres it
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScroll = true;
            Theme.Apply(this);
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception) { }

            page.FlowDirection = FlowDirection.TopDown;
            page.WrapContents = false;
            page.AutoSize = true;
            page.Padding = new Padding(
                Theme.Px(24),
                Theme.Px(8),
                Theme.Px(24),
                Theme.Px(24));
            Controls.Add(page);

            AddMacCards(key, macActions);
            AddMouseCards();
            AddGeneralCards(startsWithWindows, startWithWindows);
            AddAboutCards(macActions);
            page.SizeChanged += delegate { FitScreen(); };
            FitScreen();
        }

        // As tall as the page, or as the screen allows: then the page scrolls.
        void FitScreen()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int most = area.Height - (Height - ClientSize.Height);
            bool scrolls = page.Height > most;
            int bar = scrolls ? SystemInformation.VerticalScrollBarWidth : 0;
            ClientSize = new Size(page.Width + bar, Math.Min(page.Height, most));
            if (!Visible)
            {
                Location = new Point(
                    area.X + (area.Width - Width) / 2,
                    area.Y + (area.Height - Height) / 2);
            }
            else if (Bottom > area.Bottom)
            {
                Top = area.Bottom - Height;
            }
        }

        void AddMacCards(string key, Action[] macActions)
        {
            Heading("Mac");
            status.AutoSize = true;
            status.ForeColor = Theme.Quiet;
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
                "The page follows your finger, as on a Mac",
                reverse));
        }

        void AddGeneralCards(
            Func<bool> startsWithWindows,
            Action<bool> startWithWindows)
        {
            Heading("General");
            page.Controls.Add(Card(
                "Start with Windows",
                null,
                Switch(startsWithWindows(), startWithWindows)));
        }

        void AddAboutCards(Action[] macActions)
        {
            Heading("About");
            page.Controls.Add(Card(
                "Help",
                "Keys, shortcuts and what to do when something doesn't work",
                Buttons(new string[] { "Open" }, macActions[4])));
            page.Controls.Add(Card(
                "Diagnosis report",
                "Copies what both computers logged, to send with a question",
                Buttons(new string[] { "Copy" }, macActions[3])));
            page.Controls.Add(Card(
                "MagicBridge " + Switcher.Version,
                "News, downloads and questions are on the project page",
                Buttons(new string[] { "Project page" }, macActions[5])));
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
                where.ForeColor = Theme.Quiet;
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
            heading.Font = Theme.Font("Segoe UI Semibold", 10.5f);
            heading.Margin = new Padding(0, Theme.Px(16), 0, Theme.Px(6));
            page.Controls.Add(heading);
        }

        // A card with a title, an optional explanation and a control on the right.
        static Panel Card(string title, string explanation, Control right)
        {
            Panel card = new Panel();
            card.BackColor = Theme.Card;
            card.Margin = new Padding(0, 0, 0, Theme.Px(4));
            card.Size = Theme.Px(CardWidth, explanation == null ? 52 : 64);
            Label titleLabel = new Label();
            titleLabel.Text = title;
            titleLabel.AutoSize = true;
            titleLabel.Location = new Point(
                Theme.Px(16),
                Theme.Px(explanation == null ? 16 : 12));
            card.Controls.Add(titleLabel);
            if (explanation != null)
            {
                Label explanationLabel = new Label();
                explanationLabel.Text = explanation;
                explanationLabel.AutoSize = true;
                explanationLabel.ForeColor = Theme.Quiet;
                explanationLabel.Font = Theme.Font(8.75f);
                explanationLabel.Location = new Point(Theme.Px(16), Theme.Px(34));
                card.Controls.Add(explanationLabel);
            }

            if (right != null)
            {
                // what a screen reader says for it
                right.AccessibleName = title;
                right.AccessibleDescription = explanation;
                PlaceRight(card, right);
            }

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
                    card.Width - Theme.Px(16) - right.Width,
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
                using (GraphicsPath path = Theme.Rounded(edge, Theme.Px(6)))
                using (Pen pen = new Pen(Theme.Line))
                    args.Graphics.DrawPath(pen, path);
            };

            card.Resize += delegate { ClipCorners(card); };
            ClipCorners(card);
        }

        static void ClipCorners(Panel card)
        {
            Rectangle bounds = new Rectangle(0, 0, card.Width, card.Height);
            using (GraphicsPath path = Theme.Rounded(bounds, Theme.Px(6)))
                card.Region = new Region(path);
        }

        // Buttons get their size from their text here: an auto-sized row would be
        // measured before its buttons are.
        static Control Buttons(string[] names, params Action[] actions)
        {
            Panel row = new Panel();
            int x = 0;
            Font font = Theme.Font(9.75f);
            for (int i = 0; i < names.Length; i++)
            {
                Button button = Theme.Button(names[i]);
                button.Font = font;
                int text = TextRenderer.MeasureText(names[i], font).Width;
                int width = Math.Max(Theme.Px(80), text + Theme.Px(28));
                button.Size = new Size(width, Theme.Px(30));
                button.Location = new Point(x, 0);
                Action action = actions[i];
                button.Click += delegate { action(); };
                row.Controls.Add(button);
                x += button.Width + Theme.Px(8);
            }

            row.Size = new Size(x - Theme.Px(8), Theme.Px(30));

            return row;
        }

        static Control Switch(bool on, Action<bool> set)
        {
            SwitchBox box = new SwitchBox();
            box.Checked = on;
            box.CheckedChanged += delegate { set(box.Checked); };

            return box;
        }

        // The dropdown of switch keys; its last entry records any combination.
        Control SwitchKey(string now)
        {
            ComboBox box = new ComboBox();
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Width = Theme.Px(190);
            if (!Theme.Contrast)
            {
                box.BackColor = Theme.Card;
                box.ForeColor = Theme.Text;
            }

            Theme.DarkParts(box, "DarkMode_CFD");
            OnlyFromOpenList(box);
            Action<string> fill = delegate(string current)
            {
                box.Items.Clear();
                foreach (Hotkey hotkey in Hotkey.Choices) box.Items.Add(hotkey.ToString());
                if (!box.Items.Contains(current)) box.Items.Add(current);
                box.Items.Add("Press a combination...");
                box.SelectedItem = current;
            };

            fill(now);
            // Windows may tell the choice before or after it has closed the list: look at it
            // when both are done
            bool chosen = false;
            MethodInvoker settle = delegate
            {
                string before = settings.SwitchKey;
                if (chosen && (string)box.SelectedItem != before)
                {
                    chosen = false;
                    string why = ChooseKey(box);
                    if (!string.IsNullOrEmpty(why)) MessageBox.Show(this, why, "MagicBridge");
                }

                chosen = false;
                fill(settings.SwitchKey);
                if (settings.SwitchKey != before) changed();
            };

            box.SelectionChangeCommitted += delegate
            {
                chosen = true;
                BeginInvoke(settle);
            };

            box.DropDownClosed += delegate { BeginInvoke(settle); };

            return box;
        }

        // The closed dropdown has the focus when the window opens. There an arrow key, a letter
        // or the wheel would pick another key without anyone noticing. Space, Enter, F4 and
        // Alt+Down open it.
        static void OnlyFromOpenList(ComboBox box)
        {
            box.MouseWheel += delegate(object sender, MouseEventArgs args)
            {
                if (!box.DroppedDown) ((HandledMouseEventArgs)args).Handled = true;
            };

            box.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                bool moves = args.KeyCode >= Keys.PageUp && args.KeyCode <= Keys.Down;
                if (moves && !args.Alt && !box.DroppedDown) args.Handled = true;
            };

            box.KeyPress += delegate(object sender, KeyPressEventArgs args)
            {
                if (box.DroppedDown) return;

                args.Handled = true;
                if (args.KeyChar == ' ' || args.KeyChar == '\r') box.DroppedDown = true;
            };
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
                Theme.Apply(window);
                window.ClientSize = Theme.Px(380, 120);
                window.StartPosition = FormStartPosition.CenterParent;
                window.FormBorderStyle = FormBorderStyle.FixedDialog;
                window.MaximizeBox = false;
                window.MinimizeBox = false;
                window.KeyPreview = true;
                Label text = new Label();
                text.Text = "Press the key or combination that should move keyboard and mouse."
                    + "\n\nEsc cancels.";
                Theme.Place(text, 16, 16, 348, 90);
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

    // A Windows 11 style on/off switch with its state written beside it. As a check box it
    // takes the Tab and Space keys, and screen readers say whether it is on.
    class SwitchBox : CheckBox
    {
        public SwitchBox()
        {
            AutoSize = false;
            Size = Theme.Px(88, 26);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            Graphics graphics = args.Graphics;
            graphics.Clear(Theme.Card);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            TextRenderer.DrawText(
                graphics,
                Checked ? "On" : "Off",
                Font,
                new Rectangle(0, 0, Theme.Px(36), Height),
                Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            Rectangle track = new Rectangle(
                Theme.Px(44),
                Theme.Px(3),
                Theme.Px(40),
                Theme.Px(20));
            PaintTrack(graphics, track);
            PaintKnob(graphics, track);
        }

        void PaintTrack(Graphics graphics, Rectangle track)
        {
            using (GraphicsPath path = Theme.Rounded(track, track.Height / 2))
            using (Brush fill = new SolidBrush(Theme.Accent))
            using (Pen pen = new Pen(Theme.Quiet))
            {
                if (Checked) graphics.FillPath(fill, path);
                else graphics.DrawPath(pen, path);
            }

            if (!Focused || !ShowFocusCues) return;

            Rectangle around = Rectangle.Inflate(track, Theme.Px(2), Theme.Px(2));
            using (GraphicsPath path = Theme.Rounded(around, around.Height / 2))
            using (Pen pen = new Pen(Theme.Text, Theme.Px(1)))
                graphics.DrawPath(pen, path);
        }

        void PaintKnob(Graphics graphics, Rectangle track)
        {
            int side = Theme.Px(12);
            int gap = (track.Height - side) / 2;
            int x = Checked ? track.Right - gap - side : track.X + gap;
            using (Brush knob = new SolidBrush(Checked ? Theme.OnAccent : Theme.Quiet))
                graphics.FillEllipse(knob, x, track.Y + gap, side, side);
        }
    }
}
