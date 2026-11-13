using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenPin
{
    // All mouse geometry uses physical pixels relative to the virtual desktop's top left.
    internal sealed class ShapeEditor : Form
    {
        private enum Gesture { Idle, Draw, Move, Resize }
        private readonly Rectangle desktop;
        private readonly Bitmap snapshot;
        private ShapeKind kind;
        private readonly string presetName;
        private readonly Rectangle toolDisplay;
        private readonly List<Point> stroke = new List<Point>();
        private readonly Font titleFont = new Font("Segoe UI", 11, FontStyle.Bold);
        private readonly Font infoFont = new Font("Segoe UI", 9);
        private readonly Font actionFont = new Font("Segoe UI", 9, FontStyle.Bold);
        private static readonly Color Accent = Color.FromArgb(185, 170, 255);
        private Rectangle box;
        private PointF[] outline;
        private Rectangle before;
        private PointF[] beforeOutline;
        private Point press;
        private Point cursorPoint;
        private int corner;
        private Gesture gesture;
        private Rectangle tools, cancel, done;
        private Button squareLock;
        private float scale = 1;
        private bool showTools = true;
        private string notice;

        public CapturePreset Selection { get; private set; }

        internal ShapeEditor(Rectangle desktop, Bitmap snapshot, CapturePreset initial)
        {
            this.desktop = desktop;
            this.snapshot = snapshot;
            kind = initial.Shape;
            presetName = initial.Name;
            Rectangle monitor = Rectangle.Intersect(desktop, Screen.FromPoint(Cursor.Position).Bounds);
            if (monitor.IsEmpty || monitor.Width <= 0 || monitor.Height <= 0) monitor = desktop;
            monitor.Offset(-desktop.X, -desktop.Y);
            toolDisplay = monitor;
            if (DesktopCapture.IsOnScreen(initial.Bounds) && desktop.Contains(initial.Bounds) &&
                (kind != ShapeKind.Freeform || ShapeGeometry.HasUsableOutline(initial.Outline)))
            {
                box = initial.Bounds;
                box.Offset(-desktop.X, -desktop.Y);
                if (IsSymmetric) box = ShapeGeometry.CenteredSquare(box);
                outline = initial.Outline;
            }
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            KeyPreview = true;
            TopMost = true;
            DoubleBuffered = true;
            UpdateWindowTitle();
            Bounds = desktop;
            Cursor = Cursors.Cross;
            if (kind == ShapeKind.Rectangle)
            {
                squareLock = new Button { Name = "lockSquareButton", Text = "Lock to square", FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(56, 57, 79), ForeColor = Color.White,
                    Font = actionFont, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
                    AccessibleName = "Lock to square", AccessibleDescription = "Set equal sides and lock the shape for this edit. Shortcut S." };
                squareLock.FlatAppearance.BorderColor = Color.FromArgb(130, 123, 163);
                squareLock.Click += delegate { LockSquare(); };
                Controls.Add(squareLock);
            }
            LayoutTools();
        }

        private bool IsSymmetric { get { return kind == ShapeKind.Square || kind == ShapeKind.Circle; } }
        private bool HasShape { get { return box.Width > 0 && box.Height > 0; } }
        private int Px(int size) { return (int)Math.Round(size * scale); }

        private bool Covered(Rectangle local)
        {
            local.Offset(desktop.Location);
            return DesktopCapture.IsOnScreen(local);
        }

        private void UpdateWindowTitle()
        {
            Text = "Edit " + kind.ToString().ToLowerInvariant() + " on screen";
            AccessibleName = Text;
        }

        private void LockSquare()
        {
            if (gesture != Gesture.Idle || kind != ShapeKind.Rectangle) return;
            if (HasShape)
            {
                box = ShapeGeometry.CenteredSquare(box);
                if (!Covered(box))
                {
                    Point center = new Point(desktop.X + box.X + box.Width / 2, desktop.Y + box.Y + box.Height / 2);
                    Rectangle display = Rectangle.Intersect(desktop, Screen.FromPoint(center).Bounds);
                    display.Offset(-desktop.X, -desktop.Y);
                    int side = Math.Min(box.Width, Math.Min(display.Width, display.Height));
                    box = new Rectangle(Math.Max(display.Left, Math.Min(box.X, display.Right - side)),
                        Math.Max(display.Top, Math.Min(box.Y, display.Bottom - side)), side, side);
                }
            }
            kind = ShapeKind.Square;
            notice = null;
            UpdateWindowTitle();
            LayoutTools();
            Invalidate();
        }

        private void ShowSquareLock()
        {
            if (squareLock != null) squareLock.Visible = kind == ShapeKind.Rectangle && showTools && gesture == Gesture.Idle;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = desktop;
            using (Graphics g = CreateGraphics()) scale = Math.Max(1f, g.DpiX / 96f);
            LayoutTools();
            Activate();
        }

        private void LayoutTools()
        {
            int margin = Math.Min(Px(16), Math.Max(1, toolDisplay.Width / 30));
            int w = Math.Max(1, Math.Min(Px(kind == ShapeKind.Rectangle ? 780 : 700), toolDisplay.Width - margin * 2));
            int h = Math.Min(Px(74), Math.Max(1, toolDisplay.Height - margin * 2));
            int x = toolDisplay.Left + (toolDisplay.Width - w) / 2;
            Rectangle top = new Rectangle(x, toolDisplay.Top + margin, w, h);
            Rectangle bottom = new Rectangle(x, toolDisplay.Bottom - margin - h, w, h);
            // Prefer the position with fewer covered handles. H can hide the controls entirely.
            tools = ToolOverlap(top) <= ToolOverlap(bottom) ? top : bottom;
            int buttonWidth = Math.Min(Px(68), Math.Max(1, (w - margin * 3) / 4));
            int buttonHeight = Math.Min(Px(34), h);
            done = new Rectangle(tools.Right - margin - buttonWidth,
                tools.Top + (h - buttonHeight) / 2, buttonWidth, buttonHeight);
            cancel = new Rectangle(done.Left - Px(6) - buttonWidth, done.Y, buttonWidth, buttonHeight);
            if (squareLock != null)
            {
                int lockWidth = Math.Min(Px(116), Math.Max(1, w / 3));
                squareLock.Bounds = new Rectangle(cancel.Left - Px(8) - lockWidth, cancel.Top, lockWidth, buttonHeight);
                ShowSquareLock();
            }
        }

        private long ToolOverlap(Rectangle candidate)
        {
            if (!HasShape) return 0;
            Rectangle hit = Rectangle.Intersect(candidate, box);
            long cost = (long)hit.Width * hit.Height;
            for (int i = 0; i < 4; i++)
                if (Rectangle.Inflate(candidate, Px(10), Px(10)).Contains(CornerOf(box, i))) cost += 1000000000;
            return cost;
        }

        private static Point CornerOf(Rectangle r, int index)
        {
            return new Point((index & 1) == 0 ? r.Left : r.Right - 1, (index & 2) == 0 ? r.Top : r.Bottom - 1);
        }

        private Point InDesktop(Point p)
        {
            return new Point(Math.Max(0, Math.Min(desktop.Width - 1, p.X)),
                             Math.Max(0, Math.Min(desktop.Height - 1, p.Y)));
        }

        private int CornerAt(Point p)
        {
            if (!HasShape) return -1;
            // Keep the interior of small shapes available for dragging; the outside handles
            // retain their full hit targets even when the shape is only a few pixels wide.
            int radius = Px(10);
            if (box.Contains(p)) radius = Math.Min(radius, Math.Min(box.Width, box.Height) / 4);
            int nearest = -1, best = Int32.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Point c = CornerOf(box, i);
                int dx = Math.Abs(c.X - p.X), dy = Math.Abs(c.Y - p.Y);
                if (dx > radius || dy > radius) continue;
                int distance = dx * dx + dy * dy;
                if (distance < best) { best = distance; nearest = i; }
            }
            return nearest;
        }

        private bool Inside(Point p)
        {
            if (!box.Contains(p)) return false;
            if (kind == ShapeKind.Rectangle || kind == ShapeKind.Square) return true;
            using (GraphicsPath path = ShapeGeometry.Path(kind, box, outline))
                return path.IsVisible(p.X + 0.5f, p.Y + 0.5f);
        }

        private void UpdateCursor(Point p)
        {
            if (showTools && (done.Contains(p) || cancel.Contains(p))) { Cursor = Cursors.Hand; return; }
            int hit = CornerAt(p);
            if (hit >= 0) Cursor = hit == 0 || hit == 3 ? Cursors.SizeNWSE : Cursors.SizeNESW;
            else Cursor = Inside(p) ? Cursors.SizeAll : Cursors.Cross;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || gesture != Gesture.Idle) return;
            Point p = InDesktop(e.Location);
            if (showTools && done.Contains(p)) { AcceptShape(); return; }
            if (showTools && cancel.Contains(p)) { DialogResult = DialogResult.Cancel; return; }
            if (showTools && tools.Contains(p)) return;
            press = cursorPoint = p;
            before = box;
            beforeOutline = outline;
            notice = null;
            corner = CornerAt(p);
            if (corner >= 0) gesture = Gesture.Resize;
            else if (Inside(p)) gesture = Gesture.Move;
            else
            {
                if (IsSymmetric && !Covered(new Rectangle(p, new Size(1, 1)))) return;
                gesture = Gesture.Draw;
                outline = null;
                stroke.Clear();
                if (kind == ShapeKind.Freeform)
                {
                    box = Rectangle.Empty;
                    AddSample(p);
                }
                else box = new Rectangle(p, new Size(1, 1));
            }
            Capture = true;
            ShowSquareLock();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = InDesktop(e.Location);
            if (gesture == Gesture.Idle) { UpdateCursor(p); return; }
            UpdateGesture(p);
        }

        private void UpdateGesture(Point p)
        {
            Rectangle old = box;
            Point last = cursorPoint;
            cursorPoint = p;
            if (gesture == Gesture.Move)
                MoveBox(before.X + p.X - press.X, before.Y + p.Y - press.Y);
            else if (gesture == Gesture.Resize)
            {
                Point start = CornerOf(before, corner);
                Point target = InDesktop(new Point(start.X + p.X - press.X, start.Y + p.Y - press.Y));
                box = DragBox(CornerOf(before, 3 - corner), target, true);
            }
            else if (kind == ShapeKind.Freeform) AddSample(p);
            else box = DragBox(press, p, false);
            Rectangle changed = Rectangle.Union(old, box);
            if (kind == ShapeKind.Freeform && gesture == Gesture.Draw && stroke.Count > 0)
                changed = Rectangle.FromLTRB(Math.Min(p.X, last.X), Math.Min(p.Y, last.Y),
                                             Math.Max(p.X, last.X) + 1, Math.Max(p.Y, last.Y) + 1);
            changed.Inflate(Px(12), Px(12));
            Invalidate(changed);
            Invalidate(tools);
        }

        private void MoveBox(int x, int y)
        {
            Rectangle target = new Rectangle(Math.Max(0, Math.Min(desktop.Width - box.Width, x)),
                Math.Max(0, Math.Min(desktop.Height - box.Height, y)), box.Width, box.Height);
            if (!IsSymmetric || Covered(target)) box = target;
        }

        private static Rectangle AnchoredBox(Point anchor, int sx, int sy, int width, int height)
        {
            return new Rectangle(sx > 0 ? anchor.X : anchor.X - width + 1,
                                 sy > 0 ? anchor.Y : anchor.Y - height + 1, width, height);
        }

        private Rectangle FitSquare(Point anchor, int sx, int sy, int side)
        {
            Rectangle target = AnchoredBox(anchor, sx, sy, side, side);
            if (Covered(target)) return target;
            if (!Covered(AnchoredBox(anchor, sx, sy, 1, 1))) return before;
            // All smaller squares share this anchor and are contained in the larger square.
            int low = 1, high = side - 1;
            while (low < high)
            {
                int middle = low + (high - low + 1) / 2;
                if (Covered(AnchoredBox(anchor, sx, sy, middle, middle))) low = middle;
                else high = middle - 1;
            }
            return AnchoredBox(anchor, sx, sy, low, low);
        }

        private Rectangle DragBox(Point anchor, Point target, bool resizing)
        {
            int sx = target.X == anchor.X && resizing ? ((corner & 1) == 0 ? -1 : 1) : (target.X < anchor.X ? -1 : 1);
            int sy = target.Y == anchor.Y && resizing ? ((corner & 2) == 0 ? -1 : 1) : (target.Y < anchor.Y ? -1 : 1);
            int w = Math.Abs(target.X - anchor.X) + 1, h = Math.Abs(target.Y - anchor.Y) + 1;
            int maxW = sx > 0 ? desktop.Width - anchor.X : anchor.X + 1;
            int maxH = sy > 0 ? desktop.Height - anchor.Y : anchor.Y + 1;
            if (IsSymmetric)
            {
                int side = Math.Max(w, h);
                if (resizing)
                    side = Math.Abs(w - before.Width) >= Math.Abs(h - before.Width) ? w : h;
                return FitSquare(anchor, sx, sy, Math.Min(side, Math.Min(maxW, maxH)));
            }
            else if (resizing && kind == ShapeKind.Freeform)
            {
                double factorX = (double)w / before.Width, factorY = (double)h / before.Height;
                double factor = Math.Abs(factorX - 1) >= Math.Abs(factorY - 1) ? factorX : factorY;
                factor = Math.Min(factor, Math.Min((double)maxW / before.Width, (double)maxH / before.Height));
                w = Math.Max(1, Math.Min(maxW, (int)Math.Round(before.Width * factor)));
                h = Math.Max(1, Math.Min(maxH, (int)Math.Round(before.Height * factor)));
            }
            return AnchoredBox(anchor, sx, sy, w, h);
        }

        private void AddSample(Point p)
        {
            if (stroke.Count > 0 && stroke[stroke.Count - 1] == p) return;
            if (stroke.Count >= 8192)
            {
                int retained = 0;
                for (int i = 0; i < stroke.Count; i += 2) stroke[retained++] = stroke[i];
                stroke.RemoveRange(retained, stroke.Count - retained);
                Invalidate();
            }
            stroke.Add(p);
        }

        private bool FinishStroke()
        {
            if (stroke.Count < 3) return false;
            int left = stroke[0].X, top = stroke[0].Y, right = left, bottom = top;
            foreach (Point p in stroke)
            {
                left = Math.Min(left, p.X); right = Math.Max(right, p.X);
                top = Math.Min(top, p.Y); bottom = Math.Max(bottom, p.Y);
            }
            if (right == left || bottom == top) return false;
            PointF[] normalized = new PointF[stroke.Count];
            for (int i = 0; i < stroke.Count; i++)
                normalized[i] = new PointF((float)(stroke[i].X - left) / (right - left),
                                           (float)(stroke[i].Y - top) / (bottom - top));
            if (!ShapeGeometry.HasUsableOutline(normalized)) return false;
            box = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            outline = normalized;
            return true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || gesture == Gesture.Idle) return;
            UpdateGesture(InDesktop(e.Location));
            if (gesture == Gesture.Draw && kind == ShapeKind.Freeform && !FinishStroke())
            {
                box = before; outline = beforeOutline;
                notice = "Trace around an area, then release to close the outline.";
            }
            gesture = Gesture.Idle;
            Capture = false;
            stroke.Clear();
            LayoutTools();
            UpdateCursor(InDesktop(e.Location));
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (gesture == Gesture.Idle || Capture) return;
            box = before; outline = beforeOutline; gesture = Gesture.Idle; stroke.Clear();
            LayoutTools();
            Invalidate();
        }

        private void AcceptShape()
        {
            if (gesture != Gesture.Idle) return;
            if (!HasShape) { notice = "Draw a shape first."; showTools = true; ShowSquareLock(); Invalidate(); return; }
            Rectangle global = box;
            global.Offset(desktop.Location);
            if (!DesktopCapture.IsOnScreen(global))
            {
                notice = "Move the shape onto your connected displays.";
                showTools = true;
                ShowSquareLock();
                Invalidate();
                return;
            }
            Selection = new CapturePreset { Name = presetName, Shape = kind, Bounds = global,
                Outline = outline == null ? null : (PointF[])outline.Clone() };
            DialogResult = DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            if (keyData == Keys.Enter) { AcceptShape(); return true; }
            if (gesture == Gesture.Idle)
            {
                if (keyData == Keys.H) { showTools = !showTools; ShowSquareLock(); Invalidate(); return true; }
                if (keyData == Keys.S && kind == ShapeKind.Rectangle) { LockSquare(); return true; }
                if (keyData == Keys.R)
                {
                    box = Rectangle.Empty; outline = null; notice = null;
                    LayoutTools(); Invalidate(); return true;
                }
                Keys key = keyData & Keys.KeyCode;
                if (HasShape && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down))
                {
                    int step = (keyData & Keys.Shift) != 0 ? 10 : 1;
                    int x = key == Keys.Left ? -step : (key == Keys.Right ? step : 0);
                    int y = key == Keys.Up ? -step : (key == Keys.Down ? step : 0);
                    MoveBox(box.X + x, box.Y + y);
                    notice = null; LayoutTools(); Invalidate(); return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, snapshot.Size));
            if (clip.IsEmpty) return;
            g.DrawImage(snapshot, clip, clip, GraphicsUnit.Pixel);
            using (Brush shade = new SolidBrush(Color.FromArgb(140, 17, 21, 42))) g.FillRectangle(shade, clip);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (HasShape)
            {
                using (GraphicsPath path = ShapeGeometry.Path(kind, box, outline))
                using (Pen edge = new Pen(Accent, Math.Max(2, Px(2))))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    g.DrawImage(snapshot, clip, clip, GraphicsUnit.Pixel);
                    g.Restore(state);
                    g.DrawPath(edge, path);
                }
                if (kind == ShapeKind.Circle || kind == ShapeKind.Freeform)
                    using (Pen guide = new Pen(Color.FromArgb(158, Accent)) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(guide, box.X, box.Y, box.Width - 1, box.Height - 1);
                DrawHandles(g);
            }
            else if (gesture == Gesture.Draw && stroke.Count > 1)
                using (Pen pen = new Pen(Accent, Math.Max(2, Px(2))) { LineJoin = LineJoin.Round })
                    g.DrawLines(pen, stroke.ToArray());
            if (showTools && gesture == Gesture.Idle) DrawTools(g);
            else if (showTools && kind == ShapeKind.Square && HasShape)
            {
                string size = box.Width + " × " + box.Height + " px  ·  1:1 locked";
                Size textSize = TextRenderer.MeasureText(size, actionFont);
                int width = Math.Min(tools.Width, textSize.Width + Px(24));
                int height = Math.Min(tools.Height, textSize.Height + Px(12));
                Rectangle badge = new Rectangle(tools.Left + (tools.Width - width) / 2,
                    tools.Top + (tools.Height - height) / 2, width, height);
                PaintAction(g, badge, size, Color.FromArgb(32, 33, 55), Accent);
            }
        }

        private void DrawHandles(Graphics g)
        {
            int size = Px(9);
            using (Brush dark = new SolidBrush(Color.FromArgb(48, 37, 83)))
            using (Brush light = new SolidBrush(Accent))
                for (int i = 0; i < 4; i++)
                {
                    Point c = CornerOf(box, i);
                    Rectangle handle = new Rectangle(c.X - size / 2, c.Y - size / 2, size, size);
                    g.FillRectangle(dark, handle);
                    handle.Inflate(-1, -1);
                    g.FillRectangle(light, handle);
                }
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int diameter = Math.Max(1, Math.Min(2 * radius, Math.Min(r.Width, r.Height)));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, diameter, diameter, 180, 90);
            path.AddArc(r.Right - diameter, r.Top, diameter, diameter, 270, 90);
            path.AddArc(r.Right - diameter, r.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(r.Left, r.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DrawTools(Graphics g)
        {
            using (GraphicsPath card = Rounded(tools, Px(13)))
            using (Brush background = new SolidBrush(Color.FromArgb(250, 32, 33, 55)))
            using (Pen border = new Pen(Color.FromArgb(106, 101, 139)))
            {
                g.FillPath(background, card);
                g.DrawPath(border, card);
            }
            int firstAction = kind == ShapeKind.Rectangle ? squareLock.Left : cancel.Left;
            int x = tools.Left + Px(16), w = Math.Max(0, firstAction - x - Px(6));
            string shapeLabel = kind == ShapeKind.Square ? "Square · 1:1 locked" : kind.ToString();
            string heading = shapeLabel + (HasShape ? "    " + box.Width + " × " + box.Height + " px" : "");
            string hint = notice ?? (HasShape ? "Drag to move • Drag a corner to resize • R redraws • H hides tools"
                : (kind == ShapeKind.Freeform ? "Trace an outline and release • H hides tools" : "Drag to draw an area • H hides tools"));
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
                                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g, heading, titleFont, new Rectangle(x, tools.Y + Px(7), w, Px(28)), Color.White, flags);
            TextRenderer.DrawText(g, hint, infoFont, new Rectangle(x, tools.Y + Px(34), w, tools.Height - Px(35)),
                                  Color.FromArgb(220, 217, 240), flags);
            PaintAction(g, cancel, "Cancel", Color.FromArgb(56, 57, 79), Color.White);
            PaintAction(g, done, "Done", HasShape ? Accent : Color.FromArgb(107, 101, 129), Color.FromArgb(28, 23, 55));
        }

        private void PaintAction(Graphics g, Rectangle r, string label, Color fill, Color ink)
        {
            using (GraphicsPath path = Rounded(r, Px(7)))
            using (Brush brush = new SolidBrush(fill)) g.FillPath(brush, path);
            TextRenderer.DrawText(g, label, actionFont, r, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { titleFont.Dispose(); infoFont.Dispose(); actionFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
