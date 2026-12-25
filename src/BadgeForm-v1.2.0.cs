using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeepSeekBadge
{
    public class BadgeForm : Form
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        bool hover; private double ratio=Double.NaN; public double RemainingRatio {get{return ratio;} set{ratio=Math.Max(0,Math.Min(1,value));if(IsHandleCreated)PresentLayer();}}

        public BadgeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(40, 40);
            BackColor=Color.FromArgb(28,28,28);
            
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            MouseEnter += (s, e) => { hover = true; if(IsHandleCreated)PresentLayer(); };
            MouseLeave += (s, e) => { hover = false; if(IsHandleCreated)PresentLayer(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00080000;
                return cp;
            }
        }

        
        private static readonly Bitmap OfficialWhale=LoadOfficialWhale(); private static Bitmap LoadOfficialWhale(){using(var s=typeof(BadgeForm).Assembly.GetManifestResourceStream("DeepSeekOfficialWhale.png"))using(var b=new Bitmap(s))return new Bitmap(b);} private string provider="none";private int pulse;public void SetProvider(string id){provider=id;PresentLayer();}public void SetActivePulse(int phase){if(pulse==phase)return;pulse=phase;PresentLayer();}private Bitmap tailFrame; public void SetTail(Bitmap frame){if(Object.ReferenceEquals(tailFrame,frame))return;tailFrame=frame;if(Visible&&IsHandleCreated)PresentLayer();} private bool drawingLayer;
        public Bitmap RenderBitmap(){
            int w=Math.Max(1,ClientSize.Width),h=Math.Max(1,ClientSize.Height);
            var b=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.Transparent);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                using(var hit=new SolidBrush(Color.FromArgb(1,0,0,0)))g.FillEllipse(hit,1,1,w-2,h-2); if(hover)using(var bg=new SolidBrush(Color.FromArgb(255,49,49,49)))g.FillEllipse(bg,1,1,w-2,h-2); float innerW=w*32f/44f, innerH=h*32f/44f; g.TranslateTransform((w-innerW)/2f,(h-innerH)/2f); g.ScaleTransform(innerW/40f,innerH/40f);
                
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                if(provider!="deepseek"){using(var pen=new Pen(Color.FromArgb(210,166,166,166),2.5f))g.DrawEllipse(pen,5,5,30,30);using(var font=new Font("Microsoft YaHei UI",17,FontStyle.Bold,GraphicsUnit.Pixel))using(var brush=new SolidBrush(Color.FromArgb(220,185,185,185)))using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})g.DrawString(provider=="bailian"?"百":"Q",font,brush,new RectangleF(3,3,34,34),format);if(pulse>0)using(var brush=new SolidBrush(Color.FromArgb(230,130,170,245)))g.FillEllipse(brush,30,2,3+pulse,3+pulse);}else if(tailFrame!=null)g.DrawImage(tailFrame,new RectangleF(1.5f,1.5f,37f,37f));else g.DrawImage(OfficialWhale,new RectangleF(1.5f,6.4f,37f,27.2f));
            }
            return b;
        }
        private void PresentLayer(){
            if(drawingLayer||!IsHandleCreated||IsDisposed)return;
            drawingLayer=true;
            try{using(var b=RenderBitmap()){Rectangle pos=WindowBounds(this);if(!AlphaLayer.Present(Handle,b,pos.Left,pos.Top))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}}
            finally{drawingLayer=false;}
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);PresentLayer();}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(IsHandleCreated)PresentLayer();}
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e){PresentLayer();}

[DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
        [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref POINT p);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        public static Point CursorPoint(){POINT p;return GetCursorPos(out p)?new Point(p.X,p.Y):Cursor.Position;}
        public static Rectangle WindowBounds(Form f){RECT r;return GetWindowRect(f.Handle,out r)?new Rectangle(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top):f.Bounds;}
        public static Rectangle ContentBounds(out uint pid){
          pid=0;IntPtr h=GetForegroundWindow();if(h==IntPtr.Zero||IsIconic(h))return Rectangle.Empty;
          GetWindowThreadProcessId(h,out pid);RECT r;POINT p=new POINT();
          if(!GetClientRect(h,out r)||!ClientToScreen(h,ref p))return Rectangle.Empty;
          return new Rectangle(p.X,p.Y,r.Right-r.Left,r.Bottom-r.Top);
        }
        public static Point ClampToContent(Rectangle content, int x,int y,int size,int top){
          return new Point(Math.Max(content.Left+3,Math.Min(content.Right-size-3,x)),Math.Max(content.Top+top,Math.Min(content.Bottom-size-3,y)));
        }

public static Rectangle ForegroundClient(out uint pid)
        {
            pid = 0;
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || IsIconic(h)) return Rectangle.Empty;
            GetWindowThreadProcessId(h, out pid);
            RECT r;
            if (!GetWindowRect(h, out r)) return Rectangle.Empty;
            return new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        public static void PlaceNoActivate(Form f, int x, int y)
        {
            SetWindowPos(f.Handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }
}
namespace DeepSeekBadge {

public sealed class HintForm : Form
{
    private string _a = "", _b = "";
    private int _dpi = 96;
    private const int BasePad = 12, BaseRadius = 11, BaseGap = 4;

    public HintForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        BackColor = Color.FromArgb(43, 43, 43); ForeColor=Color.WhiteSmoke; Font=new Font("Microsoft YaHei UI", 11f);
        SizeChanged += (s, e) => UpdateRegion();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    public void SetDpi(int dpi) { dpi=dpi<=0?96:dpi; if(_dpi==dpi)return; _dpi=dpi; var old=Font; Font=new Font("Microsoft YaHei UI", 14.6667f * _dpi / 96f, FontStyle.Regular, GraphicsUnit.Pixel); if(old!=null)old.Dispose(); Relayout(); }
    public void SetLines(string a, string b) { _a = a ?? ""; _b = b ?? ""; Relayout(); }

    private int Scale(int v) { return (int)Math.Round(v * (_dpi / 96.0)); }

    private void Relayout()
    {
        using (var g = CreateGraphics())
        {
            var font = Font;
            var szA = TextRenderer.MeasureText(g, _a, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            var szB = TextRenderer.MeasureText(g, _b, font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            int pad = Scale(BasePad), gap = Scale(BaseGap);
            int w = Math.Max(szA.Width, szB.Width) + pad * 2;
            int h = szA.Height + szB.Height + gap + pad * 2;
            ClientSize = new Size(w, h);
        }
        UpdateRegion();
        Invalidate();
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        int r = Scale(BaseRadius);
        using (var path = RoundedRect(new Rectangle(0, 0, Width, Height), r))
        {
            var old = Region;
            Region = new Region(path);
            if (old != null) old.Dispose();
        }
    }

    private static GraphicsPath RoundedRect(Rectangle b, int r)
    {
        var p = new GraphicsPath();
        if (r <= 0) { p.AddRectangle(b); return p; }
        int d = r * 2;
        p.AddArc(b.X, b.Y, d, d, 180, 90);
        p.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
        p.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var br = new SolidBrush(BackColor))
            g.FillRectangle(br, ClientRectangle);

        int pad = Scale(BasePad), gap = Scale(BaseGap);
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left;
        var szA = TextRenderer.MeasureText(g, _a, Font, new Size(int.MaxValue, int.MaxValue), flags);
        var szB = TextRenderer.MeasureText(g, _b, Font, new Size(int.MaxValue, int.MaxValue), flags);
        int y = pad;
        TextRenderer.DrawText(g, _a, Font, new Point(Math.Max(pad,(Width-szA.Width)/2), y), ForeColor, flags);
        y += szA.Height + gap;
        TextRenderer.DrawText(g, _b, Font, new Point(Math.Max(pad,(Width-szB.Width)/2), y), ForeColor, flags);
    }
}
public sealed class DarkMenuColors : ProfessionalColorTable {
 public override Color ToolStripDropDownBackground { get { return Color.FromArgb(43,43,43); } }
 public override Color MenuItemSelected { get { return Color.FromArgb(63,63,63); } }
 public override Color MenuItemBorder { get { return Color.FromArgb(63,63,63); } }
 public override Color MenuBorder { get { return Color.FromArgb(70,70,70); } }
 public override Color ImageMarginGradientBegin { get { return Color.FromArgb(43,43,43); } }
 public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(43,43,43); } }
 public override Color ImageMarginGradientEnd { get { return Color.FromArgb(43,43,43); } }
 public override Color SeparatorDark { get { return Color.FromArgb(70,70,70); } }
 public override Color SeparatorLight { get { return Color.FromArgb(43,43,43); } }
}
public sealed class ToggleCheckBox : CheckBox {
 private bool hover;
 public ToggleCheckBox(){
  SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
  AutoSize=false;Cursor=Cursors.Hand;BackColor=Color.FromArgb(43,43,43);ForeColor=Color.WhiteSmoke;
  MouseEnter+=(s,e)=>{hover=true;Invalidate();};MouseLeave+=(s,e)=>{hover=false;Invalidate();};
  CheckedChanged+=(s,e)=>Invalidate();GotFocus+=(s,e)=>Invalidate();LostFocus+=(s,e)=>Invalidate();
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
  float scale=Math.Max(.8f,Math.Min(2f,Height/26f));float w=37*scale,h=19*scale,x=Width-w-3,y=(Height-h)/2;float d=h-4*scale;
  var track=new RectangleF(x,y,w,h);using(var p=new GraphicsPath()){p.AddArc(x,y,h,h,90,180);p.AddArc(x+w-h,y,h,h,270,180);p.CloseFigure();using(var b=new SolidBrush(Checked?Color.FromArgb(108,135,234):(hover?Color.FromArgb(90,90,90):Color.FromArgb(69,69,69))))g.FillPath(b,p);}
  float tx=Checked?x+w-d-2*scale:x+2*scale;
  using(var b=new SolidBrush(Checked?Color.WhiteSmoke:Color.FromArgb(189,189,189)))g.FillEllipse(b,tx,y+2*scale,d,d);
  TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,Math.Max(1,(int)x-8),Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
  if(Focused&&ShowFocusCues){using(var pen=new Pen(Color.FromArgb(126,136,167))){pen.DashStyle=DashStyle.Dot;g.DrawRectangle(pen,0,0,Width-1,Height-1);}}
 }
}
public sealed class TaskStageBar : Control {
 private int total=0,done=0;
 public int Maximum{get{return total;}set{total=Math.Max(0,value);Invalidate();}}
 public int Value{get{return done;}set{done=Math.Max(0,Math.Min(total,value));Invalidate();}}
 public TaskStageBar(){DoubleBuffered=true;BackColor=Color.FromArgb(32,32,32);}
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);if(total<=0)return;
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  float w=Math.Max(1,Width-18),h=7,x=9,y=(Height-h)/2f,r=h/2f;
  using(var b=new SolidBrush(Color.FromArgb(65,65,65)))g.FillRectangle(b,x,y,w,h);
  using(var b=new SolidBrush(Color.FromArgb(125,153,252)))g.FillRectangle(b,x,y,w*done/total,h);
 }
}
public static class PopupStyle {
 public static void RoundControl(Control c,int radius){
  if(c.Width<2||c.Height<2)return;int d=Math.Max(2,Math.Min(radius*2,Math.Min(c.Width,c.Height)));
  using(var p=new GraphicsPath()){p.AddArc(0,0,d,d,180,90);p.AddArc(c.Width-d-1,0,d,d,270,90);p.AddArc(c.Width-d-1,c.Height-d-1,d,d,0,90);p.AddArc(0,c.Height-d-1,d,d,90,90);p.CloseFigure();var old=c.Region;c.Region=new Region(p);if(old!=null)old.Dispose();}
 }
 [StructLayout(LayoutKind.Sequential)] struct RectTwips {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)] struct CharRange {public int Min,Max;}
 [StructLayout(LayoutKind.Sequential)] struct FormatRange {public IntPtr Hdc,HdcTarget;public RectTwips Rc,RcPage;public CharRange Chrg;}
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
 public static Bitmap RenderRichPreview(RichTextBox box,int width,int height){
  var b=new Bitmap(width,height);
  using(var g=Graphics.FromImage(b)){
   g.Clear(box.BackColor);IntPtr hdc=g.GetHdc();IntPtr p=IntPtr.Zero;
   try{var r=new FormatRange();r.Hdc=hdc;r.HdcTarget=hdc;r.Rc=new RectTwips{Left=0,Top=0,Right=width*15,Bottom=height*15};r.RcPage=r.Rc;r.Chrg=new CharRange{Min=0,Max=-1};p=Marshal.AllocCoTaskMem(Marshal.SizeOf(r));Marshal.StructureToPtr(r,p,false);SendMessage(box.Handle,0x0439,new IntPtr(1),p);SendMessage(box.Handle,0x0439,IntPtr.Zero,IntPtr.Zero);}
   finally{if(p!=IntPtr.Zero)Marshal.FreeCoTaskMem(p);g.ReleaseHdc(hdc);}
  }return b;
 }
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 public static void DarkTitle(Form f){try{int on=1;if(DwmSetWindowAttribute(f.Handle,20,ref on,4)!=0)DwmSetWindowAttribute(f.Handle,19,ref on,4);}catch{}}
 public static void Round(Form f,int radius){
  int d=Math.Max(2,Math.Min(radius*2,Math.Min(f.Width,f.Height)));
  using(var p=new GraphicsPath()){
   p.AddArc(0,0,d,d,180,90);p.AddArc(f.Width-d-1,0,d,d,270,90);
   p.AddArc(f.Width-d-1,f.Height-d-1,d,d,0,90);p.AddArc(0,f.Height-d-1,d,d,90,90);p.CloseFigure();
   var old=f.Region;f.Region=new Region(p);if(old!=null)old.Dispose();
  }
 }
}
}