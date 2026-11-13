using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ScreenPin
{
    internal enum StudioGlyph { None, Rectangle, Square, Circle, Freeform, Check, Edit, Camera, Plus, Delete, Save, Folder, Keys }

    internal static class StudioArt
    {
        internal static readonly Color Ink = Color.FromArgb(32, 31, 59);
        internal static readonly Color Muted = Color.FromArgb(94, 91, 114);
        internal static readonly Color Violet = Color.FromArgb(103, 84, 215);
        internal static readonly Color Pale = Color.FromArgb(240, 237, 255);
        internal static readonly Color Border = Color.FromArgb(219, 217, 230);
        internal static readonly Color Canvas = Color.FromArgb(36, 33, 65);
        internal static readonly Color Paper = Color.FromArgb(250, 249, 253);

        internal static GraphicsPath Rounded(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(2 * radius, Math.Min(rect.Width, rect.Height));
            if (d < 1) { path.AddRectangle(rect); return path; }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right-d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right-d, rect.Bottom-d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom-d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void DrawGlyph(Graphics g, StudioGlyph glyph, RectangleF box, Color color)
        {
            GraphicsState old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            using (Pen p = new Pen(color, 1.8f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (glyph)
                {
                    case StudioGlyph.Check:
                        g.DrawLines(p,new PointF[]{new PointF(4,12),new PointF(9,17),new PointF(20,6)}); break;
                    case StudioGlyph.Rectangle: g.DrawRectangle(p, 2.5f, 5.5f, 19f, 13f); break;
                    case StudioGlyph.Square: g.DrawRectangle(p, 4.6f, 4.6f, 14.8f, 14.8f); break;
                    case StudioGlyph.Circle: g.DrawEllipse(p, 4, 4, 16, 16); break;
                    case StudioGlyph.Freeform:
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddBezier(3,14, 4,10, 8,13, 10,6);
                            path.AddBezier(10,6, 13,0, 18,4, 17,9);
                            path.AddBezier(17,9, 15,13, 21,10, 21,15);
                            path.AddBezier(21,15, 20,23, 13,17, 9,20);
                            path.AddBezier(9,20, 6,22, 1,19, 3,14);
                            g.DrawPath(p, path);
                        }
                        break;
                    case StudioGlyph.Edit:
                        g.DrawLines(p, new PointF[] { new PointF(3,9), new PointF(3,3), new PointF(9,3) });
                        g.DrawLines(p, new PointF[] { new PointF(15,3), new PointF(21,3), new PointF(21,9) });
                        g.DrawLines(p, new PointF[] { new PointF(3,15), new PointF(3,21), new PointF(9,21) });
                        g.DrawLines(p, new PointF[] { new PointF(15,21), new PointF(21,21), new PointF(21,15) });
                        g.DrawLine(p, 10,12,14,12); g.DrawLine(p,12,10,12,14); break;
                    case StudioGlyph.Camera:
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            path.AddPolygon(new PointF[] { new PointF(2,7), new PointF(7,7), new PointF(9,4),
                                new PointF(15,4), new PointF(17,7), new PointF(22,7), new PointF(22,20), new PointF(2,20) });
                            g.DrawPath(p,path);
                        }
                        g.DrawEllipse(p, 8.5f, 9.5f, 7, 7); break;
                    case StudioGlyph.Plus: g.DrawLine(p,12,5,12,19); g.DrawLine(p,5,12,19,12); break;
                    case StudioGlyph.Delete:
                        g.DrawLine(p,4,7,20,7); g.DrawLine(p,9,4,15,4);
                        g.DrawLines(p,new PointF[]{new PointF(6,7),new PointF(7.4f,20),new PointF(16.6f,20),new PointF(18,7)});
                        g.DrawLine(p,10,10,10.5f,17); g.DrawLine(p,14,10,13.5f,17); break;
                    case StudioGlyph.Save:
                        g.DrawPolygon(p,new PointF[]{new PointF(4,3),new PointF(16,3),new PointF(21,8),new PointF(21,21),new PointF(4,21)});
                        g.DrawLines(p,new PointF[]{new PointF(8,3),new PointF(8,9),new PointF(16,9),new PointF(16,4)});
                        g.DrawRectangle(p,8,14,9,7); break;
                    case StudioGlyph.Folder:
                        g.DrawPolygon(p,new PointF[]{new PointF(2,6),new PointF(9,6),new PointF(11,9),new PointF(21,9),new PointF(21,19),new PointF(2,19)}); break;
                    case StudioGlyph.Keys:
                        using (GraphicsPath keys=Rounded(new RectangleF(1,5,22,14),2)) g.DrawPath(p,keys);
                        for (int i=5;i<21;i+=4) g.DrawLine(p,i,9,i+.4f,9);
                        g.DrawLine(p,7,14,17,14); break;
                }
            }
            g.Restore(old);
        }
    }

    internal class StudioButton : Button
    {
        internal StudioGlyph Glyph;
        internal bool Primary, Selected, Subtle;
        private bool hovered, pressed;

        internal StudioButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            TabStop = true;
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Control surface = Parent;
            while (surface != null && surface.BackColor.A < 255) surface = surface.Parent;
            Color background = surface == null ? Color.White : surface.BackColor;
            g.Clear(background);
            float s = g.DpiX / 96f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool emphasized = Primary || Selected;
            Color bg = emphasized ? StudioArt.Violet : Subtle ? background : Color.White;
            Color edge = emphasized || Subtle ? bg : StudioArt.Border;
            Color fg = emphasized ? Color.White : StudioArt.Ink;
            if (hovered && Enabled) { bg = emphasized ? Color.FromArgb(86,66,194) : StudioArt.Pale; edge = emphasized ? bg : StudioArt.Violet; }
            if (pressed && Enabled) bg = emphasized ? Color.FromArgb(71,53,166) : Color.FromArgb(223,218,249);
            if (!Enabled) { fg = Color.FromArgb(145,142,157); bg = Color.FromArgb(247,246,249); edge = StudioArt.Border; }
            if (Width<3 || Height<3) return;
            RectangleF outer = new RectangleF(s,s,Width-2*s-1,Height-2*s-1);
            using (GraphicsPath path = StudioArt.Rounded(outer, 8*s))
            using (Brush fill = new SolidBrush(bg))
            using (Pen line = new Pen(edge, Selected ? 1.5f*s : s))
            {
                g.FillPath(fill,path);
                g.DrawPath(line,path);
            }
            bool hasText = Text.Length > 0;
            int textW = hasText ? TextRenderer.MeasureText(g, Text, Font, new Size(1000,1000),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width : 0;
            int iconSize = Glyph == StudioGlyph.None ? 0 : (int)((Primary ? 20 : 16)*s);
            int gap = iconSize > 0 && hasText ? (int)(6*s) : 0;
            int content = textW + iconSize + gap;
            if (hasText && content > Width - 7*s) { iconSize = gap = 0; content = textW; }
            int start = Math.Max(2,(Width-content)/2);
            if (iconSize > 0) StudioArt.DrawGlyph(g,Selected ? StudioGlyph.Check : Glyph,
                new RectangleF(start,(Height-iconSize)/2f,iconSize,iconSize),fg);
            if (hasText)
            {
                Rectangle textBounds = new Rectangle(start+iconSize+gap, 0, Math.Max(1, Width-start-iconSize-gap-2), Height);
                TextRenderer.DrawText(g,Text,Font,textBounds,fg,TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            if (Focused && ShowFocusCues)
            {
                RectangleF focus=outer; focus.Inflate(-3*s,-3*s);
                using (GraphicsPath p = StudioArt.Rounded(focus,5*s))
                using (Pen pen = new Pen(emphasized ? Color.White : StudioArt.Violet,s))
                { pen.DashStyle = DashStyle.Dot; g.DrawPath(pen,p); }
            }
        }
    }

    internal sealed class EntryFrame : Panel
    {
        private readonly Control edit;
        internal EntryFrame(Control value)
        {
            edit = value;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
            Margin = Padding.Empty;
            Dock = DockStyle.Fill;
            edit.Enter += delegate { Invalidate(); };
            edit.Leave += delegate { Invalidate(); };
            Controls.Add(edit);
            MouseDown += delegate { edit.Focus(); };
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (edit == null) return;
            int pad = Math.Max(5, Font.Height / 2);
            int h = edit.PreferredSize.Height;
            edit.SetBounds(pad, (Height-h)/2, Math.Max(1,Width-2*pad),h);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            float s=e.Graphics.DpiX/96f;
            if (Width < 4 || Height < 4) return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(GraphicsPath path = StudioArt.Rounded(new RectangleF(s,s,Width-2*s-1,Height-2*s-1),7*s))
            using(Brush fill=new SolidBrush(Color.White))
            using(Pen edge=new Pen(ContainsFocus ? StudioArt.Violet : StudioArt.Border,s))
            { e.Graphics.FillPath(fill,path); e.Graphics.DrawPath(edge,path); }
        }
    }

    internal sealed partial class MainForm
    {
        private readonly Dictionary<ShapeKind,StudioButton> shapeButtons = new Dictionary<ShapeKind,StudioButton>();
        private readonly List<Font> studioFonts = new List<Font>();
        private Font titleTypeface, sectionTypeface, bodyTypeface, labelTypeface, actionTypeface;
        private Label captureShapeHeading;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private Font StudioFont(string family, float size, FontStyle style)
        {
            Font f=new Font(family,size,style); studioFonts.Add(f); return f;
        }

        private static TableLayoutPanel Grid(float[] columns, float[] rows)
        {
            TableLayoutPanel t=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=Padding.Empty,
                ColumnCount=columns.Length,RowCount=rows.Length,BackColor=Color.Transparent};
            foreach(float w in columns) t.ColumnStyles.Add(new ColumnStyle(w<0?SizeType.Percent:SizeType.Absolute, Math.Abs(w)));
            foreach(float h in rows) t.RowStyles.Add(new RowStyle(h<0?SizeType.Percent:SizeType.Absolute, Math.Abs(h)));
            return t;
        }

        private Label StudioLabel(string text, Font f, Color color)
        {
            return new Label { Text=text, Font=f, ForeColor=color, Margin=Padding.Empty, Dock=DockStyle.Fill,
                TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true, UseMnemonic=false };
        }

        private StudioButton ActionButton(string name,string text,StudioGlyph glyph,EventHandler action)
        {
            StudioButton b=new StudioButton{Name=name,Text=text,Glyph=glyph,Margin=Padding.Empty,
                Dock=DockStyle.Fill,Font=actionTypeface,AccessibleName=text,BackColor=Color.White};
            b.Click+=action; return b;
        }

        private void BuildStudio()
        {
            ClientSize=new Size(806,496);
            MinimumSize=new Size(671,482);
            BackColor=Color.White;
            ForeColor=StudioArt.Ink;
            bodyTypeface=StudioFont("Segoe UI",10,FontStyle.Regular);
            titleTypeface=StudioFont("Segoe UI Semibold",22,FontStyle.Regular);
            sectionTypeface=StudioFont("Segoe UI Semibold",13,FontStyle.Regular);
            labelTypeface=StudioFont("Segoe UI",9,FontStyle.Regular);
            actionTypeface=StudioFont("Segoe UI Semibold",9.5f,FontStyle.Regular);
            Font=bodyTypeface;
            TableLayoutPanel root=Grid(new float[]{-1},new float[]{68,-1,68});
            root.BackColor=Color.White;
            Controls.Add(root);

            TableLayoutPanel header=Grid(new float[]{43,170,-1,153},new float[]{-1});
            header.Padding=new Padding(23,0,23,0);
            header.BackColor=Color.White;
            Panel logo=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty};
            logo.Paint+=delegate(object sender, PaintEventArgs e) {
                float size=Math.Min(logo.Width*.86f,logo.Height*.67f);
                using (Icon mark = new Icon(Icon,Math.Max(16,(int)size),Math.Max(16,(int)size)))
                    e.Graphics.DrawIcon(mark, new Rectangle(0,(int)((logo.Height-size)/2),(int)size,(int)size));
            };
            header.Controls.Add(logo,0,0);
            header.Controls.Add(StudioLabel("ScreenPin",titleTypeface,StudioArt.Ink),1,0);
            shortcut.Name="shortcutLabel";
            shortcut.Dock=DockStyle.Fill; shortcut.Font=labelTypeface; shortcut.ForeColor=StudioArt.Muted;
            shortcut.TextAlign=ContentAlignment.MiddleRight; shortcut.AutoEllipsis=false; shortcut.Margin=new Padding(0,0,10,0);
            header.Controls.Add(shortcut,2,0);
            StudioButton changeShortcut=ActionButton("changeShortcutButton","Change shortcut",StudioGlyph.Keys,ChangeShortcutClicked);
            changeShortcut.Margin=new Padding(0,16,0,16);
            header.Controls.Add(changeShortcut,3,0);
            root.Controls.Add(header,0,0);

            TableLayoutPanel workspace=Grid(new float[]{-62,-38},new float[]{-1});
            workspace.BackColor=Color.White;
            root.Controls.Add(workspace,0,1);
            TableLayoutPanel left=Grid(new float[]{-1},new float[]{35,10,-1,11,38,12,52});
            left.BackColor=Color.White; left.Padding=new Padding(23,10,19,16);
            workspace.Controls.Add(left,0,0);
            TableLayoutPanel areaHeader=Grid(new float[]{-1,145},new float[]{-1});
            captureShapeHeading=StudioLabel("Rectangle",sectionTypeface,StudioArt.Ink);
            captureShapeHeading.Name="captureShapeHeading";
            areaHeader.Controls.Add(captureShapeHeading,0,0);
            StudioButton pick=ActionButton("pickButton","Edit on screen",StudioGlyph.Edit,PickClicked);
            areaHeader.Controls.Add(pick,1,0); left.Controls.Add(areaHeader,0,0);
            map.Margin=Padding.Empty; left.Controls.Add(map,0,2);
            tip.SetToolTip(map,"Shape placement across your connected displays.");
            TableLayoutPanel tools=Grid(new float[]{-27,-24,-22,-27},new float[]{-1});
            ShapeKind[] modes={ShapeKind.Rectangle,ShapeKind.Square,ShapeKind.Circle,ShapeKind.Freeform};
            StudioGlyph[] images={StudioGlyph.Rectangle,StudioGlyph.Square,StudioGlyph.Circle,StudioGlyph.Freeform};
            for(int i=0;i<modes.Length;i++)
            {
                ShapeKind shape=modes[i];
                string text=shape.ToString();
                StudioButton b=ActionButton(text.ToLowerInvariant()+"ShapeButton",text,images[i],
                    delegate { SetShapeMode(shape); });
                b.AccessibleName=text+" shape"; b.Font=labelTypeface; b.Margin=new Padding(i==0?0:2,0,i==3?0:2,0);
                shapeButtons.Add(shape,b); tools.Controls.Add(b,i,0);
            }
            left.Controls.Add(tools,0,4);
            string[] names={"leftInput","topInput","widthInput","heightInput"};
            string[] labels={"Left","Top","Width","Height"};
            TableLayoutPanel coords=Grid(new float[]{-1,-1,-1,-1},new float[]{18,-1});
            for(int i=0;i<4;i++)
            {
                Label caption=StudioLabel(labels[i]+" (px)",labelTypeface,StudioArt.Muted);
                coords.Controls.Add(caption,i,0);
                NumericUpDown number=new NumericUpDown { Name=names[i],AccessibleName=labels[i]+" in pixels",
                    Font=bodyTypeface,BorderStyle=BorderStyle.None,BackColor=Color.White,ForeColor=StudioArt.Ink,
                    Minimum=i<2?Int32.MinValue:1, Maximum=Int32.MaxValue,TextAlign=HorizontalAlignment.Left };
                foreach (Control part in number.Controls) if (!(part is TextBoxBase)) part.Visible=false;
                number.ValueChanged+=CoordinatesEdited; numbers[i]=number;
                EntryFrame frame=new EntryFrame(number);
                frame.Margin=new Padding(0,1,i==3?0:6,0);
                coords.Controls.Add(frame,i,1);
            }
            left.Controls.Add(coords,0,6);

            TableLayoutPanel side=Grid(new float[]{-1},new float[]{36,8,18,34,10,18,34,7,34,-1,18,35});
            side.BackColor=StudioArt.Paper;
            side.Padding=new Padding(18,10,20,16);
            workspace.Controls.Add(side,1,0);
            TableLayoutPanel presetHeader=Grid(new float[]{-1,65},new float[]{-1});
            presetHeader.Controls.Add(StudioLabel("Presets",sectionTypeface,StudioArt.Ink),0,0);
            StudioButton add=ActionButton("newPresetButton","New",StudioGlyph.Plus,NewClicked);
            add.Subtle=true; presetHeader.Controls.Add(add,1,0);
            side.Controls.Add(presetHeader,0,0);
            side.Controls.Add(StudioLabel("Saved region",labelTypeface,StudioArt.Muted),0,2);
            TableLayoutPanel choice=Grid(new float[]{-1,34},new float[]{-1});
            presets.Name="presetPicker"; presets.AccessibleName="Saved regions"; presets.Font=bodyTypeface;
            presets.DropDownStyle=ComboBoxStyle.DropDownList; presets.FlatStyle=FlatStyle.Flat;
            presets.BackColor=Color.White; presets.ForeColor=StudioArt.Ink;
            presets.SelectedIndexChanged+=PresetChanged;
            choice.Controls.Add(new EntryFrame(presets){Margin=new Padding(0,0,4,0)},0,0);
            deleteButton=ActionButton("deletePresetButton","",StudioGlyph.Delete,DeleteClicked);
            deleteButton.AccessibleName="Delete preset"; tip.SetToolTip(deleteButton,"Delete preset");
            choice.Controls.Add(deleteButton,1,0); side.Controls.Add(choice,0,3);
            side.Controls.Add(StudioLabel("Region name",labelTypeface,StudioArt.Muted),0,5);
            nameBox.Name="nameInput"; nameBox.AccessibleName="Region name"; nameBox.Font=bodyTypeface;
            nameBox.MaxLength=80; nameBox.BorderStyle=BorderStyle.None; nameBox.ForeColor=StudioArt.Ink;
            nameBox.BackColor=Color.White; side.Controls.Add(new EntryFrame(nameBox),0,6);
            StudioButton save=ActionButton("savePresetButton","Save preset",StudioGlyph.Save,delegate{SaveDraft(false);});
            side.Controls.Add(save,0,8);
            side.Controls.Add(StudioLabel("Output folder",labelTypeface,StudioArt.Muted),0,10);
            TableLayoutPanel dest=Grid(new float[]{-1,68},new float[]{-1});
            folder.Name="outputFolderLink"; folder.AccessibleName="Open saved screenshots"; folder.Dock=DockStyle.Fill;
            folder.TextAlign=ContentAlignment.MiddleLeft; folder.Font=labelTypeface;
            folder.ForeColor=StudioArt.Violet; folder.LinkColor=StudioArt.Violet; folder.ActiveLinkColor=StudioArt.Ink;
            folder.LinkBehavior=LinkBehavior.HoverUnderline; folder.AutoEllipsis=true; folder.Margin=Padding.Empty;
            folder.LinkClicked+=OpenFolder; dest.Controls.Add(folder,0,0);
            StudioButton change=ActionButton("changeFolderButton","Change",StudioGlyph.None,ChooseFolder);
            dest.Controls.Add(change,1,0); side.Controls.Add(dest,0,11);

            TableLayoutPanel footer=Grid(new float[]{-1,165},new float[]{-1});
            footer.BackColor=Color.White; footer.Padding=new Padding(24,10,23,10);
            footer.Paint+=delegate(object sender,PaintEventArgs e){
                using(Pen line=new Pen(StudioArt.Border)) e.Graphics.DrawLine(line,0,0,footer.Width,0); };
            status.Name="statusLabel"; status.Dock=DockStyle.Fill; status.ForeColor=StudioArt.Muted;
            status.AutoEllipsis=true; status.TextAlign=ContentAlignment.MiddleLeft;
            status.Margin=Padding.Empty; status.Font=bodyTypeface; footer.Controls.Add(status,0,0);
            StudioButton capture=ActionButton("captureButton","Capture PNG",StudioGlyph.Camera,CaptureClicked);
            capture.Primary=true; footer.Controls.Add(capture,1,0); root.Controls.Add(footer,0,2);
            HandleCreated+=delegate {
                if (Environment.OSVersion.Version.Build<22000) return;
                try {
                    int white=0xffffff, border=0xe4dfdf, rounded=2;
                    DwmSetWindowAttribute(Handle,35,ref white,4);
                    DwmSetWindowAttribute(Handle,34,ref border,4);
                    DwmSetWindowAttribute(Handle,33,ref rounded,4);
                } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            };
        }

        private void UpdateShapeButtons(ShapeKind shape)
        {
            captureShapeHeading.Text=shape==ShapeKind.Square ? "Square · 1:1 locked" : shape.ToString();
            foreach(KeyValuePair<ShapeKind,StudioButton> item in shapeButtons)
            {
                item.Value.Selected = item.Key==shape;
                item.Value.AccessibleDescription=item.Value.Selected ? "Selected" : "Choose this capture shape";
                item.Value.Invalidate();
            }
        }

        private void DisposeStudio()
        {
            foreach(Font f in studioFonts) f.Dispose();
            studioFonts.Clear();
        }
    }
}
