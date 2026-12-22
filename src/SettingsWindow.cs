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

        readonly Settings s;
        readonly Action changed;
        readonly FlowLayoutPanel page = new FlowLayoutPanel();
        readonly Label status = new Label();
        readonly FlowLayoutPanel devices = new FlowLayoutPanel();
        string shownDevices;
        readonly Func<Hotkey, string> setKey;
        readonly Action<bool> keyActive;

        // changed: called after every change. mac: Connect, Test, Bring here, Report,
        // Help. startsWithWindows / startWithWindows: read and write. setKey: returns why
        // a key can't be used, or null; keyActive(false) pauses the switch key while a
        // new one is pressed.
        public SettingsWindow(
            Settings settings,
            Action changed,
            Action[] mac,
            Func<bool> startsWithWindows,
            Action<bool> startWithWindows,
            string key,
            Func<Hotkey, string> setKey,
            Action<bool> keyActive)
        {
            s = settings;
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
            page.Controls.Add(Card("", null, Buttons(
                new string[] { "Connect to Mac...", "Test connection", "Bring here" },
                mac[0],
                mac[1],
                mac[2])));

            Heading("Mouse");
            page.Controls.Add(Card(
                "Reverse scroll direction",
                "Scroll the other way round",
                Switch(s.ReverseScroll, delegate(bool v)
                {
                    s.ReverseScroll = v;
                    changed();
                })));

            Heading("General");
            page.Controls.Add(Card(
                "Start with Windows", null, Switch(startsWithWindows(), startWithWindows)));
            page.Controls.Add(Card(
                "Diagnosis report",
                "Copies what both computers logged, to send with a question",
                Buttons(new string[] { "Copy" }, mac[3])));
            page.Controls.Add(Card(
                "Help",
                "Keys, shortcuts and what to do when something doesn't work",
                Buttons(new string[] { "Open" }, mac[4])));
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
                devices.Controls.Add(Card(
                    "Devices",
                    "None known yet: move them here once while the Mac is on",
                    null));
            foreach (string d in deviceLines)
            {
                int cut = d.LastIndexOf(": ");
                Label where = new Label();
                where.AutoSize = true;
                where.ForeColor = Grey;
                where.Text = cut < 0 ? "" : d.Substring(cut + 2);
                devices.Controls.Add(Card(cut < 0 ? d : d.Substring(0, cut), null, where));
            }
            devices.ResumeLayout();
        }

        void Heading(string t)
        {
            Label l = new Label();
            l.Text = t;
            l.AutoSize = true;
            l.Font = new Font("Segoe UI Semibold", 10.5f);
            l.Margin = new Padding(0, 16, 0, 6);
            page.Controls.Add(l);
        }

        // A white card with a title, an optional explanation and a control on the right.
        static Panel Card(string title, string explanation, Control right)
        {
            Panel c = new Panel();
            c.BackColor = Color.White;
            c.Margin = new Padding(0, 0, 0, 4);
            c.Size = new Size(CardWidth, explanation == null ? 52 : 64);
            Label t = new Label();
            t.Text = title;
            t.AutoSize = true;
            t.Location = new Point(16, explanation == null ? 16 : 12);
            c.Controls.Add(t);
            if (explanation != null)
            {
                Label e = new Label();
                e.Text = explanation;
                e.AutoSize = true;
                e.ForeColor = Grey;
                e.Font = new Font("Segoe UI", 8.75f);
                e.Location = new Point(16, 34);
                c.Controls.Add(e);
            }
            if (right != null)
            {
                c.Controls.Add(right);
                Action place = delegate
                {
                    right.Location = new Point(
                        CardWidth - 16 - right.Width, (c.Height - right.Height) / 2);
                };
                right.SizeChanged += delegate { place(); };
                place();
            }
            c.Paint += delegate(object o, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle edge = new Rectangle(0, 0, c.Width - 1, c.Height - 1);
                using (GraphicsPath p = Rounded(edge, 6))
                using (Pen pen = new Pen(Line))
                    e.Graphics.DrawPath(pen, p);
            };
            c.Resize += delegate
            {
                using (GraphicsPath p = Rounded(new Rectangle(0, 0, c.Width, c.Height), 6))
                    c.Region = new Region(p);
            };
            using (GraphicsPath p = Rounded(new Rectangle(0, 0, c.Width, c.Height), 6))
                c.Region = new Region(p);
            return c;
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Buttons get their size from their text here: an auto-sized row would be
        // measured before its buttons are.
        static Control Buttons(string[] names, params Action[] actions)
        {
            Panel row = new Panel();
            row.BackColor = Color.White;
            int x = 0;
            Font f = new Font("Segoe UI", 9.75f);
            for (int i = 0; i < names.Length; i++)
            {
                Button b = new Button();
                b.Text = names[i];
                b.Font = f;
                b.FlatStyle = FlatStyle.System;
                b.Size = new Size(
                    Math.Max(80, TextRenderer.MeasureText(names[i], f).Width + 28), 30);
                b.Location = new Point(x, 0);
                Action a = actions[i];
                b.Click += delegate { a(); };
                row.Controls.Add(b);
                x += b.Width + 8;
            }
            row.Size = new Size(x - 8, 30);
            return row;
        }

        // A Windows 11 style on/off switch with its state written beside it.
        static Control Switch(bool on, Action<bool> set)
        {
            Control c = new Control();
            c.Size = new Size(84, 22);
            c.Cursor = Cursors.Hand;
            c.BackColor = Color.White;
            typeof(Control)
                .GetProperty(
                    "DoubleBuffered",
                    System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic)
                .SetValue(c, true, null);
            c.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                TextRenderer.DrawText(
                    g,
                    on ? "On" : "Off",
                    c.Font,
                    new Rectangle(0, 0, 36, c.Height),
                    Color.Black,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                Rectangle track = new Rectangle(42, 1, 40, 20);
                using (GraphicsPath p = Rounded(track, 10))
                {
                    if (on)
                    {
                        using (Brush b = new SolidBrush(Color.FromArgb(0, 95, 184)))
                            g.FillPath(b, p);
                    }
                    else
                    {
                        using (Pen pen = new Pen(Color.FromArgb(138, 138, 138)))
                            g.DrawPath(pen, p);
                    }
                }
                int x = on ? track.Right - 16 : track.X + 4;
                using (Brush knob = new SolidBrush(
                    on ? Color.White : Color.FromArgb(96, 96, 96)))
                    g.FillEllipse(knob, x, track.Y + 4, 12, 12);
            };
            c.Click += delegate
            {
                on = !on;
                c.Invalidate();
                set(on);
            };
            return c;
        }

        // The dropdown of switch keys; its last entry records any combination.
        Control SwitchKey(string now)
        {
            ComboBox b = new ComboBox();
            b.DropDownStyle = ComboBoxStyle.DropDownList;
            b.Width = 190;
            Action<string> fill = null;
            bool filling = false;
            fill = delegate(string current)
            {
                filling = true;
                b.Items.Clear();
                foreach (Hotkey k in Hotkey.Choices) b.Items.Add(k.ToString());
                if (!b.Items.Contains(current)) b.Items.Add(current);
                b.Items.Add("Press a combination...");
                b.SelectedItem = current;
                filling = false;
            };
            fill(now);
            b.SelectedIndexChanged += delegate
            {
                if (filling) return;
                string before = s.SwitchKey, why;
                if (b.SelectedIndex == b.Items.Count - 1)
                {
                    keyActive(false);
                    Hotkey? k = Record();
                    keyActive(true);
                    why = k == null ? "" : setKey(k.Value);
                }
                else
                {
                    why = setKey(Hotkey.Parse((string)b.SelectedItem));
                }
                if (!string.IsNullOrEmpty(why)) MessageBox.Show(this, why, "MagicBridge");
                fill(s.SwitchKey);
                if (s.SwitchKey != before) changed();
            };
            return b;
        }

        // Waits for one key or combination; null when cancelled with Esc.
        Hotkey? Record()
        {
            Hotkey? got = null;
            using (Form f = new Form())
            {
                f.Text = "Switch key";
                f.ClientSize = new Size(380, 120);
                f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false;
                f.KeyPreview = true;
                f.Font = Font;
                f.BackColor = Color.White;
                Label t = new Label();
                t.Text = "Press the key or combination that should move keyboard and mouse."
                    + "\n\nEsc cancels.";
                t.SetBounds(16, 16, 348, 90);
                f.Controls.Add(t);
                f.KeyDown += delegate(object o, KeyEventArgs e)
                {
                    e.SuppressKeyPress = e.Handled = true;
                    uint vk = (uint)e.KeyCode;
                    // wait for the actual key
                    if (vk == 0x10
                        || vk == 0x11
                        || vk == 0x12
                        || vk == 0x5B
                        || vk == 0x5C)
                        return;
                    if (e.KeyCode == Keys.Escape && e.Modifiers == Keys.None)
                    {
                        f.Close();
                        return;
                    }
                    bool win = (Native.GetKeyState(0x5B) & 0x8000) != 0
                        || (Native.GetKeyState(0x5C) & 0x8000) != 0;
                    got = new Hotkey(
                        (e.Alt ? Hotkey.Alt : 0)
                            | (e.Control ? Hotkey.Ctrl : 0)
                            | (e.Shift ? Hotkey.Shift : 0)
                            | (win ? Hotkey.Win : 0),
                        vk);
                    f.Close();
                };
                f.ShowDialog(this);
            }
            return got;
        }
    }
}
