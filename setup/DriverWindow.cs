// MagicBridge Setup - asks where the scroll driver comes from when Windows doesn't have it
// yet: a file, or a download.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

class DriverWindow : Form
{
    public enum Choice { Skip, Download, File }

    public Choice Result = Choice.Skip;

    public string Path { get { return path.Text.Trim().Trim('"'); } }

    readonly TextBox path = new TextBox();
    readonly Label state = new Label();
    readonly Button use = new Button(), download = new Button();

    // near = the folder of the setup program, where a saved copy is looked for first
    public DriverWindow(string near)
    {
        Text = "MagicBridge Setup";
        ClientSize = new Size(500, 272);
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Font = new Font("Segoe UI", 9.75f);

        Label t = new Label();
        t.SetBounds(20, 16, 460, 112);
        t.Text = "Scrolling with the Magic Mouse needs Apple's driver, "
            + "which is not on this PC yet.\n\nDo you have the file " + ScrollDriver.FileName
            + "? Choose it here. Otherwise setup can download it.";
        path.SetBounds(20, 136, 356, 26);
        path.TextChanged += delegate { Look(); };
        Button browse = new Button();
        browse.Text = "Browse...";
        browse.SetBounds(384, 134, 96, 29);
        browse.Click += delegate { Browse(); };
        state.SetBounds(20, 170, 460, 40);

        use.Text = "Use this file";
        use.SetBounds(140, 222, 112, 32);
        use.Click += delegate { End(Choice.File); };
        download.Text = "Download";
        download.SetBounds(260, 222, 106, 32);
        download.Click += delegate { End(Choice.Download); };
        Button skip = new Button();
        skip.Text = "Skip";
        skip.SetBounds(374, 222, 106, 32);
        skip.Click += delegate { End(Choice.Skip); };
        Controls.AddRange(new Control[] { t, path, browse, state, use, download, skip });
        CancelButton = skip;

        string downloads = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        foreach (string d in new string[] { near, downloads })
        {
            if (path.Text == ""
                && ScrollDriver.IsDriver(System.IO.Path.Combine(d, ScrollDriver.FileName)))
                path.Text = System.IO.Path.Combine(d, ScrollDriver.FileName);
        }
        Look();
        Shown += delegate
        {
            Activate();
            (use.Enabled ? use : download).Focus();
        };
    }

    void End(Choice c)
    {
        Result = c;
        Close();
    }

    void Browse()
    {
        using (OpenFileDialog d = new OpenFileDialog())
        {
            d.Title = "Choose the Magic Mouse driver";
            d.Filter = "Magic Mouse driver (*.sys)|*.sys|All files|*.*";
            d.FileName = ScrollDriver.FileName;
            if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.FileName;
        }
    }

    void Look()
    {
        bool there = File.Exists(Path), ok = there && ScrollDriver.IsDriver(Path);
        use.Enabled = ok;
        AcceptButton = ok ? use : download;
        state.ForeColor = ok ? Color.SeaGreen : Color.Firebrick;
        state.Text = ok
            ? "This is the right file. Setup copies it to the Windows driver folder."
            : Path == "" ? ""
            : there ? "This is not the driver version MagicBridge needs."
            : "There is no file with this name.";
    }
}
