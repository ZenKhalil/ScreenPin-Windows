using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ScreenPin
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Ink = Color.FromArgb(33, 49, 64);
        private static readonly Color Muted = Color.FromArgb(70, 87, 103);
        private static readonly Color Blue = Color.FromArgb(22, 87, 165);
        private static readonly Color Line = Color.FromArgb(191, 203, 213);
        private const int HotkeyId = 4078;
        private readonly AppSettings settings;
        private readonly ComboBox presets = new ComboBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly NumericUpDown[] numbers = new NumericUpDown[4];
        private readonly RegionMap map = new RegionMap();
        private readonly LinkLabel folder = new LinkLabel();
        private readonly Label status = new Label();
        private readonly Label shortcut = new Label();
        private readonly ToolTip tip = new ToolTip();
        private readonly Font headingFont = new Font("Segoe UI", 17, FontStyle.Bold);
        private readonly Font captionFont = new Font("Segoe UI", 9);
        private readonly Font buttonFont = new Font("Segoe UI", 10, FontStyle.Bold);
        private Button deleteButton;
        private CapturePreset current;
        private Rectangle initialBounds;
        private string initialName;
        private bool updating;
        private bool busy;
        private bool hotkeyReady;
        private bool passiveRestore;

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y,
            int width, int height, uint flags);

        internal MainForm(AppSettings settings)
        {
            this.settings = settings;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10);
            Text = "ScreenPin";
            Icon = Icon.ExtractAssociatedIcon(typeof(MainForm).Assembly.Location);
            BackColor = Color.White;
            ForeColor = Ink;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(548, 524);
            MinimumSize = new Size(455, 455);
            BuildLayout();
            RefreshFolder();
            ShowPreset(settings.Presets.FirstOrDefault(p =>
                String.Equals(p.Name, settings.SelectedName, StringComparison.OrdinalIgnoreCase))
                ?? settings.Presets.FirstOrDefault());
            ResumeLayout(true);
        }

        private static TableLayoutPanel Row(params float[] widths)
        {
            TableLayoutPanel row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                Padding = Padding.Empty, ColumnCount = widths.Length, RowCount = 1 };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (float width in widths)
                row.ColumnStyles.Add(width < 0 ? new ColumnStyle(SizeType.Percent, 1)
                                               : new ColumnStyle(SizeType.Absolute, width));
            return row;
        }

        private Button MakeButton(string id, string text, EventHandler click, bool primary)
        {
            Button button = new Button { Name = id, Text = text, Height = primary ? 39 : 31,
                Dock = DockStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(6, 0, 0, 0), FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink,
                UseVisualStyleBackColor = false, Cursor = Cursors.Hand, Font = primary ? buttonFont : Font };
            button.FlatAppearance.BorderColor = primary ? Blue : Line;
            button.Click += click;
            return button;
        }

        private TableLayoutPanel WithLabel(string label, Control field)
        {
            TableLayoutPanel box = Row(-1);
            box.RowCount = 2;
            box.RowStyles.Clear();
            box.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
            box.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            box.Controls.Add(new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill,
                Margin = Padding.Empty, ForeColor = Muted, Font = captionFont }, 0, 0);
            box.Controls.Add(field, 0, 1);
            return box;
        }

        private void BuildLayout()
        {
            TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1,
                RowCount = 7, Padding = new Padding(20, 11, 20, 11), Margin = Padding.Empty };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new int[] { 50, 63, -1, 64, 61, 61, 60 })
                body.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            Controls.Add(body);

            TableLayoutPanel header = Row(-1, 150);
            header.Controls.Add(new Label { Text = "Capture region", Font = headingFont, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
            header.Controls.Add(MakeButton("pickButton", "Select on screen", PickClicked, false), 1, 0);
            body.Controls.Add(header, 0, 0);

            TableLayoutPanel saved = Row(-1, 65, 76);
            presets.Name = "presetPicker";
            presets.AccessibleName = "Saved regions";
            presets.DropDownStyle = ComboBoxStyle.DropDownList;
            presets.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            presets.Margin = Padding.Empty;
            presets.SelectedIndexChanged += PresetChanged;
            saved.Controls.Add(presets, 0, 0);
            saved.Controls.Add(MakeButton("newPresetButton", "New", NewClicked, false), 1, 0);
            deleteButton = MakeButton("deletePresetButton", "Delete", DeleteClicked, false);
            saved.Controls.Add(deleteButton, 2, 0);
            TableLayoutPanel savedField = WithLabel("Saved regions", saved);
            savedField.Padding = new Padding(0, 3, 0, 5);
            body.Controls.Add(savedField, 0, 1);
            body.Controls.Add(map, 0, 2);
            tip.SetToolTip(map, "Your connected displays and the selected area.");

            TableLayoutPanel coordinates = Row(-1, -1, -1, -1);
            string[] labels = { "Left (px)", "Top (px)", "Width (px)", "Height (px)" };
            string[] ids = { "leftInput", "topInput", "widthInput", "heightInput" };
            for (int i = 0; i < numbers.Length; i++)
            {
                NumericUpDown input = new NumericUpDown { Name = ids[i], AccessibleName = labels[i],
                    Minimum = i < 2 ? Int32.MinValue : 1, Maximum = Int32.MaxValue,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty };
                numbers[i] = input;
                input.ValueChanged += delegate { if (!updating) RefreshMap(); };
                TableLayoutPanel field = WithLabel(labels[i], input);
                if (i != 3) field.Margin = new Padding(0, 0, 9, 0);
                coordinates.Controls.Add(field, i, 0);
            }
            body.Controls.Add(coordinates, 0, 3);

            TableLayoutPanel naming = Row(-1, 116);
            nameBox.Name = "nameInput";
            nameBox.AccessibleName = "Region name";
            nameBox.MaxLength = 80;
            nameBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            nameBox.Margin = Padding.Empty;
            naming.Controls.Add(nameBox, 0, 0);
            naming.Controls.Add(MakeButton("savePresetButton", "Save preset",
                delegate { SaveDraft(false); }, false), 1, 0);
            TableLayoutPanel nameField = WithLabel("Region name", naming);
            nameField.Padding = new Padding(0, 0, 0, 8);
            body.Controls.Add(nameField, 0, 4);

            TableLayoutPanel destination = Row(-1, 94);
            folder.Name = "outputFolderLink";
            folder.Dock = DockStyle.Fill;
            folder.TextAlign = ContentAlignment.MiddleLeft;
            folder.AutoEllipsis = true;
            folder.LinkColor = Blue;
            folder.LinkBehavior = LinkBehavior.HoverUnderline;
            folder.Margin = Padding.Empty;
            folder.LinkClicked += OpenFolder;
            destination.Controls.Add(folder, 0, 0);
            destination.Controls.Add(MakeButton("changeFolderButton", "Change…", ChooseFolder, false), 1, 0);
            TableLayoutPanel destinationField = WithLabel("Save screenshots to", destination);
            destinationField.Padding = new Padding(0, 0, 0, 9);
            body.Controls.Add(destinationField, 0, 5);

            TableLayoutPanel actions = Row(-1, 150);
            actions.Padding = new Padding(0, 6, 0, 0);
            actions.Paint += delegate(object sender, PaintEventArgs e) {
                using (Pen pen = new Pen(Line)) e.Graphics.DrawLine(pen, 0, 0, actions.Width, 0);
            };
            TableLayoutPanel feedback = Row(-1);
            feedback.RowCount = 2;
            feedback.RowStyles.Clear();
            feedback.RowStyles.Add(new RowStyle(SizeType.Percent, 53));
            feedback.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
            status.Name = "statusLabel";
            status.Dock = DockStyle.Fill;
            status.Margin = Padding.Empty;
            status.TextAlign = ContentAlignment.BottomLeft;
            status.AutoEllipsis = true;
            shortcut.Font = captionFont;
            shortcut.ForeColor = Muted;
            shortcut.Dock = DockStyle.Fill;
            shortcut.Margin = Padding.Empty;
            shortcut.TextAlign = ContentAlignment.MiddleLeft;
            shortcut.AutoEllipsis = true;
            feedback.Controls.Add(status, 0, 0);
            feedback.Controls.Add(shortcut, 0, 1);
            actions.Controls.Add(feedback, 0, 0);
            actions.Controls.Add(MakeButton("captureButton", "Capture PNG", CaptureClicked, true), 1, 0);
            body.Controls.Add(actions, 0, 6);
        }

        private Rectangle DraftBounds
        {
            get { return new Rectangle((int)numbers[0].Value, (int)numbers[1].Value,
                (int)numbers[2].Value, (int)numbers[3].Value); }
        }

        private bool Dirty
        {
            get { return nameBox.Text.Trim() != initialName || DraftBounds != initialBounds; }
        }

        private void SetBoundsFields(Rectangle r)
        {
            numbers[0].Value = r.X;
            numbers[1].Value = r.Y;
            numbers[2].Value = r.Width;
            numbers[3].Value = r.Height;
            RefreshMap();
        }

        private void RefreshMap() { map.RegionBounds = DraftBounds; }

        private static Rectangle StarterBounds()
        {
            Rectangle display = Screen.PrimaryScreen.Bounds;
            int w = Math.Min(800, display.Width), h = Math.Min(600, display.Height);
            return new Rectangle(display.Left + (display.Width - w) / 2,
                display.Top + (display.Height - h) / 2, w, h);
        }

        private void ShowPreset(CapturePreset preset)
        {
            updating = true;
            try
            {
                current = preset;
                presets.Items.Clear();
                foreach (CapturePreset p in settings.Presets) presets.Items.Add(p.Name);
                if (preset == null)
                {
                    int index = 1;
                    while (settings.Presets.Any(p => String.Equals(p.Name, "Region " + index,
                        StringComparison.OrdinalIgnoreCase))) index++;
                    initialName = "Region " + index;
                    initialBounds = StarterBounds();
                    presets.SelectedIndex = presets.Items.Add("(New region)");
                }
                else
                {
                    initialName = preset.Name;
                    initialBounds = preset.Bounds;
                    presets.SelectedIndex = settings.Presets.IndexOf(preset);
                }
                nameBox.Text = initialName;
                SetBoundsFields(initialBounds);
                deleteButton.Enabled = current != null;
                SetStatus(preset == null ? "Select an area or enter its size." : "Ready to capture.");
            }
            finally { updating = false; }
        }

        private void SetStatus(string value)
        {
            status.Text = value;
            tip.SetToolTip(status, value);
        }

        private void RefreshFolder()
        {
            folder.Text = settings.OutputFolder;
            tip.SetToolTip(folder, "Open " + settings.OutputFolder);
        }

        // UI edits only replace list entries. Keeping the old references is enough for rollback.
        private bool Persist(Action change)
        {
            List<CapturePreset> old = new List<CapturePreset>(settings.Presets);
            string selected = settings.SelectedName, output = settings.OutputFolder;
            try
            {
                change();
                settings.Save();
                return true;
            }
            catch (Exception ex)
            {
                settings.Presets.Clear();
                settings.Presets.AddRange(old);
                settings.SelectedName = selected;
                settings.OutputFolder = output;
                Report("Could not save settings", ex.Message);
                return false;
            }
        }

        private void Report(string title, string text)
        {
            SetStatus(title + ".");
            MessageBox.Show(this, text, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private bool SaveDraft(bool forCapture)
        {
            string name = nameBox.Text.Trim();
            if (name.Length == 0 || settings.Presets.Any(p => p != current &&
                String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                Report("Choose a region name", "Give this region a unique name.");
                nameBox.Focus();
                return false;
            }
            Rectangle area = DraftBounds;
            if (!DesktopCapture.IsOnScreen(area))
            {
                Report("Region is outside the screen", "Connect the display this region uses, or choose an area within your current screens.");
                return false;
            }
            if (current == null || Dirty)
            {
                CapturePreset edited = new CapturePreset { Name = name, Bounds = area };
                if (!Persist(delegate {
                    if (current == null) settings.Presets.Add(edited);
                    else settings.Presets[settings.Presets.IndexOf(current)] = edited;
                    settings.SelectedName = name;
                })) return false;
                ShowPreset(edited);
            }
            if (!forCapture) SetStatus("Saved “" + name + "”.");
            return true;
        }

        private bool CanLeaveDraft()
        {
            if (!Dirty) return true;
            DialogResult reply = MessageBox.Show(this, "Save your changes to this region?",
                "ScreenPin", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return reply == DialogResult.No || (reply == DialogResult.Yes && SaveDraft(false));
        }

        private void PresetChanged(object sender, EventArgs e)
        {
            int index = presets.SelectedIndex;
            if (updating || index < 0 || index >= settings.Presets.Count) return;
            CapturePreset target = settings.Presets[index];
            if (target == current) return;
            if (CanLeaveDraft() && Persist(delegate { settings.SelectedName = target.Name; }))
                ShowPreset(target);
            else
            {
                updating = true;
                try { presets.SelectedIndex = current == null ? presets.Items.Count - 1 : settings.Presets.IndexOf(current); }
                finally { updating = false; }
            }
        }

        private void NewClicked(object sender, EventArgs e)
        {
            if (!CanLeaveDraft()) return;
            ShowPreset(null);
            nameBox.Focus();
            nameBox.SelectAll();
        }

        private void DeleteClicked(object sender, EventArgs e)
        {
            if (current == null) return;
            if (MessageBox.Show(this, "Delete the saved region “" + current.Name + "”?",
                "Delete region", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            CapturePreset next = settings.Presets.FirstOrDefault(p => p != current);
            if (Persist(delegate { settings.Presets.Remove(current); settings.SelectedName = next == null ? "" : next.Name; }))
                ShowPreset(next);
        }

        private void ChooseFolder(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog {
                Description = "Choose where ScreenPin saves PNG files", SelectedPath = settings.OutputFolder })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (Persist(delegate { settings.OutputFolder = dialog.SelectedPath; })) RefreshFolder();
            }
        }

        private void OpenFolder(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(settings.OutputFolder);
                Process.Start(new ProcessStartInfo(settings.OutputFolder) { UseShellExecute = true, Verb = "open" });
            }
            catch (Exception ex) { Report("Could not open the folder", ex.Message); }
        }

        private async void PickClicked(object sender, EventArgs e)
        {
            if (busy) return;
            busy = true;
            Rectangle? chosen = null;
            Exception failure = null;
            try
            {
                Hide();
                await Task.Delay(180);
                chosen = DesktopCapture.PickRegion();
            }
            catch (Exception ex) { failure = ex; }
            finally { Show(); Activate(); busy = false; }
            if (failure != null) { Report("Could not select a region", failure.Message); return; }
            if (chosen.HasValue)
            {
                SetBoundsFields(chosen.Value);
                SetStatus("Area selected. Save it or capture.");
            }
        }

        private string NewCapturePath()
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string stem = new string(current.Name.Take(48).Select(c =>
                Char.IsControl(c) || invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
            string time = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            return Path.Combine(settings.OutputFolder, time + "_" + stem + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".png");
        }

        private async void CaptureClicked(object sender, EventArgs e)
        {
            if (busy) return;
            busy = true;
            IntPtr previous = GetForegroundWindow();
            bool foreground = previous == Handle;
            bool hide = Visible && WindowState != FormWindowState.Minimized;
            bool hidden = false;
            Exception failure = null;
            try
            {
                if (!SaveDraft(true)) return;
                Rectangle area = current.Bounds;
                Directory.CreateDirectory(settings.OutputFolder);
                string path = NewCapturePath();
                if (hide) { Hide(); hidden = true; }
                await Task.Delay(180);
                DesktopCapture.SavePng(area, path);
                SetStatus("Saved PNG at " + DateTime.Now.ToString("T") + ".");
                tip.SetToolTip(status, path);
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                if (hidden)
                {
                    passiveRestore = !foreground;
                    try
                    {
                        Show();
                        if (foreground) Activate();
                        else if (previous != IntPtr.Zero) SetWindowPos(Handle, previous, 0, 0, 0, 0, 0x0013);
                    }
                    finally { passiveRestore = false; }
                }
                busy = false;
            }
            if (failure != null) Report("Could not save the screenshot", failure.Message);
        }

        protected override bool ShowWithoutActivation { get { return passiveRestore; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            const uint controlShiftNoRepeat = 0x0002 | 0x0004 | 0x4000;
            hotkeyReady = RegisterHotKey(Handle, HotkeyId, controlShiftNoRepeat, (uint)Keys.F8);
            shortcut.Text = hotkeyReady ? "Shortcut   Ctrl + Shift + F8" : "Shortcut in use. Use Capture PNG.";
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkeyReady) UnregisterHotKey(Handle, HotkeyId);
            hotkeyReady = false;
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message msg)
        {
            if (msg.Msg == 0x0312 && msg.WParam.ToInt32() == HotkeyId)
            {
                if (!busy && IsWindowEnabled(Handle)) BeginInvoke(new Action(delegate { CaptureClicked(this, EventArgs.Empty); }));
                return;
            }
            base.WndProc(ref msg);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && (busy || !CanLeaveDraft())) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tip.Dispose(); headingFont.Dispose(); captionFont.Dispose(); buttonFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
