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
        readonly Label text = new Label(), code = new Label();
        readonly ListBox list = new ListBox();
        readonly Button go = new Button(), again = new Button(), close = new Button();
        readonly List<string> hosts = new List<string>();
        readonly Action<string, byte[]> connected;

        public ConnectWindow(Action<string, byte[]> connected)
        {
            this.connected = connected;
            Text = "MagicBridge - Connect to Mac";
            ClientSize = new Size(460, 250);
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            Font = new Font("Segoe UI", 9.75f);

            text.SetBounds(16, 14, 428, 62);
            list.SetBounds(16, 82, 428, 110);
            code.SetBounds(16, 82, 428, 110);
            code.Font = new Font("Segoe UI", 40, FontStyle.Bold);
            code.TextAlign = ContentAlignment.MiddleCenter;
            code.Visible = false;

            again.Text = "Search again";
            again.SetBounds(16, 206, 110, 30);
            again.Click += delegate { Search(); };
            go.Text = "Connect";
            go.SetBounds(244, 206, 96, 30);
            go.Click += delegate { Connect(); };
            close.Text = "Cancel";
            close.SetBounds(348, 206, 96, 30);
            close.Click += delegate { Close(); };
            list.DoubleClick += delegate { Connect(); };

            Controls.AddRange(new Control[] { text, list, code, again, go, close });
            AcceptButton = go;
            CancelButton = close;
            Shown += delegate { Search(); };
        }

        void Back(Action a)
        {
            try
            {
                if (!IsDisposed) BeginInvoke(a);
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
            go.Enabled = again.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> found = new List<string>(), names = new List<string>();
                foreach (string h in NetworkScan.Run())
                {
                    string n = Link.Hello(h);
                    if (n != null)
                    {
                        found.Add(h);
                        names.Add(n);
                    }
                }
                Back(delegate
                {
                    hosts.AddRange(found);
                    foreach (string n in names) list.Items.Add(n);
                    again.Enabled = true;
                    go.Enabled = found.Count > 0;
                    if (found.Count > 0) list.SelectedIndex = 0;
                    text.Text = found.Count > 0
                        ? "Choose your Mac and click Connect. "
                            + "The Settings window of MagicBridge has to be open on the Mac."
                        : "No Mac found. Both computers must be on and in the same network, "
                            + "and MagicBridge must be running on the Mac.";
                });
            });
        }

        void Connect()
        {
            if (!go.Enabled || list.SelectedIndex < 0) return;
            string host = hosts[list.SelectedIndex];
            go.Enabled = again.Enabled = false;
            text.Text = "Connecting...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string shown = "";
                    byte[] key = Link.Pair(host, Environment.MachineName, delegate(string c)
                    {
                        shown = c.Substring(0, 3) + " " + c.Substring(3);
                        Back(delegate
                        {
                            list.Visible = false;
                            code.Visible = true;
                            code.Text = shown;
                            text.Text = "Does the Mac show the same code? "
                                + "Then click Allow on the Mac.";
                        });
                    });
                    // Only the Mac's user saw both codes so far: something else in the
                    // network could have answered as "the Mac".
                    Back(delegate
                    {
                        DialogResult same = MessageBox.Show(
                            this,
                            "Did the Mac show the code " + shown + "?",
                            "MagicBridge",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (same == DialogResult.Yes)
                        {
                            connected(host, key);
                            Close();
                        }
                        else
                        {
                            code.Visible = false;
                            list.Visible = true;
                            text.Text = "Not connected, as the codes differ. Try again; "
                                + "if it happens again, something else in your network "
                                + "answers as the Mac.";
                            again.Enabled = go.Enabled = true;
                        }
                    });
                }
                catch (Exception e)
                {
                    Back(delegate
                    {
                        code.Visible = false;
                        list.Visible = true;
                        text.Text = "Not connected: " + e.Message + ".";
                        again.Enabled = go.Enabled = true;
                    });
                }
            });
        }
    }
}
