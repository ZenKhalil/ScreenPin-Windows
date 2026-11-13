using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenPin
{
    public struct CaptureShortcut : IEquatable<CaptureShortcut>
    {
        public const uint Alt = 1, Control = 2, Shift = 4;
        public uint Modifiers { get; private set; }
        public Keys Key { get; private set; }
        public static CaptureShortcut Default { get { return new CaptureShortcut(Control | Shift, Keys.F8); } }

        public CaptureShortcut(uint modifiers, Keys key) : this()
        {
            Modifiers = modifiers;
            Key = key;
        }

        internal static bool IsSupportedKey(Keys key)
        {
            return (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9) ||
                (key >= Keys.F1 && key <= Keys.F24) || (key >= Keys.NumPad0 && key <= Keys.NumPad9) ||
                key == Keys.Insert || key == Keys.Home || key == Keys.End || key == Keys.PageUp || key == Keys.PageDown;
        }

        public bool IsValid { get { return ValidationError == null; } }
        public string ValidationError
        {
            get
            {
                if ((Modifiers & ~(Control | Alt | Shift)) != 0 || Key == Keys.LWin || Key == Keys.RWin)
                    return "Windows reserves shortcuts that use the Windows key.";
                if (Key == Keys.F12 || Key == Keys.PrintScreen || (Key == Keys.F4 && Modifiers == Alt) ||
                    (Key == Keys.Delete && Modifiers == (Control | Alt)) ||
                    (Key == Keys.Escape && (Modifiers == Control || Modifiers == (Control | Shift))) ||
                    (Key == Keys.Tab && (Modifiers == Alt || Modifiers == (Alt | Shift))))
                    return "Windows uses this shortcut. Choose another combination.";
                if (Modifiers == Control && (Key == Keys.A || Key == Keys.C || Key == Keys.X ||
                    Key == Keys.V || Key == Keys.Z || Key == Keys.Y || Key == Keys.S || Key == Keys.P ||
                    Key == Keys.F || Key == Keys.W || Key == Keys.F4 || Key == Keys.Insert) ||
                    Modifiers == Shift && (Key == Keys.Insert || Key == Keys.F10))
                    return "This is a standard editing or window shortcut. Choose another combination.";
                if (!IsSupportedKey(Key)) return "Choose a key from the list.";
                if ((Key >= Keys.A && Key <= Keys.Z || Key >= Keys.D0 && Key <= Keys.D9 ||
                    Key >= Keys.NumPad0 && Key <= Keys.NumPad9) && (Modifiers & (Control | Alt)) == 0)
                    return "Add Ctrl or Alt so regular typing stays available.";
                if (Modifiers == 0 && !(Key >= Keys.F1 && Key <= Keys.F24))
                    return "Add a modifier so this key stays available for navigation.";
                return null;
            }
        }

        internal static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)key - (int)Keys.D0).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return "Numpad " + ((int)key - (int)Keys.NumPad0);
            if (key == Keys.PageUp) return "Page Up";
            if (key == Keys.PageDown) return "Page Down";
            return key.ToString();
        }

        public override string ToString()
        {
            var parts = new List<string>(4);
            if ((Modifiers & Control) != 0) parts.Add("Ctrl");
            if ((Modifiers & Alt) != 0) parts.Add("Alt");
            if ((Modifiers & Shift) != 0) parts.Add("Shift");
            parts.Add(KeyName(Key));
            return String.Join(" + ", parts);
        }

        public bool Equals(CaptureShortcut other) { return Modifiers == other.Modifiers && Key == other.Key; }
        public override bool Equals(object value) { return value is CaptureShortcut && Equals((CaptureShortcut)value); }
        public override int GetHashCode() { return ((int)Modifiers << 16) ^ (int)Key; }
    }

    internal sealed class ShortcutRegistration : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        private readonly IntPtr window;
        private int activeId;
        private int nextId = 4078;
        private CaptureShortcut active;
        private bool disposed;

        public ShortcutRegistration(IntPtr window)
        {
            if (window == IntPtr.Zero) throw new ArgumentException("A window handle is required.", "window");
            this.window = window;
        }

        public bool IsRegistered { get { return activeId != 0; } }

        public bool Handles(IntPtr wParam, IntPtr lParam)
        {
            long message = lParam.ToInt64();
            return IsRegistered && wParam.ToInt64() == activeId &&
                ((uint)message & 0xbfff) == active.Modifiers && ((message >> 16) & 0xffff) == (int)active.Key;
        }

        public bool TrySet(CaptureShortcut candidate, Action save, out string error)
        {
            if (disposed) throw new ObjectDisposedException("ShortcutRegistration");
            error = candidate.ValidationError;
            if (error != null) return false;
            bool changing = !IsRegistered || !candidate.Equals(active);
            int proposedId = 0;
            if (changing)
            {
                proposedId = nextId;
                nextId = nextId == 0xbfff ? 4078 : nextId + 1;
                if (nextId == activeId) nextId = nextId == 0xbfff ? 4078 : nextId + 1;
                const uint noRepeat = 0x4000;
                if (!RegisterHotKey(window, proposedId, candidate.Modifiers | noRepeat, (uint)candidate.Key))
                {
                    int code = Marshal.GetLastWin32Error();
                    error = code == 1409 ? candidate + " is already in use. Choose another combination."
                        : "Windows could not register " + candidate + ". " + new Win32Exception(code).Message;
                    return false;
                }
            }

            try { if (save != null) save(); }
            catch (Exception ex)
            {
                if (changing) UnregisterHotKey(window, proposedId);
                error = "Could not save the shortcut. " + ex.Message;
                return false;
            }
            if (changing)
            {
                if (IsRegistered) UnregisterHotKey(window, activeId);
                active = candidate;
                activeId = proposedId;
            }
            return true;
        }

        public void Dispose()
        {
            if (IsRegistered) UnregisterHotKey(window, activeId);
            activeId = 0;
            disposed = true;
        }
    }

    internal sealed class ShortcutDialog : Form
    {
        private readonly Func<CaptureShortcut, string> apply;
        private readonly CheckBox ctrl = new CheckBox { Text = "Ctrl", AutoSize = true, Name = "shortcutCtrl" };
        private readonly CheckBox alt = new CheckBox { Text = "Alt", AutoSize = true, Name = "shortcutAlt" };
        private readonly CheckBox shift = new CheckBox { Text = "Shift", AutoSize = true, Name = "shortcutShift" };
        private readonly ComboBox key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Name = "shortcutKey" };
        private readonly List<Keys> keys = new List<Keys>();
        private readonly Label preview = new Label();
        private readonly Label feedback = new Label();
        private readonly StudioButton save = new StudioButton { Text = "Save shortcut", Name = "saveShortcutButton", Primary = true };
        private readonly Font normal = new Font("Segoe UI", 10);
        private readonly Font emphasis = new Font("Segoe UI Semibold", 13);
        private bool ready;

        public ShortcutDialog(CaptureShortcut initial, Func<CaptureShortcut, string> apply)
        {
            this.apply = apply;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = normal;
            ForeColor = StudioArt.Ink;
            BackColor = Color.White;
            Text = "Capture shortcut";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            ClientSize = new Size(450, 277);

            Label instructions = new Label { Text = "Choose modifiers and a key for capturing a screenshot.",
                AutoSize = false, Bounds = new Rectangle(20, 15, 410, 27) };
            Controls.Add(instructions);
            FlowLayoutPanel choices = new FlowLayoutPanel { Bounds = new Rectangle(20, 45, 407, 40),
                WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
            foreach (CheckBox modifier in new CheckBox[] { ctrl, alt, shift })
            {
                modifier.Margin = new Padding(0, 6, 17, 2);
                modifier.CheckedChanged += delegate { RefreshSelection(); };
                choices.Controls.Add(modifier);
            }
            key.Width = 123;
            key.AccessibleName = "Shortcut key";
            key.Margin = new Padding(1, 3, 0, 0);
            key.SelectedIndexChanged += delegate { RefreshSelection(); };
            choices.Controls.Add(key);
            Controls.Add(choices);
            AddRange(Keys.F1, Keys.F24); AddRange(Keys.A, Keys.Z); AddRange(Keys.D0, Keys.D9);
            AddRange(Keys.NumPad0, Keys.NumPad9);
            foreach (Keys k in new[] { Keys.Insert, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown }) AddKey(k);

            preview.Name = "shortcutPreview";
            preview.AccessibleName = "Selected shortcut";
            preview.Bounds = new Rectangle(20, 90, 410, 43);
            preview.TextAlign = ContentAlignment.MiddleCenter;
            preview.Font = emphasis;
            preview.BackColor = StudioArt.Pale;
            preview.ForeColor = StudioArt.Ink;
            Controls.Add(preview);
            feedback.Name = "shortcutFeedback";
            feedback.Bounds = new Rectangle(20, 142, 410, 67);
            Controls.Add(feedback);
            StudioButton cancel = new StudioButton { Text = "Cancel", Name = "cancelShortcutButton",
                Bounds = new Rectangle(190, 222, 95, 36), DialogResult = DialogResult.Cancel };
            save.Bounds = new Rectangle(294, 222, 136, 36);
            save.Click += SaveClicked;
            Controls.Add(cancel); Controls.Add(save);
            CancelButton = cancel;
            AcceptButton = save;
            ctrl.Checked = (initial.Modifiers & CaptureShortcut.Control) != 0;
            alt.Checked = (initial.Modifiers & CaptureShortcut.Alt) != 0;
            shift.Checked = (initial.Modifiers & CaptureShortcut.Shift) != 0;
            key.SelectedIndex = keys.IndexOf(initial.Key);
            ready = true;
            RefreshSelection();
            Shown += delegate { key.Focus(); };
        }

        private void AddRange(Keys first, Keys last)
        {
            for (int i = (int)first; i <= (int)last; i++) AddKey((Keys)i);
        }

        private void AddKey(Keys k)
        {
            keys.Add(k);
            key.Items.Add(CaptureShortcut.KeyName(k));
        }

        private CaptureShortcut Selection
        {
            get
            {
                uint modifiers = (ctrl.Checked ? CaptureShortcut.Control : 0) |
                    (alt.Checked ? CaptureShortcut.Alt : 0) | (shift.Checked ? CaptureShortcut.Shift : 0);
                return new CaptureShortcut(modifiers, key.SelectedIndex >= 0 ? keys[key.SelectedIndex] : Keys.None);
            }
        }

        // Capture a primary key while editing the key selector. Modifier checkboxes
        // let people select an occupied chord without actually triggering the other app.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys pressed = keyData & Keys.KeyCode;
            if (ready && key.Focused && !key.DroppedDown && CaptureShortcut.IsSupportedKey(pressed))
            {
                if ((keyData & Keys.Modifiers) != 0)
                {
                    ctrl.Checked = (keyData & Keys.Control) != 0;
                    alt.Checked = (keyData & Keys.Alt) != 0;
                    shift.Checked = (keyData & Keys.Shift) != 0;
                }
                key.SelectedIndex = keys.IndexOf(pressed);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void RefreshSelection()
        {
            if (!ready) return;
            CaptureShortcut candidate = Selection;
            preview.Text = candidate.ToString();
            string problem = candidate.ValidationError;
            save.Enabled = problem == null;
            SetFeedback(problem ?? "Saving checks for Windows and registered global shortcuts. Individual apps can also use the same keys while focused.", problem != null);
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            CaptureShortcut candidate = Selection;
            string error = candidate.ValidationError ?? apply(candidate);
            if (!String.IsNullOrEmpty(error)) { SetFeedback(error, true); return; }
            DialogResult = DialogResult.OK;
        }

        private void SetFeedback(string text, bool problem)
        {
            feedback.ForeColor = problem ? Color.FromArgb(150, 50, 53) : StudioArt.Muted;
            feedback.Text = text;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { normal.Dispose(); emphasis.Dispose(); }
        }
    }
}
