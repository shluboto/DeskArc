// MagicBridge Setup - asks where Apple's driver comes from when Windows doesn't have all of it
// yet: from Apple, or from a copy.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MagicBridge;

class DriverWindow : Form
{
    public enum Choice { Skip, Download, File }

    public Choice Result = Choice.Skip;

    public string Path { get { return path.Text.Trim().Trim('"'); } }

    readonly TextBox path = new TextBox();
    readonly Label state = new Label();
    readonly Button use = new Button();
    readonly Button download = new Button();

    // near = the folder of the setup program, where a saved copy is looked for first
    public DriverWindow(string near)
    {
        Text = "MagicBridge Setup";
        Theme.Apply(this);
        BackColor = Theme.Card;
        ClientSize = Theme.Px(500, 272);
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        Label message = new Label();
        Theme.Place(message, 20, 16, 460, 112);
        message.Text = (ScrollDriver.Present
                ? "With Apple's complete driver the Magic Mouse scrolls right after it comes "
                    + "back from the Mac, without a pause."
                : "Swiping to scroll needs Apple's driver, which is not on this PC yet.")
            + "\n\nSetup can download it from Apple (" + ApplePackage.Megabytes + " MB). Apple "
            + "licenses it for Apple computers only, so decide for yourself. You can also "
            + "choose your own copy of " + ScrollDriver.FileName + ".";
        Theme.Place(path, 20, 136, 356, 26);
        path.TextChanged += delegate { Look(); };
        Button browse = new Button();
        browse.Text = "Browse...";
        Theme.Place(browse, 384, 134, 96, 29);
        browse.Click += delegate { Browse(); };
        Theme.Place(state, 20, 170, 460, 40);

        use.Text = "Use this file";
        Theme.Place(use, 130, 222, 104, 32);
        use.Click += delegate { End(Choice.File); };
        download.Text = "Download from Apple";
        Theme.Place(download, 242, 222, 150, 32);
        download.Click += delegate { End(Choice.Download); };
        Button skip = new Button();
        skip.Text = "Skip";
        Theme.Place(skip, 400, 222, 80, 32);
        skip.Click += delegate { End(Choice.Skip); };
        LinkLabel licence = new LinkLabel();
        licence.Text = "Apple's licence";
        Theme.Place(licence, 20, 229, 106, 22);
        licence.LinkClicked += delegate { ShowLicence(); };
        Controls.AddRange(new Control[]
        {
            message, path, browse, state, licence, use, download, skip
        });
        CancelButton = skip;

        FindSavedCopy(near);
        Look();
        Shown += delegate
        {
            Activate();
            (use.Enabled ? use : download).Focus();
        };
    }

    // Fills in a saved copy of the driver next to the setup program or in Downloads.
    void FindSavedCopy(string near)
    {
        string downloads = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");
        foreach (string folder in new string[] { near, downloads })
        {
            string file = System.IO.Path.Combine(folder, ScrollDriver.FileName);
            if (path.Text == "" && ScrollDriver.IsDriver(file)) path.Text = file;
        }
    }

    static void ShowLicence()
    {
        try
        {
            System.Diagnostics.Process.Start(ApplePackage.Licence);
        }
        catch (Exception) { }
    }

    void End(Choice choice)
    {
        Result = choice;
        Close();
    }

    void Browse()
    {
        using (OpenFileDialog dialog = new OpenFileDialog())
        {
            dialog.Title = "Choose the Magic Mouse driver";
            dialog.Filter = "Magic Mouse driver (*.sys)|*.sys|All files|*.*";
            dialog.FileName = ScrollDriver.FileName;
            if (dialog.ShowDialog(this) == DialogResult.OK) path.Text = dialog.FileName;
        }
    }

    void Look()
    {
        bool there = File.Exists(Path);
        bool ok = there && ScrollDriver.IsDriver(Path);
        use.Enabled = ok;
        AcceptButton = ok ? use : download;
        if (!Theme.Contrast) state.ForeColor = ok ? Color.SeaGreen : Color.Firebrick;
        state.Text = ok
            ? "This is the right file."
            : Path == "" ? ""
            : there ? "This is not the driver version MagicBridge needs."
            : "There is no file with this name.";
    }
}
