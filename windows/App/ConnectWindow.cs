// MagicBridge - finds the Mac in the network and connects to it: both computers show the
// same code.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MagicBridge
{
    class ConnectWindow : Form
    {
        readonly Label text = new Label();
        readonly Label code = new Label();
        readonly ListBox list = new ListBox();
        readonly Button go = Theme.Button("Connect");
        readonly Button again = Theme.Button("Search again");
        readonly Button close = Theme.Button("Cancel");
        readonly List<string> hosts = new List<string>();
        readonly Action<string, byte[]> connected;

        public ConnectWindow(Action<string, byte[]> connected)
        {
            this.connected = connected;
            Text = "Connect to Mac";
            Theme.Apply(this);
            ClientSize = Theme.Px(460, 250);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            Theme.Place(text, 16, 14, 428, 62);
            Theme.Place(list, 16, 82, 428, 110);
            Theme.Place(code, 16, 82, 428, 110);
            code.Font = Theme.Font("Segoe UI Semibold", 40);
            code.TextAlign = ContentAlignment.MiddleCenter;
            code.Visible = false;
            Theme.Field(list);

            Theme.Place(again, 16, 206, 110, 30);
            again.Click += delegate { Search(); };
            Theme.Place(go, 244, 206, 96, 30);
            go.Click += delegate { Connect(); };
            Theme.Place(close, 348, 206, 96, 30);
            close.Click += delegate { Close(); };
            list.DoubleClick += delegate { Connect(); };

            Controls.AddRange(new Control[] { text, list, code, again, go, close });
            AcceptButton = go;
            CancelButton = close;
            Shown += delegate { Search(); };
        }

        // Runs on the window's thread, unless the window is gone.
        void Back(Action action)
        {
            try
            {
                if (!IsDisposed) BeginInvoke(action);
            }
            catch (InvalidOperationException) { }
        }

        void Search()
        {
            text.Text = "Looking for your Mac...\n"
                + "Open MagicBridge on the Mac and choose Settings in its menu bar menu.";
            list.Items.Clear();
            hosts.Clear();
            code.Visible = false;
            list.Visible = true;
            go.Enabled = false;
            again.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> found = new List<string>();
                List<string> names = new List<string>();
                foreach (string host in NetworkScan.Run())
                {
                    string name = Link.Hello(host);
                    if (name != null)
                    {
                        found.Add(host);
                        names.Add(name);
                    }
                }

                Back(delegate { ShowFound(found, names); });
            });
        }

        void ShowFound(List<string> found, List<string> names)
        {
            hosts.AddRange(found);
            foreach (string name in names) list.Items.Add(name);
            again.Enabled = true;
            go.Enabled = found.Count > 0;
            if (found.Count > 0) list.SelectedIndex = 0;

            text.Text = found.Count > 0
                ? "Choose your Mac and click Connect. "
                    + "The Settings window of MagicBridge has to be open on the Mac."
                : "No Mac found. Both computers must be on and in the same network, "
                    + "and MagicBridge must be running on the Mac.";
        }

        void Connect()
        {
            if (!go.Enabled || list.SelectedIndex < 0) return;

            string host = hosts[list.SelectedIndex];
            go.Enabled = false;
            again.Enabled = false;
            text.Text = "Connecting...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string shown = "";
                    Action<string> showCode = delegate(string digits)
                    {
                        shown = digits.Substring(0, 3) + " " + digits.Substring(3);
                        Back(delegate { ShowCode(shown); });
                    };

                    byte[] key = Link.Pair(host, Environment.MachineName, showCode);
                    // Only the Mac's user saw both codes so far: something else in the
                    // network could have answered as "the Mac".
                    Back(delegate { ConfirmCode(host, key, shown); });
                }
                catch (Exception error)
                {
                    Back(delegate { ShowList("Not connected: " + error.Message + "."); });
                }
            });
        }

        void ShowCode(string shown)
        {
            list.Visible = false;
            code.Visible = true;
            code.Text = shown;
            text.Text = "Does the Mac show the same code? Then click Allow on the Mac.";
        }

        void ConfirmCode(string host, byte[] key, string shown)
        {
            // Enter answers No: only somebody who compared the codes should connect.
            DialogResult same = MessageBox.Show(
                this,
                "Did the Mac show the code " + shown + "?",
                "MagicBridge",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (same == DialogResult.Yes)
            {
                connected(host, key);
                Close();
                return;
            }

            ShowList("Not connected, as the codes differ. Try again; "
                + "if it happens again, something else in your network "
                + "answers as the Mac.");
        }

        // Back to the list of Macs, saying why.
        void ShowList(string message)
        {
            code.Visible = false;
            list.Visible = true;
            text.Text = message;
            again.Enabled = true;
            go.Enabled = true;
        }
    }
}
