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
    internal sealed partial class MainForm : Form
    {
        private readonly AppSettings settings;
        private readonly ComboBox presets = new ComboBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly NumericUpDown[] numbers = new NumericUpDown[4];
        private readonly RegionMap map = new RegionMap();
        private readonly LinkLabel folder = new LinkLabel();
        private readonly Label status = new Label();
        private readonly Label shortcut = new Label();
        private readonly ToolTip tip = new ToolTip();
        private Button deleteButton;
        private CapturePreset current;
        private Rectangle initialBounds;
        private ShapeKind initialShape;
        private ShapeKind draftShape;
        private PointF[] draftOutline;
        private Size freeformAspect;
        private bool settingCoordinates;
        private string initialName;
        private bool updating;
        private bool busy;
        private ShortcutRegistration registration;
        private bool passiveRestore;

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
            StartPosition = FormStartPosition.CenterScreen;
            BuildStudio();
            RefreshFolder();
            ShowPreset(settings.Presets.FirstOrDefault(p =>
                String.Equals(p.Name, settings.SelectedName, StringComparison.OrdinalIgnoreCase))
                ?? settings.Presets.FirstOrDefault());
            ResumeLayout(true);
        }

        private Rectangle DraftBounds
        {
            get { return new Rectangle((int)numbers[0].Value, (int)numbers[1].Value,
                (int)numbers[2].Value, (int)numbers[3].Value); }
        }

        private bool Dirty
        {
            get
            {
                if (nameBox.Text.Trim() != initialName || DraftBounds != initialBounds || draftShape != initialShape)
                    return true;
                PointF[] originalOutline = current == null ? null : current.Outline;
                return draftShape == ShapeKind.Freeform && !Object.ReferenceEquals(draftOutline, originalOutline) &&
                    !(draftOutline ?? new PointF[0]).SequenceEqual(originalOutline ?? new PointF[0]);
            }
        }

        private void SetBoundsFields(Rectangle r)
        {
            settingCoordinates = true;
            try
            {
                numbers[0].Value = r.X;
                numbers[1].Value = r.Y;
                numbers[2].Value = r.Width;
                numbers[3].Value = r.Height;
            }
            finally { settingCoordinates = false; }
            RefreshMap();
        }

        private CapturePreset Draft()
        {
            return new CapturePreset { Name = nameBox.Text.Trim(), Bounds = DraftBounds,
                Shape = draftShape, Outline = draftShape == ShapeKind.Freeform ? draftOutline : null };
        }

        private void RefreshMap() { map.Draft = Draft(); }

        private static int ScaledLength(int length, int numerator, int denominator)
        {
            double scaled = Math.Round((double)length * numerator / denominator, MidpointRounding.AwayFromZero);
            return (int)Math.Max(1, Math.Min(Int32.MaxValue, scaled));
        }

        private void CoordinatesEdited(object sender, EventArgs e)
        {
            if (updating || settingCoordinates) return;
            settingCoordinates = true;
            try
            {
                bool widthEdited = sender == numbers[2];
                if (widthEdited || sender == numbers[3])
                {
                    NumericUpDown other = numbers[widthEdited ? 3 : 2];
                    int value = (int)((NumericUpDown)sender).Value;
                    if (draftShape == ShapeKind.Square || draftShape == ShapeKind.Circle)
                        other.Value = value;
                    else if (draftShape == ShapeKind.Freeform && freeformAspect.Width > 0 && freeformAspect.Height > 0)
                        other.Value = widthEdited ? ScaledLength(value, freeformAspect.Height, freeformAspect.Width)
                                                  : ScaledLength(value, freeformAspect.Width, freeformAspect.Height);
                }
            }
            finally { settingCoordinates = false; }
            RefreshMap();
        }

        private void SetShapeMode(ShapeKind shape)
        {
            if (busy || updating || draftShape == shape) return;
            draftShape = shape;
            Rectangle r = DraftBounds;
            if (shape == ShapeKind.Square || shape == ShapeKind.Circle)
            {
                r = ShapeGeometry.CenteredSquare(r);
            }
            else if (shape == ShapeKind.Freeform && draftOutline != null && freeformAspect.Width > 0)
            {
                r.Height = ScaledLength(r.Width, freeformAspect.Height, freeformAspect.Width);
            }
            UpdateShapeButtons(shape);
            SetBoundsFields(r);
            if (shape == ShapeKind.Freeform && draftOutline == null)
                SetStatus("Edit on screen to draw your outline.");
            else if (shape == ShapeKind.Square || shape == ShapeKind.Circle)
                SetStatus("Width and height are linked.");
            else SetStatus("Ready to edit or capture.");
        }

        private static Rectangle StarterBounds()
        {
            Rectangle display = Screen.PrimaryScreen.Bounds;
            int w = Math.Min(800, display.Width), h = Math.Min(600, display.Height);
            return new Rectangle(display.Left + (display.Width - w) / 2,
                display.Top + (display.Height - h) / 2, w, h);
        }

        private void ShowPreset(CapturePreset preset, ShapeKind newPresetShape = ShapeKind.Rectangle)
        {
            updating = true;
            try
            {
                current = preset;
                initialShape = preset == null ? newPresetShape : preset.Shape;
                presets.Items.Clear();
                foreach (CapturePreset p in settings.Presets) presets.Items.Add(p.Name);
                if (preset == null)
                {
                    int index = 1;
                    while (settings.Presets.Any(p => String.Equals(p.Name, "Region " + index,
                        StringComparison.OrdinalIgnoreCase))) index++;
                    initialName = "Region " + index;
                    initialBounds = StarterBounds();
                    if (initialShape == ShapeKind.Square || initialShape == ShapeKind.Circle)
                        initialBounds = ShapeGeometry.CenteredSquare(initialBounds);
                    presets.SelectedIndex = presets.Items.Add("(New region)");
                }
                else
                {
                    initialName = preset.Name;
                    initialBounds = preset.Bounds;
                    presets.SelectedIndex = settings.Presets.IndexOf(preset);
                }
                draftShape = initialShape;
                draftOutline = preset == null ? null : preset.Outline;
                freeformAspect = draftShape == ShapeKind.Freeform ? initialBounds.Size : Size.Empty;
                UpdateShapeButtons(draftShape);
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
            if (draftShape == ShapeKind.Freeform && !ShapeGeometry.HasUsableOutline(draftOutline))
            {
                Report("Draw a freeform outline", "Choose Edit on screen, then drag around the area you want to capture.");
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
                CapturePreset edited = Draft();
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
            ShapeKind tool = draftShape;
            if (!CanLeaveDraft()) return;
            ShowPreset(null, tool);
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
                ShowPreset(next, draftShape);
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
            CapturePreset chosen = null;
            CapturePreset initial = Draft();
            Exception failure = null;
            try
            {
                Hide();
                await Task.Delay(180);
                chosen = DesktopCapture.PickRegion(initial);
            }
            catch (Exception ex) { failure = ex; }
            finally { Show(); Activate(); busy = false; }
            if (failure != null) { Report("Could not select a region", failure.Message); return; }
            if (chosen != null)
            {
                draftShape = chosen.Shape;
                draftOutline = chosen.Outline;
                freeformAspect = chosen.Shape == ShapeKind.Freeform ? chosen.Bounds.Size : Size.Empty;
                UpdateShapeButtons(draftShape);
                SetBoundsFields(chosen.Bounds);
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
                CapturePreset capture = current;
                Directory.CreateDirectory(settings.OutputFolder);
                string path = NewCapturePath();
                if (hide) { Hide(); hidden = true; }
                await Task.Delay(180);
                DesktopCapture.SavePng(capture, path);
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
            registration = new ShortcutRegistration(Handle);
            TryRegisterShortcut();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (!busy && registration != null && !registration.IsRegistered) TryRegisterShortcut();
        }

        private void TryRegisterShortcut()
        {
            string error;
            registration.TrySet(settings.Shortcut, null, out error);
            DisplayShortcut(error);
        }

        private void DisplayShortcut(string error)
        {
            bool active = registration != null && registration.IsRegistered;
            shortcut.Text = settings.Shortcut.ToString() + (active ? "" : "  (unavailable)");
            tip.SetToolTip(shortcut, active ? "Capture the selected region while ScreenPin is open." : error);
        }

        private void ChangeShortcutClicked(object sender, EventArgs e)
        {
            if (busy || registration == null) return;
            busy = true;
            try
            {
                using (ShortcutDialog dialog = new ShortcutDialog(settings.Shortcut, ApplyShortcut))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        SetStatus("Capture shortcut saved.");
                }
            }
            finally { busy = false; }
        }

        private string ApplyShortcut(CaptureShortcut candidate)
        {
            CaptureShortcut previous = settings.Shortcut;
            string error;
            bool applied = registration.TrySet(candidate, delegate {
                if (candidate.Equals(previous)) return;
                settings.Shortcut = candidate;
                try { settings.Save(); }
                catch { settings.Shortcut = previous; throw; }
            }, out error);
            if (applied) DisplayShortcut(null);
            return applied ? null : error;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (registration != null) { registration.Dispose(); registration = null; }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message msg)
        {
            if (msg.Msg == 0x0312 && registration != null && registration.Handles(msg.WParam, msg.LParam))
            {
                IntPtr id = msg.WParam, chord = msg.LParam;
                if (!busy && IsWindowEnabled(Handle)) BeginInvoke(new Action(delegate {
                    if (!busy && registration != null && registration.Handles(id, chord) && IsWindowEnabled(Handle))
                        CaptureClicked(this, EventArgs.Empty);
                }));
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
            if (disposing) { tip.Dispose(); DisposeStudio(); }
            base.Dispose(disposing);
        }
    }
}
