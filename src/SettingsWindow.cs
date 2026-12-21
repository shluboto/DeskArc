// MagicBridge - the Settings window; the tray menu keeps only the everyday actions.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MagicBridge
{
    class SettingsWindow : Form
    {
        readonly Settings s; readonly Action changed;
        FlowLayoutPanel page; // the column the next controls go into: two columns keep the window low enough for small screens
        public readonly Label MacState = new Label(), DeviceList = new Label();

        // changed: called after every change. mac: Connect, Test, Bring here, Report, Help; startWithWindows: read and write.
        readonly Func<Hotkey, string> setKey; readonly Action<bool> keyActive;

        // setKey: returns why a key can't be used, or null; keyActive(false) pauses the switch key while a new one is pressed.
        public SettingsWindow(Settings settings, Action changed, Action[] mac, Func<bool> startsWithWindows, Action<bool> startWithWindows,
            string key, Func<Hotkey, string> setKey, Action<bool> keyActive)
        {
            s = settings; this.changed = changed; this.setKey = setKey; this.keyActive = keyActive;
            Text = "MagicBridge Settings"; StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; Font = new Font("Segoe UI", 9.75f); BackColor = Color.White; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            FlowLayoutPanel both = new FlowLayoutPanel(); both.AutoSize = true; both.WrapContents = false; both.Padding = new Padding(8, 4, 8, 12); Controls.Add(both);
            FlowLayoutPanel left = Column(both), right = Column(both);
            page = left;

            Heading("Keyboard");
            Choice("Cmd key works as", new string[] { "Ctrl, like on a Mac", "Windows key" }, (int)s.Cmd, delegate(int i) { s.Cmd = (CmdMode)i; });
            Choice("Stands in for the Fn key", new string[] { "Nothing", "Right Cmd", "Caps Lock" }, (int)s.Fn, delegate(int i) { s.Fn = (FnKey)i; });
            Check("control key works as the Windows key", s.ControlIsWin, delegate(bool v) { s.ControlIsWin = v; });
            Check("Top row: brightness, media and volume first", s.MediaFirst, delegate(bool v) { s.MediaFirst = v; });
            Check("In full-screen games, F1-F12 are normal F-keys", s.GameFKeys, delegate(bool v) { s.GameFKeys = v; });
            Check("Mac shortcuts with arrows (Cmd/Option + arrows)", s.TextNavigation, delegate(bool v) { s.TextNavigation = v; });
            Check("More Mac shortcuts (redo, find next, hide, Finder keys in Explorer...)", s.MacShortcuts, delegate(bool v) { s.MacShortcuts = v; });
            Check("German Mac characters (Option+L = @)", s.GermanMacChars, delegate(bool v) { s.GermanMacChars = v; });
            Check("Number pad always types numbers, clear = Esc", s.MacNumpad, delegate(bool v) { s.MacNumpad = v; });
            Check("Swap the ^ and < keys", s.SwapCaretAngle, delegate(bool v) { s.SwapCaretAngle = v; });
            page = right;
            Heading("Mouse");
            Check("Scroll by holding the right button and moving", s.RightDragScroll, delegate(bool v) { s.RightDragScroll = v; });
            Check("Reverse scroll direction", s.ReverseScroll, delegate(bool v) { s.ReverseScroll = v; });
            Heading("Screen");
            Check("F1/F2 darken the picture (if the monitor ignores brightness)", s.DimPicture, delegate(bool v) { s.DimPicture = v; });
            Heading("Mac");
            MacState.AutoSize = true; MacState.Margin = new Padding(3, 2, 3, 2); page.Controls.Add(MacState);
            SwitchKey(key);
            DeviceList.AutoSize = true; DeviceList.ForeColor = Color.DimGray; DeviceList.Margin = new Padding(3, 0, 3, 6); page.Controls.Add(DeviceList);
            Buttons(new string[] { "Connect to Mac...", "Test connection", "Bring here" }, mac[0], mac[1], mac[2]);
            Heading("General");
            Check("Start with Windows", startsWithWindows(), startWithWindows);
            Check("Only work while an Apple keyboard or mouse is connected", s.OnlyWithAppleKeyboard, delegate(bool v) { s.OnlyWithAppleKeyboard = v; });
            Buttons(new string[] { "Copy diagnosis report", "Help" }, mac[3], mac[4]);
        }

        static FlowLayoutPanel Column(Control parent)
        {
            FlowLayoutPanel c = new FlowLayoutPanel(); c.FlowDirection = FlowDirection.TopDown; c.WrapContents = false; c.AutoSize = true; c.Margin = new Padding(8, 0, 8, 0);
            parent.Controls.Add(c); return c;
        }

        void Heading(string t)
        {
            Label l = new Label(); l.Text = t; l.AutoSize = true; l.Font = new Font("Segoe UI Semibold", 11f); l.Margin = new Padding(0, 14, 0, 4); page.Controls.Add(l);
        }

        void Check(string t, bool on, Action<bool> set)
        {
            CheckBox c = new CheckBox(); c.Text = t; c.Checked = on; c.AutoSize = true; c.Margin = new Padding(3, 1, 3, 1);
            c.CheckedChanged += delegate { set(c.Checked); changed(); };
            page.Controls.Add(c);
        }

        void Choice(string t, string[] options, int now, Action<int> set)
        {
            FlowLayoutPanel row = new FlowLayoutPanel(); row.AutoSize = true; row.Margin = new Padding(0);
            Label l = new Label(); l.Text = t; l.AutoSize = true; l.Margin = new Padding(3, 7, 8, 3);
            ComboBox b = new ComboBox(); b.DropDownStyle = ComboBoxStyle.DropDownList; b.Items.AddRange(options); b.SelectedIndex = now; b.Width = 170;
            b.SelectedIndexChanged += delegate { set(b.SelectedIndex); changed(); };
            row.Controls.Add(l); row.Controls.Add(b); page.Controls.Add(row);
        }

        void Buttons(string[] names, params Action[] actions)
        {
            FlowLayoutPanel row = new FlowLayoutPanel(); row.AutoSize = true; row.Margin = new Padding(0, 2, 0, 2);
            for (int i = 0; i < names.Length; i++)
            {
                Button b = new Button(); b.Text = names[i]; b.AutoSize = true; b.Padding = new Padding(6, 2, 6, 2); Action a = actions[i]; b.Click += delegate { a(); };
                row.Controls.Add(b);
            }
            page.Controls.Add(row);
        }

        // The dropdown of switch keys; its last entry records any combination.
        void SwitchKey(string now)
        {
            FlowLayoutPanel row = new FlowLayoutPanel(); row.AutoSize = true; row.Margin = new Padding(0, 0, 0, 4);
            Label l = new Label(); l.Text = "Switch key"; l.AutoSize = true; l.Margin = new Padding(3, 7, 8, 3);
            ComboBox b = new ComboBox(); b.DropDownStyle = ComboBoxStyle.DropDownList; b.Width = 170;
            Action<string> fill = null; bool filling = false;
            fill = delegate(string current)
            {
                filling = true; b.Items.Clear();
                foreach (Hotkey k in Hotkey.Choices) b.Items.Add(k.ToString());
                if (!b.Items.Contains(current)) b.Items.Add(current);
                b.Items.Add("Press a combination..."); b.SelectedItem = current; filling = false;
            };
            fill(now);
            b.SelectedIndexChanged += delegate
            {
                if (filling) return;
                string before = s.SwitchKey, why;
                if (b.SelectedIndex == b.Items.Count - 1)
                {
                    keyActive(false); Hotkey? k = Record(); keyActive(true);
                    why = k == null ? "" : setKey(k.Value);
                }
                else why = setKey(Hotkey.Parse((string)b.SelectedItem));
                if (!string.IsNullOrEmpty(why)) MessageBox.Show(this, why, "MagicBridge");
                fill(s.SwitchKey); if (s.SwitchKey != before) changed();
            };
            row.Controls.Add(l); row.Controls.Add(b); page.Controls.Add(row);
        }

        // Waits for one key or combination; null when cancelled with Esc.
        Hotkey? Record()
        {
            Hotkey? got = null;
            using (Form f = new Form())
            {
                f.Text = "Switch key"; f.ClientSize = new Size(380, 120); f.StartPosition = FormStartPosition.CenterParent; f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = f.MinimizeBox = false; f.KeyPreview = true; f.Font = Font; f.BackColor = Color.White;
                Label t = new Label(); t.Text = "Press the key or combination that should move keyboard and mouse.\n\nEsc cancels."; t.SetBounds(16, 16, 348, 90); f.Controls.Add(t);
                f.KeyDown += delegate(object o, KeyEventArgs e)
                {
                    e.SuppressKeyPress = e.Handled = true;
                    uint vk = (uint)e.KeyCode; if (vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x5C) return; // wait for the actual key
                    if (e.KeyCode == Keys.Escape && e.Modifiers == Keys.None) { f.Close(); return; }
                    bool win = (Native.GetKeyState(0x5B) & 0x8000) != 0 || (Native.GetKeyState(0x5C) & 0x8000) != 0;
                    got = new Hotkey((e.Alt ? Hotkey.Alt : 0) | (e.Control ? Hotkey.Ctrl : 0) | (e.Shift ? Hotkey.Shift : 0) | (win ? Hotkey.Win : 0), vk); f.Close();
                };
                f.ShowDialog(this);
            }
            return got;
        }
    }
}
