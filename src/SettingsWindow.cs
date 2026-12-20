// MagicBridge - the Settings window; the tray menu keeps only the everyday actions.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MagicBridge
{
    class SettingsWindow : Form
    {
        readonly Settings s; readonly Action changed;
        readonly FlowLayoutPanel page = new FlowLayoutPanel();
        public readonly Label MacState = new Label();

        // changed: called after every change. mac: Connect, Test, Bring to PC, Report, Help; startWithWindows: read and write.
        public SettingsWindow(Settings settings, Action changed, Action[] mac, Func<bool> startsWithWindows, Action<bool> startWithWindows)
        {
            s = settings; this.changed = changed;
            Text = "MagicBridge Settings"; StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; Font = new Font("Segoe UI", 9.75f); BackColor = Color.White; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            page.FlowDirection = FlowDirection.TopDown; page.WrapContents = false; page.AutoSize = true; page.Padding = new Padding(16, 8, 16, 16);
            Controls.Add(page);

            Heading("Keyboard");
            Choice("Cmd key works as", new string[] { "Ctrl, like on a Mac", "Windows key" }, (int)s.Cmd, delegate(int i) { s.Cmd = (CmdMode)i; });
            Choice("Stands in for the Fn key", new string[] { "Nothing", "Right Cmd", "Caps Lock" }, (int)s.Fn, delegate(int i) { s.Fn = (FnKey)i; });
            Check("control key works as the Windows key", s.ControlIsWin, delegate(bool v) { s.ControlIsWin = v; });
            Check("Top row: brightness, media and volume first", s.MediaFirst, delegate(bool v) { s.MediaFirst = v; });
            Check("In full-screen games, F1-F12 are normal F-keys", s.GameFKeys, delegate(bool v) { s.GameFKeys = v; });
            Check("Mac shortcuts with arrows (Cmd/Option + arrows)", s.TextNavigation, delegate(bool v) { s.TextNavigation = v; });
            Check("German Mac characters (Option+L = @)", s.GermanMacChars, delegate(bool v) { s.GermanMacChars = v; });
            Check("Number pad always types numbers, clear = Esc", s.MacNumpad, delegate(bool v) { s.MacNumpad = v; });
            Check("Swap the ^ and < keys", s.SwapCaretAngle, delegate(bool v) { s.SwapCaretAngle = v; });
            Heading("Mouse");
            Check("Scroll by holding the right button and moving", s.RightDragScroll, delegate(bool v) { s.RightDragScroll = v; });
            Check("Reverse scroll direction", s.ReverseScroll, delegate(bool v) { s.ReverseScroll = v; });
            Heading("Screen");
            Check("F1/F2 darken the picture (if the monitor ignores brightness)", s.DimPicture, delegate(bool v) { s.DimPicture = v; });
            Heading("Mac");
            MacState.AutoSize = true; MacState.Margin = new Padding(3, 2, 3, 6); page.Controls.Add(MacState);
            Buttons(new string[] { "Connect to Mac...", "Test connection", "Bring to PC" }, mac[0], mac[1], mac[2]);
            Heading("General");
            Check("Start with Windows", startsWithWindows(), startWithWindows);
            Check("Only work while an Apple keyboard or mouse is connected", s.OnlyWithAppleKeyboard, delegate(bool v) { s.OnlyWithAppleKeyboard = v; });
            Buttons(new string[] { "Copy diagnosis report", "Help" }, mac[3], mac[4]);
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
    }
}
