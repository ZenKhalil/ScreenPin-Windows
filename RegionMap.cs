using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenPin
{
    internal sealed class RegionMap : Control
    {
        private CapturePreset draft;
        private readonly Font captionFont = new Font("Segoe UI Semibold", 9);
        private readonly Font smallFont = new Font("Segoe UI", 8);

        internal CapturePreset Draft
        {
            set { draft = value; Invalidate(); }
        }

        internal RegionMap()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            TabStop = false;
            AccessibleName = "Display layout and selected capture shape";
            AccessibleRole = AccessibleRole.Graphic;
            BackColor = Color.White;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g=e.Graphics;
            float s=g.DpiX/96f;
            if (Width<32*s || Height<32*s) return;
            g.Clear(BackColor);
            RectangleF canvas=new RectangleF(.5f,.5f,Width-1f,Height-1f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(GraphicsPath curve=StudioArt.Rounded(canvas,12*s))
            using(Brush dark=new SolidBrush(StudioArt.Canvas))
            {
                g.FillPath(dark,curve);
                g.SetClip(curve);
            }
            using (Brush dots=new SolidBrush(Color.FromArgb(67,62,99)))
            {
                for(float y=7*s; y<Height; y+=12*s)
                    for(float x=7*s; x<Width; x+=12*s) g.FillRectangle(dots,x,y,1.15f*s,1.15f*s);
            }

            Screen[] displays=Screen.AllScreens;
            Rectangle desktop=SystemInformation.VirtualScreen;
            const TextFormatFlags align=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            int inset=(int)(15*s), capHeight=(int)(23*s);
            Rectangle caption=new Rectangle(inset,(int)(7*s),Width-2*inset,capHeight);
            TextRenderer.DrawText(g,"Display layout",captionFont,caption,Color.FromArgb(231,227,251),align);
            TextRenderer.DrawText(g,displays.Length == 1 ? "1 display" : displays.Length+" displays",
                smallFont,caption,Color.FromArgb(191,185,213),align|TextFormatFlags.Right);
            if (desktop.Width<=0 || desktop.Height<=0) return;
            float availW=Width-56*s, availH=Height-51*s;
            if (availW < 4 || availH < 4) return;
            float scale=Math.Min(availW/desktop.Width,availH/desktop.Height);
            float dx=(Width-scale*desktop.Width)/2f - desktop.Left*scale;
            float dy=32*s+(availH-scale*desktop.Height)/2f - desktop.Top*scale;
            using(Brush screenFill=new SolidBrush(Color.FromArgb(58,54,88)))
            using(Pen edge=new Pen(Color.FromArgb(149,140,185),s))
            {
                int i=0;
                foreach(Screen monitor in displays)
                {
                    i++;
                    Rectangle b=monitor.Bounds;
                    RectangleF scaled=new RectangleF(dx+b.Left*scale,dy+b.Top*scale,b.Width*scale,b.Height*scale);
                    g.FillRectangle(screenFill,scaled);
                    g.DrawRectangle(edge,scaled.X,scaled.Y,scaled.Width,scaled.Height);
                    if(displays.Length>1 && scaled.Width>35*s && scaled.Height>23*s)
                    {
                        Rectangle label=Rectangle.Round(scaled);
                        label.Inflate(-(int)(5*s),-(int)(2*s));
                        TextRenderer.DrawText(g,i.ToString(),smallFont,label,Color.FromArgb(178,170,202),
                            TextFormatFlags.NoPadding|TextFormatFlags.Left|TextFormatFlags.Bottom);
                    }
                }
            }
            if (draft == null) return;
            Rectangle bnd=draft.Bounds;
            double right=(double)bnd.X+bnd.Width, bottom=(double)bnd.Y+bnd.Height;
            if(bnd.Width<=0 || bnd.Height<=0 || right<=desktop.Left || bottom<=desktop.Top ||
                bnd.Left>=desktop.Right || bnd.Top>=desktop.Bottom) return;
            RectangleF region=new RectangleF(dx+bnd.X*scale,dy+bnd.Y*scale,bnd.Width*scale,bnd.Height*scale);
            // Draft fields permit values outside the real displays while the user is typing.
            if(region.Width>Width*1000f || region.Height>Height*1000f) return;
            using(GraphicsPath shape=ShapeGeometry.Path(draft.Shape,region,draft.Outline))
            {
                if(shape.PointCount==0) return;
                using(Brush fill=new SolidBrush(Color.FromArgb(135,161,143,251)))
                using(Pen outline=new Pen(Color.FromArgb(222,214,255),1.6f*s))
                {
                    g.FillPath(fill,shape); g.DrawPath(outline,shape);
                }
                if(region.Width>=12*s && region.Height>=12*s)
                {
                    using(Brush ink=new SolidBrush(Color.FromArgb(235,232,255)))
                    using(Pen rim=new Pen(StudioArt.Canvas,s))
                    {
                        foreach(PointF point in new PointF[]{new PointF(region.Left,region.Top),new PointF(region.Right,region.Top),
                            new PointF(region.Left,region.Bottom),new PointF(region.Right,region.Bottom)})
                        {
                            RectangleF grip=new RectangleF(point.X-2.1f*s,point.Y-2.1f*s,4.2f*s,4.2f*s);
                            g.FillRectangle(ink,grip); g.DrawRectangle(rim,grip.X,grip.Y,grip.Width,grip.Height);
                        }
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) { captionFont.Dispose(); smallFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
