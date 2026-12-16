using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

partial class MainForm
{
    const string SettingsFilter = "Second Monitor settings|*.smsettings";

    void ExportSettings()
    {
        using var dialog = new SaveFileDialog { Filter = SettingsFilter, FileName = "SecondMonitor.smsettings" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        ReadControlsIntoSettings();
        File.WriteAllLines(dialog.FileName,settings.Export());
        Notify("Settings exported");
    }

    void ImportSettings()
    {
        using var dialog = new OpenFileDialog { Filter = SettingsFilter };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var next = AppSettings.Import(dialog.FileName);
        string On(bool value) => value ? "On" : "Off";
        string review = $"Replace the current settings with {Path.GetFileName(dialog.FileName)}?\n\n"+
            $"{next.Encoder} • {next.Fps} FPS • {next.BitrateKbps} kbit/s\n"+
            $"Tablet selection   {(next.TabletSerial == "" ? "Automatic" : next.TabletSerial)}\n"+
            $"Stream on launch   {On(next.AutoStartStreaming)}\nStart on known tablet   {On(next.StartOnKnownTablet)}\n"+
            $"Match resolution   {On(next.MatchOnConnect)}\nPC audio   {On(next.StreamAudio)}\nTablet keyboard   {On(next.KeyboardText)}\n\n"+
            "Saved profiles, touch calibration and Windows startup registration stay unchanged.";
        if (MessageBox.Show(this,review,"Import settings",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes || !SaveSettings(true,false,data:next)) return;
        settings = next;
        tablet = null;
        matchedSerial = null;
        nextPoll = nextInfo = 0;
        loading = true;
        try { LoadControlsFromSettings(); }
        finally { loading = false; }
        Notify("Settings imported");
    }

    void ManageProfiles()
    {
        using var dialog = new Form {
            Text = "Device profiles", Font = Font, BackColor = style.Canvas, ForeColor = style.Ink,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(540,390),
            AutoScaleDimensions = new SizeF(96,96), AutoScaleMode = AutoScaleMode.Dpi
        };
        var list = new ListBox { BackColor = style.Surface, ForeColor = style.Ink, BorderStyle = BorderStyle.None };
        var name = new TextBox { MaxLength = 64, BackColor = style.Surface, ForeColor = style.Ink, AccessibleName = "Profile name" };
        var detail = new Label { UseMnemonic = false };
        list.SetBounds(20,20,500,142);
        name.SetBounds(20,178,372,30);
        detail.SetBounds(20,224,500,94);
        dialog.Controls.AddRange(new Control[]{ list,name,detail });
        DashboardButton ButtonAt(string caption,int x,int y,int width)
        {
            var button = new DashboardButton { Text = caption, Style = style };
            button.SetBounds(x,y,width,36);
            dialog.Controls.Add(button);
            return button;
        }
        var rename = ButtonAt("Rename",402,173,118);
        var reset = ButtonAt("Reset to defaults",20,332,174);
        var delete = ButtonAt("Delete",204,332,100);
        var close = ButtonAt("Done",410,332,110);
        close.DialogResult = DialogResult.OK;
        dialog.CancelButton = close;
        string folder = TabletInfo.ProfilesFolder;
        string[] files = Array.Empty<string>();
        string Selected() => files[list.SelectedIndex];
        void RefreshDetail()
        {
            bool selected = list.SelectedIndex >= 0;
            rename.Enabled = delete.Enabled = reset.Enabled = name.Enabled = selected;
            name.Text = "";
            if (!selected) { detail.Text = "Save a device profile while a tablet is connected to see it here."; return; }
            var item = AppSettings.Load(Selected());
            name.Text = item.ProfileName;
            string resolution = item.Resolution == "" ? "Leave as is" : item.Resolution;
            detail.Text = $"{item.Encoder} • {item.Fps} FPS • {item.BitrateKbps} kbit/s • {resolution}\n"+
                $"Input   {(item.DisplayOnly ? "Off" : item.TouchScreenInput ? "Touch" : "Mouse")}    Audio   {(item.StreamAudio ? item.AudioVolume+"%" : "Off")}\n"+
                $"Display   {item.MonitorName}    Profile ID   {Path.GetFileName(Selected())[..10]}";
        }
        void Reload(int index)
        {
            list.Items.Clear();
            files = Directory.Exists(folder) ? Directory.GetFiles(folder,"*.txt")
                .Where(f=>Regex.IsMatch(Path.GetFileName(f),@"^[0-9A-F]{64}\.txt$")).Order().ToArray() : Array.Empty<string>();
            foreach (string file in files)
            {
                string label = AppSettings.Load(file).ProfileName;
                string id = Path.GetFileName(file);
                if (label == "") label = "Tablet "+id[..10];
                list.Items.Add(label+(devices.Any(d=>TabletInfo.ProfileFile(d)==id) ? "  •  Connected" : "  •  Offline"));
            }
            list.SelectedIndex = Math.Min(index,files.Length-1);
            RefreshDetail();
        }
        void Change(string action)
        {
            if (list.SelectedIndex < 0) return;
            string file = Selected();
            if (action != "Rename" && MessageBox.Show(dialog,
                action == "Delete" ? "Delete this profile and its backup? Its calibration will stay saved." :
                "Reset this profile to default streaming settings? Its name and display pairing will stay saved.",
                action+" profile",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                if (action == "Delete")
                {
                    File.Delete(file+".bak");
                    File.Delete(file);
                }
                else
                {
                    var profile = AppSettings.Load(file);
                    if (action == "Reset") profile = profile.ProfileDefaults();
                    else
                    {
                        if (string.IsNullOrWhiteSpace(name.Text) || name.Text.Any(char.IsControl))
                        { MessageBox.Show(dialog,"Enter a profile name."); return; }
                        profile.ProfileName = name.Text.Trim();
                    }
                    if (!profile.Save(file)) throw new IOException("Could not save this profile. Check folder permissions and free space.");
                }
                Reload(list.SelectedIndex);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(dialog,ex.Message); }
        }
        list.SelectedIndexChanged += (_,_) => RefreshDetail();
        rename.Click += (_,_) => Change("Rename");
        reset.Click += (_,_) => Change("Reset");
        delete.Click += (_,_) => Change("Delete");
        Reload(0);
        dialog.ShowDialog(this);
    }
}
