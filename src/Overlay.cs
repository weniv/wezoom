// 확대(Ctrl+1)와 그리기(Ctrl+2) 화면. 모니터 한 대를 덮는 불투명 창 하나가 두 일을 함께 한다.
//
// 확대: 얼린 화면을 커서 고정 비례 확대로 보여 준다(Core.cs 맨 위 설명). 휠·↑↓로 배율, 왼쪽 클릭으로 그리기, Esc·오른쪽 클릭으로 끝.
// 그리기: 지금 보이는 화면을 바탕으로 얼리고 그 위에 그린다.
//   펜 드래그 · Shift 직선 · Ctrl 네모 · Tab 동그라미 · Ctrl+Shift 화살표
//   R G B O Y P 색 · Shift+색 형광펜 · Ctrl+휠/Ctrl+↑↓ 굵기 · E 모두 지우기 · W 흰 판 · K 검은 판
//   Ctrl+Z 되돌리기 · Space 커서를 가운데로 · T 글자(Shift+T 오른쪽 맞춤) · F 글꼴 바꾸기 · Ctrl+C 복사 · Ctrl+S 저장
// 글자: 한글 입력기(IME)를 직접 받아 조합 중인 글자도 제자리에 그린다. 휠·↑↓ 크기, Tab 글꼴, Enter 줄 바꿈, Esc 끝.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WeZoom
{
    public static class Ink
    {
        public static readonly Color[] Colors =
        {
            Color.FromArgb(235, 36, 36),    // R 빨강
            Color.FromArgb(0, 168, 72),     // G 초록
            Color.FromArgb(32, 104, 240),   // B 파랑
            Color.FromArgb(255, 136, 0),    // O 주황
            Color.FromArgb(255, 212, 0),    // Y 노랑
            Color.FromArgb(236, 72, 160),   // P 분홍
        };
        public static readonly string[] Names = { "빨강", "초록", "파랑", "주황", "노랑", "분홍" };
        public static readonly Keys[] KeyOf = { Keys.R, Keys.G, Keys.B, Keys.O, Keys.Y, Keys.P };
        public const int HighlightAlpha = 112;

        public static bool IsLight(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 170; }
    }

    public enum Tool { Pen, Line, Rect, Ellipse, Arrow, Text }

    public class Shape
    {
        public Tool Tool;
        public Color Color;
        public float Width;
        public bool Highlight;
        public List<PointF> Pts = new List<PointF>();
        // 글자
        public string Text = "";
        public FontEntry Font;
        public float FontPx;
        public bool Bold, Outline, Right;
        public PointF Anchor;

        public Shape CloneText()
        {
            Shape s = (Shape)MemberwiseClone();
            s.Pts = new List<PointF>();
            return s;
        }
    }

    // 글자 한 덩어리의 배치(줄마다 위치·폭, 조합 중인 글자, 커서)
    public class TextLayout
    {
        public string[] Lines;
        public PointF[] Origins;
        public float[] Widths;
        public float LineH, Px;
        public FontStyle Style;
        public RectangleF Bounds;
        public PointF Caret;          // 커서 윗점
        public RectangleF CompRect;   // 조합 중인 글자 자리(밑줄)
    }

    public static class Painter
    {
        static readonly Graphics meas = Graphics.FromImage(new Bitmap(1, 1));
        static StringFormat fmt;

        static StringFormat Fmt
        {
            get
            {
                if (fmt == null)
                {
                    fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
                    fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                }
                return fmt;
            }
        }

        public static Color StrokeColor(Shape s) { return s.Highlight ? Color.FromArgb(Ink.HighlightAlpha, s.Color) : s.Color; }

        static Pen MakePen(Shape s)
        {
            Pen p = new Pen(StrokeColor(s), s.Width);
            p.StartCap = p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        public static void Draw(Graphics g, Shape s) { Draw(g, s, null, false); }

        public static void Draw(Graphics g, Shape s, string comp, bool caret)
        {
            if (s.Tool == Tool.Text) { DrawText(g, s, comp, caret); return; }
            if (s.Pts.Count == 0) return;
            PointF a = s.Pts[0], b = s.Pts[s.Pts.Count - 1];
            using (Pen pen = MakePen(s))
            {
                switch (s.Tool)
                {
                    case Tool.Pen:
                        if (s.Pts.Count == 1 || (s.Pts.Count == 2 && a == b))
                        {
                            using (SolidBrush br = new SolidBrush(StrokeColor(s)))
                                g.FillEllipse(br, a.X - s.Width / 2, a.Y - s.Width / 2, s.Width, s.Width);
                        }
                        else
                        {
                            using (GraphicsPath path = new GraphicsPath())
                            {
                                path.AddLines(s.Pts.ToArray());
                                g.DrawPath(pen, path);
                            }
                        }
                        break;
                    case Tool.Line:
                        g.DrawLine(pen, a, b);
                        break;
                    case Tool.Rect:
                        g.DrawRectangle(pen, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
                        break;
                    case Tool.Ellipse:
                        g.DrawEllipse(pen, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
                        break;
                    case Tool.Arrow:
                        DrawArrow(g, s, pen, a, b);
                        break;
                }
            }
        }

        static float HeadLen(Shape s) { return Math.Max(s.Width * 3.2f, 16f); }

        static void DrawArrow(Graphics g, Shape s, Pen pen, PointF a, PointF b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;
            double ux = dx / len, uy = dy / len;
            float head = (float)Math.Min(HeadLen(s), len * 0.6);
            float half = head * 0.55f;
            PointF baseP = new PointF((float)(b.X - ux * head), (float)(b.Y - uy * head));
            PointF l = new PointF((float)(baseP.X - uy * half), (float)(baseP.Y + ux * half));
            PointF r = new PointF((float)(baseP.X + uy * half), (float)(baseP.Y - ux * half));
            // 선은 머리 안쪽까지만(형광펜일 때 겹쳐 진해지지 않게)
            PointF lineEnd = new PointF((float)(b.X - ux * head * 0.7), (float)(b.Y - uy * head * 0.7));
            g.DrawLine(pen, a, lineEnd);
            using (SolidBrush br = new SolidBrush(StrokeColor(s)))
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(new PointF[] { b, l, r });
                g.FillPath(br, p);
                if (!s.Highlight)
                    using (Pen edge = new Pen(StrokeColor(s), Math.Max(1f, s.Width * 0.4f)) { LineJoin = LineJoin.Round })
                        g.DrawPath(edge, p);
            }
        }

        public static RectangleF Bounds(Shape s) { return Bounds(s, null); }

        public static RectangleF Bounds(Shape s, string comp)
        {
            if (s.Tool == Tool.Text) return Layout(s, comp).Bounds;
            if (s.Pts.Count == 0) return RectangleF.Empty;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (PointF p in s.Pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            float pad = s.Width + 3 + (s.Tool == Tool.Arrow ? HeadLen(s) : 0);
            return RectangleF.FromLTRB(minX - pad, minY - pad, maxX + pad, maxY + pad);
        }

        public static float LineHeight(FontEntry f, FontStyle st, float px)
        {
            FontFamily fam = f.Family;
            return px * fam.GetLineSpacing(st) / fam.GetEmHeight(st);
        }

        public static TextLayout Layout(Shape s, string comp)
        {
            TextLayout L = new TextLayout();
            FontFamily fam = s.Font.Family;
            L.Style = Fonts.Style(fam, s.Bold);
            L.Px = s.FontPx;
            L.LineH = LineHeight(s.Font, L.Style, s.FontPx);
            string all = s.Text + (comp ?? "");
            L.Lines = all.Split('\n');
            int n = L.Lines.Length;
            L.Origins = new PointF[n];
            L.Widths = new float[n];
            float pad = s.Outline ? OutlineWidth(s.FontPx) : 0;
            using (Font font = new Font(fam, s.FontPx, L.Style, GraphicsUnit.Pixel))
            {
                float minX = s.Anchor.X, maxX = s.Anchor.X;
                for (int i = 0; i < n; i++)
                {
                    float w = L.Lines[i].Length == 0 ? 0 : meas.MeasureString(L.Lines[i], font, PointF.Empty, Fmt).Width;
                    L.Widths[i] = w;
                    float x = s.Right ? s.Anchor.X - w : s.Anchor.X;
                    L.Origins[i] = new PointF(x, s.Anchor.Y + i * L.LineH);
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x + w);
                }
                PointF last = L.Origins[n - 1];
                string lastLine = L.Lines[n - 1];
                L.Caret = new PointF(s.Right ? s.Anchor.X : last.X + L.Widths[n - 1], last.Y);
                if (!string.IsNullOrEmpty(comp) && comp.IndexOf('\n') < 0 && lastLine.Length >= comp.Length)
                {
                    string before = lastLine.Substring(0, lastLine.Length - comp.Length);
                    float bw = before.Length == 0 ? 0 : meas.MeasureString(before, font, PointF.Empty, Fmt).Width;
                    L.CompRect = new RectangleF(last.X + bw, last.Y, L.Widths[n - 1] - bw, L.LineH);
                }
                float caretW = Math.Max(2, s.FontPx / 16f);
                L.Bounds = RectangleF.FromLTRB(minX - pad - caretW - 4, s.Anchor.Y - pad - 4,
                                               maxX + pad + caretW + 4, s.Anchor.Y + n * L.LineH + pad + 4);
            }
            return L;
        }

        static float OutlineWidth(float px) { return Math.Max(1.5f, px * 0.055f); }

        public static void DrawText(Graphics g, Shape s, string comp, bool caret)
        {
            TextLayout L = Layout(s, comp);
            FontFamily fam = s.Font.Family;
            using (GraphicsPath path = new GraphicsPath())
            {
                for (int i = 0; i < L.Lines.Length; i++)
                    if (L.Lines[i].Length > 0)
                        path.AddString(L.Lines[i], fam, (int)L.Style, L.Px, L.Origins[i], Fmt);
                if (s.Outline)
                {
                    Color oc = Ink.IsLight(s.Color) ? Color.FromArgb(40, 40, 44) : Color.White;
                    using (Pen op = new Pen(oc, OutlineWidth(s.FontPx) * 2) { LineJoin = LineJoin.Round })
                        g.DrawPath(op, path);
                }
                using (SolidBrush br = new SolidBrush(s.Color)) g.FillPath(br, path);
            }
            if (!L.CompRect.IsEmpty)
            {
                float th = Math.Max(2, s.FontPx / 18f);
                using (SolidBrush br = new SolidBrush(s.Color))
                    g.FillRectangle(br, L.CompRect.X, L.CompRect.Y + L.LineH * 0.94f, L.CompRect.Width, th);
            }
            if (caret)
            {
                float cw = Math.Max(2, s.FontPx / 16f);
                RectangleF cr = new RectangleF(L.Caret.X - cw / 2, L.Caret.Y + L.LineH * 0.08f, cw, L.LineH * 0.86f);
                Color edge = Ink.IsLight(s.Color) ? Color.FromArgb(40, 40, 44) : Color.White;
                using (SolidBrush eb = new SolidBrush(edge)) g.FillRectangle(eb, RectangleF.Inflate(cr, 1.5f, 1.5f));
                using (SolidBrush br = new SolidBrush(s.Color)) g.FillRectangle(br, cr);
            }
        }
    }

    public class Overlay : Form
    {
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);

        public enum Kind { Zoom, Draw }

        readonly Controller ctl;
        readonly Settings st;
        public readonly Rectangle Mon;
        readonly int W, H;
        readonly float dpi;
        Dib snap, back, frozen, canvas;
        Kind mode;
        bool fromZoom;            // 확대에서 그리기로 왔다 → 그리기를 끝내면 확대로 돌아간다
        public bool FromLive;     // 라이브 확대 위에서 그리기를 시작했다
        double zoom = 1, zoomFrom = 1, zoomTo = 1, animMs;
        readonly Stopwatch anim = new Stopwatch();
        readonly Timer animTimer, caretTimer, toastTimer;
        bool closeAfterAnim, closing, inDialog, timerRes, rightDown;
        int board;                // 0 화면, 1 흰 판, 2 검은 판
        List<Shape> shapes = new List<Shape>();
        readonly Stack<List<Shape>> undo = new Stack<List<Shape>>();
        Shape cur;
        Color penColor;
        float penWidth;
        bool highlight;
        // 글자
        Shape text;
        string comp = "";
        bool caretOn = true;
        float textPx;
        FontEntry font;
        Rectangle textRect;
        bool textPlaced;          // 글자 자리를 클릭으로 정했다(그 전에는 글자 커서를 그리지 않는다)
        // 화면 안내
        string toast;
        FontEntry toastFont;
        Rectangle toastRect;
        IntPtr penCursorHandle;
        Cursor penCursor;

        // 글자 모드의 한/영 상태(null이면 건드리지 않음). 처음에는 단축키를 누르기 직전 쓰던 창의 상태.
        public bool? Hangul;

        // AI 연결(MCP)이 부른 확대 화면: 처음 배율·애니메이션을 정해 주고, 마지막 배율을 설정에 남기지 않는다
        public bool ApiDriven;
        public double ApiStartLevel;
        public bool ApiAnimate = true;
        bool apiApplied;                       // 시작 배율을 이미 적용했다(Shown을 기다리지 않고 바로)
        double lastX0, lastY0;                 // 마지막으로 확대해 그린 원점(화면 안 좌표)
        double drawOx, drawOy, drawZ = 1;      // 그리기가 시작될 때의 확대: 원래 화면의 점 p는 그리기 화면의 (p - 원점) × 배율

        // 시험용: 실제 커서·수정 키 대신
        public Point? TestCursor;
        public Keys? TestMods;

        public Kind Mode { get { return mode; } }
        public double ZoomLevel { get { return zoom; } }
        public bool Typing { get { return text != null; } }
        public bool TextPlaced { get { return text != null && textPlaced; } }
        public int ShapeCount { get { return shapes.Count; } }
        public bool DrawFromZoom { get { return fromZoom; } }
        public double TargetZoom { get { return zoomTo; } }

        public Overlay(Controller ctl, Rectangle mon, Dib snapshot, bool startDraw)
        {
            this.ctl = ctl;
            st = ctl.St;
            Mon = mon;
            W = mon.Width;
            H = mon.Height;
            snap = snapshot;
            dpi = Native.DpiScaleAt(new Point(mon.X + mon.Width / 2, mon.Y + mon.Height / 2));
            back = new Dib(W, H);

            Text = "wezoom";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            Bounds = mon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            DoubleBuffered = false;

            penColor = Ink.Colors[Math.Max(0, Math.Min(Ink.Colors.Length - 1, st.PenColor))];
            penWidth = Math.Max(1, st.PenWidth * dpi);
            textPx = st.FontSize * dpi;
            font = Fonts.Find(st.FontKey);

            animTimer = new Timer { Interval = 10 };
            animTimer.Tick += delegate { AnimTick(); };
            caretTimer = new Timer { Interval = 530 };
            caretTimer.Tick += delegate { caretOn = !caretOn; InvalidateText(); };
            toastTimer = new Timer { Interval = 1300 };
            toastTimer.Tick += delegate { toastTimer.Stop(); HideToast(); };

            if (startDraw)
            {
                mode = Kind.Draw;
                frozen = snap;
                canvas = new Dib(W, H);
                RebuildCanvas();
            }
            else mode = Kind.Zoom;
            Compose(new Rectangle(0, 0, W, H), false);   // 첫 화면 = 지금 화면 그대로(깜빡임 없이 뜨게)
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;   // Alt+Tab 목록에 나오지 않게
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.NoTransitions(Handle);
            ImeOn(false);
            // DPI가 다른 모니터에서도 실제 픽셀 크기 그대로
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Mon.X, Mon.Y, W, H, Native.SWP_NOACTIVATE);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.Clip(Mon);
            UpdateCursor();
            if (mode == Kind.Zoom)
            {
                if (ApiStartLevel > 0) { if (!apiApplied) ApiZoomTo(ApiStartLevel, ApiAnimate); }
                else
                {
                    double start = st.RememberZoom && st.LastZoom >= 1.1 ? st.LastZoom : st.ZoomLevel;
                    AnimateTo(start, 280, false);
                }
            }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (!closing && !inDialog) Native.Clip(Mon);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Native.Unclip();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            animTimer.Stop();
            caretTimer.Stop();
            toastTimer.Stop();
            EndTimerRes();
            Native.Unclip();
            if (frozen != null && frozen != snap) frozen.Dispose();
            if (canvas != null) canvas.Dispose();
            back.Dispose();
            snap.Dispose();
            if (penCursorHandle != IntPtr.Zero) Native.DestroyIcon(penCursorHandle);
            st.Save();
            base.OnFormClosed(e);
            ctl.OverlayClosed(this);
        }

        // ---------------- 그리기(화면) ----------------

        Point CursorLocal()
        {
            Point p;
            if (TestCursor.HasValue) p = TestCursor.Value;
            else
            {
                Point s = Native.CursorPos();
                p = new Point(s.X - Mon.X, s.Y - Mon.Y);
            }
            return new Point(Math.Max(0, Math.Min(W - 1, p.X)), Math.Max(0, Math.Min(H - 1, p.Y)));
        }

        void RenderZoom()
        {
            Point c = CursorLocal();
            double x0, y0;
            Zoom.Origin(c.X + 0.5, c.Y + 0.5, zoom, out x0, out y0);
            lastX0 = x0;
            lastY0 = y0;
            Zoom.Render(snap, back, x0, y0, zoom, st.Smooth);
        }

        // r 안쪽을 back에 그린다. live = 깜빡이는 글자 커서·화면 안내까지(저장·복사할 때는 뺀다)
        void Compose(Rectangle r, bool live)
        {
            if (mode == Kind.Zoom) RenderZoom();
            else
            {
                back.CopyFrom(canvas, r);
                if (cur != null || text != null)
                    using (Graphics g = back.Graphics())
                    {
                        g.SetClip(r);
                        if (cur != null) Painter.Draw(g, cur);
                        if (text != null && textPlaced) Painter.Draw(g, text, comp, live && caretOn);
                    }
            }
            if (live && toast != null && r.IntersectsWith(toastRect))
                using (Graphics g = back.Graphics()) DrawToast(g);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (App.KeyLog && text != null) Log.Write("paint " + e.ClipRectangle + " textRect=" + textRect);
            Rectangle r = Rectangle.Intersect(e.ClipRectangle, new Rectangle(0, 0, W, H));
            if (r.Width <= 0 || r.Height <= 0) return;
            Compose(r, true);
            Native.GdiFlush();
            IntPtr hdc = e.Graphics.GetHdc();
            try { Native.BitBlt(hdc, r.X, r.Y, r.Width, r.Height, back.Hdc, r.X, r.Y, Native.SRCCOPY); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }

        void InvalidateF(RectangleF r)
        {
            if (r.IsEmpty) return;
            Rectangle ri = Rectangle.Ceiling(r);
            ri.Inflate(2, 2);
            Invalidate(ri);
        }

        void RebuildCanvas()
        {
            if (board == 1) canvas.Fill(Color.White);
            else if (board == 2) canvas.Fill(Color.FromArgb(22, 24, 28));
            else canvas.CopyFrom(frozen);
            if (shapes.Count > 0)
                using (Graphics g = canvas.Graphics())
                    foreach (Shape s in shapes) Painter.Draw(g, s);
        }

        // ---------------- 확대 ----------------

        void AnimateTo(double target, double ms, bool close)
        {
            zoomFrom = zoom;
            zoomTo = target;
            closeAfterAnim = close;
            animMs = st.Animate && IsHandleCreated && Visible ? ms : 0;
            if (animMs <= 0)
            {
                animTimer.Stop();
                zoom = zoomTo;
                Invalidate();
                if (close) FinishClose();
                return;
            }
            if (!timerRes) { Native.timeBeginPeriod(1); timerRes = true; }
            anim.Restart();
            animTimer.Start();
        }

        void AnimTick()
        {
            double t = Math.Min(1, anim.Elapsed.TotalMilliseconds / animMs);
            double e = 1 - Math.Pow(1 - t, 3);
            zoom = Math.Exp(Math.Log(zoomFrom) + (Math.Log(zoomTo) - Math.Log(zoomFrom)) * e);
            if (t >= 1)
            {
                animTimer.Stop();
                zoom = zoomTo;
                EndTimerRes();
            }
            Invalidate();
            Update();
            if (t >= 1 && closeAfterAnim) FinishClose();
        }

        void EndTimerRes()
        {
            if (timerRes) { Native.timeEndPeriod(1); timerRes = false; }
        }

        void StepZoom(int dir)
        {
            double z = dir > 0 ? zoomTo * 1.25 : zoomTo / 1.25;
            z = Math.Max(1, Math.Min(32, z));
            if (Math.Abs(z - 1) < 0.02) z = 1;
            if (z == zoomTo) return;
            AnimateTo(z, 140, false);
        }

        void ExitZoom()
        {
            if (closing) return;
            if (closeAfterAnim) { FinishClose(); return; }   // 줄어드는 중에 한 번 더 누르면 바로 닫는다
            if (zoomTo > 1.01 && !ApiDriven) st.LastZoom = zoomTo;
            AnimateTo(1, 220, true);
        }

        void FinishClose()
        {
            if (closing) return;
            closing = true;
            Close();
        }

        public void ForceClose() { FinishClose(); }

        // 단축키(Ctrl+1·Ctrl+2)를 이 화면이 떠 있을 때 다시 눌렀다
        public void HotkeyZoom()
        {
            if (mode == Kind.Draw)
            {
                if (text != null) EndText();
                if (!fromZoom) { FinishClose(); return; }
                LeaveDraw();
            }
            ExitZoom();
        }

        public void HotkeyDraw()
        {
            if (mode == Kind.Zoom) EnterDraw(true);
            else ExitDraw();
        }

        // ---------------- AI 연결(MCP)이 쓰는 입구 (모두 화면 스레드에서) ----------------

        // 커서를 그 자리(가상 화면의 실제 픽셀)로 옮긴다. 확대는 커서 고정이라 이것이 확대 중심이 된다. 시험에서는 가짜 커서만 옮긴다.
        public void ApiMoveCursor(Point screenPt)
        {
            if (App.IsTest) TestCursor = new Point(screenPt.X - Mon.X, screenPt.Y - Mon.Y);
            else Native.SetCursorPos(screenPt.X, screenPt.Y);
        }

        // 배율을 바꾼다. 그리기 중이면(확대에서 온 것) 그린 것을 버리고 확대로 돌아간 뒤 바꾼다.
        public void ApiZoomTo(double level, bool animate)
        {
            if (closing) return;
            apiApplied = true;
            if (text != null) EndText();
            if (mode == Kind.Draw) LeaveDraw();
            bool old = st.Animate;
            if (!animate) st.Animate = false;
            try { AnimateTo(level, 280, false); }
            finally { st.Animate = old; }
            Invalidate();
        }

        // 도형들을 그린다. 점은 원래 화면의 실제 픽셀(가상 화면 좌표)이고, 확대 중이면 확대된 화면의 그 자리로 옮겨 그린다.
        // 확대 중이었으면 지금 보이는 확대 화면을 얼려 그 위에 그린다(확대에서 그리기로 가는 것과 같다).
        // widthInSource[i]가 true인 도형은 굵기도 원래 화면 크기로 받은 것이라 배율만큼 키운다(형광펜으로 칠하는 네모의 높이)
        public void ApiAddShapes(List<Shape> list, List<bool> widthInSource)
        {
            if (closing) return;
            if (text != null) EndText();
            if (mode == Kind.Zoom) EnterDraw(true);
            for (int n = 0; n < list.Count; n++)
            {
                Shape s = list[n];
                for (int i = 0; i < s.Pts.Count; i++) s.Pts[i] = ApiMap(s.Pts[i]);
                if (s.Tool == Tool.Text) s.Anchor = ApiMap(s.Anchor);
                if (widthInSource[n]) s.Width = (float)(s.Width * drawZ);
                Commit(s);
            }
        }

        PointF ApiMap(PointF p)
        {
            return new PointF((float)((p.X - Mon.X - drawOx) * drawZ), (float)((p.Y - Mon.Y - drawOy) * drawZ));
        }

        public int ApiClear()
        {
            if (mode != Kind.Draw) return 0;
            if (text != null) EndText();
            int n = shapes.Count;
            EraseAll();
            return n;
        }

        // 확대·그리기를 모두 끝낸다(Esc를 더 눌러 끝까지 나오는 것과 같다)
        public void ApiEnd(bool animate)
        {
            if (closing) return;
            if (text != null) EndText();
            cur = null;
            if (mode == Kind.Draw)
            {
                if (!fromZoom) { FinishClose(); return; }
                LeaveDraw();
            }
            if (!animate) FinishClose(); else ExitZoom();
        }

        // 지금 보이는 화면(확대·그린 것 포함)을 그림으로
        public Bitmap ApiImage()
        {
            Compose(new Rectangle(0, 0, W, H), false);
            return back.ToBitmap();
        }

        // ---------------- 그리기 상태 ----------------

        void EnterDraw(bool fromZoomMode)
        {
            if (mode == Kind.Draw || closing) return;
            if (animTimer.Enabled)
            {
                animTimer.Stop();
                EndTimerRes();
                zoom = zoomTo;
                if (closeAfterAnim) { closeAfterAnim = false; zoom = zoomTo = Math.Max(1, zoomFrom); }
            }
            RenderZoom();
            drawOx = lastX0;
            drawOy = lastY0;
            drawZ = zoom;
            if (frozen != null && frozen != snap) frozen.Dispose();
            frozen = back.Clone();
            if (canvas == null) canvas = new Dib(W, H);
            mode = Kind.Draw;
            fromZoom = fromZoomMode;
            shapes = new List<Shape>();
            undo.Clear();
            board = 0;
            RebuildCanvas();
            UpdateCursor();
            Invalidate();
        }

        void LeaveDraw()
        {
            cur = null;
            mode = Kind.Zoom;
            shapes = new List<Shape>();
            undo.Clear();
            board = 0;
            UpdateCursor();
            Invalidate();
        }

        void ExitDraw()
        {
            if (text != null) EndText();
            cur = null;
            if (fromZoom) LeaveDraw();
            else FinishClose();
        }

        void SetColor(int i, bool hl)
        {
            penColor = Ink.Colors[i];
            highlight = hl;
            st.PenColor = i;
            UpdateCursor();
        }

        void StepWidth(int dir)
        {
            float w = penWidth;
            float step = w < 10 * dpi ? 1 : w < 30 * dpi ? 2 : 4;
            w = Math.Max(1, Math.Min(120 * dpi, w + dir * step));
            if (w == penWidth) return;
            penWidth = w;
            st.PenWidth = w / dpi;
            UpdateCursor();
        }

        void ToggleBoard(int n)
        {
            board = board == n ? 0 : n;
            RebuildCanvas();
            Invalidate();
        }

        void Commit(Shape s)
        {
            if (s.Tool != Tool.Pen && s.Tool != Tool.Text && s.Pts.Count >= 2)
            {
                PointF a = s.Pts[0], b = s.Pts[s.Pts.Count - 1];
                if (Math.Abs(a.X - b.X) < 2 && Math.Abs(a.Y - b.Y) < 2) { InvalidateF(Painter.Bounds(s)); return; }
            }
            undo.Push(new List<Shape>(shapes));
            shapes.Add(s);
            using (Graphics g = canvas.Graphics()) Painter.Draw(g, s);
            InvalidateF(Painter.Bounds(s));
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            shapes = undo.Pop();
            RebuildCanvas();
            Invalidate();
        }

        void EraseAll()
        {
            if (shapes.Count == 0) return;
            undo.Push(shapes);
            shapes = new List<Shape>();
            RebuildCanvas();
            Invalidate();
        }

        Tool PickTool()
        {
            Keys mods = TestMods.HasValue ? TestMods.Value : Control.ModifierKeys;
            bool ctrl = (mods & Keys.Control) != 0, shift = (mods & Keys.Shift) != 0;
            bool tab = TestMods.HasValue ? (mods & Keys.Tab) == Keys.Tab : (GetKeyState(0x09) & 0x8000) != 0;
            if (ctrl && shift) return Tool.Arrow;
            if (ctrl) return Tool.Rect;
            if (shift) return Tool.Line;
            if (tab) return Tool.Ellipse;
            return Tool.Pen;
        }

        // ---------------- 커서 ----------------

        void UpdateCursor()
        {
            if (mode == Kind.Zoom) { Cursor = Cursors.Default; return; }
            IntPtr old = penCursorHandle;
            if (text != null)
            {
                // 글자 색 막대(글자 커서와 같은 높이·굵기). 가운데가 클릭점 = 글자 커서가 생기는 자리.
                float lh = Painter.LineHeight(text.Font, Fonts.Style(text.Font.Family, text.Bold), text.FontPx);
                penCursorHandle = MakeTextCursor(text.Color, lh * 0.86f, Math.Max(2, text.FontPx / 16f));
            }
            else penCursorHandle = MakePenCursor(highlight ? Color.FromArgb(150, penColor) : penColor, penWidth);
            penCursor = penCursorHandle != IntPtr.Zero ? new Cursor(penCursorHandle) : Cursors.Cross;
            Cursor = penCursor;
            if (old != IntPtr.Zero) Native.DestroyIcon(old);
        }

        // 글자 쓰기 커서: 글자 색 세로 막대. 어느 배경에서도 보이게 얇은 테두리를 두른다.
        static IntPtr MakeTextCursor(Color c, float height, float width)
        {
            try
            {
                int h = Math.Max(16, Math.Min(250, (int)Math.Ceiling(height)));
                float w = Math.Max(2, Math.Min(12, width));
                int size = Math.Max(h + 6, (int)Math.Ceiling(w) + 8);
                if (size % 2 == 1) size++;
                using (Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = SmoothingMode.None;
                        RectangleF bar = new RectangleF(size / 2f - w / 2f, size / 2f - h / 2f, w, h);
                        Color edge = Ink.IsLight(c) ? Color.FromArgb(220, 30, 30, 34) : Color.FromArgb(230, 255, 255, 255);
                        using (SolidBrush eb = new SolidBrush(edge)) g.FillRectangle(eb, RectangleF.Inflate(bar, 1.5f, 1.5f));
                        using (SolidBrush br = new SolidBrush(c)) g.FillRectangle(br, bar);
                    }
                    return MakeCursor(b, size / 2, size / 2);
                }
            }
            catch (Exception ex) { Log.Write("글자 커서 만들기 실패: " + ex.Message); return IntPtr.Zero; }
        }

        static IntPtr MakeCursor(Bitmap b, int hx, int hy)
        {
            IntPtr color = b.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
            IntPtr mask = Native.CreateBitmap(b.Width, b.Height, 1, 1, IntPtr.Zero);
            Native.ICONINFO ii = new Native.ICONINFO { fIcon = false, xHotspot = hx, yHotspot = hy, hbmMask = mask, hbmColor = color };
            IntPtr h = Native.CreateIconIndirect(ref ii);
            Native.DeleteObject(color);
            Native.DeleteObject(mask);
            return h;
        }

        // 펜 굵기만 한 동그라미 커서(가운데가 그려지는 점). 진짜 시스템 커서라 녹화 프로그램이 보는 위치와 같다.
        static IntPtr MakePenCursor(Color c, float width)
        {
            try
            {
                float d = Math.Max(5, width);
                int size = Math.Min(160, (int)Math.Ceiling(d) + 8);
                if (size % 2 == 1) size++;
                using (Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float o = (size - d) / 2f;
                        RectangleF r = new RectangleF(o, o, d, d);
                        using (SolidBrush br = new SolidBrush(c)) g.FillEllipse(br, r);
                        using (Pen dark = new Pen(Color.FromArgb(200, 20, 20, 24), 1.2f)) g.DrawEllipse(dark, RectangleF.Inflate(r, 1.6f, 1.6f));
                        using (Pen white = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f)) g.DrawEllipse(white, RectangleF.Inflate(r, 0.5f, 0.5f));
                        if (d >= 16)
                        {
                            float m = size / 2f;
                            using (Pen cross = new Pen(Ink.IsLight(c) ? Color.FromArgb(160, 20, 20, 24) : Color.FromArgb(200, 255, 255, 255), 1.2f))
                            {
                                g.DrawLine(cross, m - 3, m, m + 3, m);
                                g.DrawLine(cross, m, m - 3, m, m + 3);
                            }
                        }
                    }
                    IntPtr color = b.GetHbitmap(Color.FromArgb(0, 0, 0, 0));
                    IntPtr mask = Native.CreateBitmap(size, size, 1, 1, IntPtr.Zero);
                    Native.ICONINFO ii = new Native.ICONINFO { fIcon = false, xHotspot = size / 2, yHotspot = size / 2, hbmMask = mask, hbmColor = color };
                    IntPtr h = Native.CreateIconIndirect(ref ii);
                    Native.DeleteObject(color);
                    Native.DeleteObject(mask);
                    return h;
                }
            }
            catch (Exception ex) { Log.Write("펜 커서 만들기 실패: " + ex.Message); return IntPtr.Zero; }
        }

        // ---------------- 글자 ----------------

        // T: 마우스 커서만 I자(|)로 바뀌고 아직 글자 커서는 없다. 쓸 자리를 클릭하면 그 자리에 글자 커서가 깜빡인다.
        // 클릭하지 않고 바로 치면 지금 마우스 자리에서 시작한다.
        void StartText(bool right) { StartText(right, CursorLocal(), false); }

        void StartText(bool right, Point at, bool placed)
        {
            cur = null;
            text = new Shape { Tool = Tool.Text, Color = penColor, Font = font, FontPx = textPx, Bold = st.FontBold, Outline = st.TextOutline, Right = right };
            PlaceText(at);
            comp = "";
            textPlaced = placed;
            caretOn = placed;
            if (placed) caretTimer.Start(); else caretTimer.Stop();
            ImeOn(true);
            UpdateCursor();
            InvalidateText();
            UpdateImePos();
        }

        // 커서가 첫 줄의 가운데 높이에 오게 둔다(왼쪽 맞춤이면 커서 오른쪽으로, 오른쪽 맞춤이면 왼쪽으로 써진다)
        void PlaceText(Point p)
        {
            float lh = Painter.LineHeight(text.Font, Fonts.Style(text.Font.Family, text.Bold), text.FontPx);
            text.Anchor = new PointF(p.X, p.Y - lh / 2);
        }

        bool TextEmpty { get { return text != null && text.Text.Length == 0 && comp.Length == 0; } }

        // 글자 자리를 정한다(클릭한 곳, 또는 클릭 없이 치기 시작한 마우스 자리). 이때부터 글자 커서가 깜빡인다.
        void PlaceTextAt(Point p)
        {
            PlaceText(p);
            textPlaced = true;
            caretOn = true;
            caretTimer.Stop();
            caretTimer.Start();
            InvalidateText();
            UpdateImePos();
        }

        void EnsurePlaced()
        {
            if (text != null && !textPlaced) PlaceTextAt(CursorLocal());
        }

        // 빈 글자의 크기·글꼴을 바꿀 때 글자 커서의 가운데 높이를 그대로 둔다
        Point TextCenter()
        {
            float lh = Painter.LineHeight(text.Font, Fonts.Style(text.Font.Family, text.Bold), text.FontPx);
            return new Point((int)Math.Round(text.Anchor.X), (int)Math.Round(text.Anchor.Y + lh / 2));
        }

        void InvalidateText()
        {
            if (!textRect.IsEmpty) Invalidate(textRect);
            if (text == null || !textPlaced) { textRect = Rectangle.Empty; return; }
            Rectangle r = Rectangle.Ceiling(Painter.Bounds(text, comp));
            r.Inflate(3, 3);
            textRect = r;
            Invalidate(r);
        }

        void TextEdited()
        {
            caretOn = true;
            caretTimer.Stop();
            caretTimer.Start();
            InvalidateText();
            UpdateImePos();
        }

        void Insert(string s)
        {
            if (text == null || string.IsNullOrEmpty(s)) return;
            EnsurePlaced();
            text.Text += s;
            TextEdited();
        }

        void Backspace()
        {
            if (text == null || text.Text.Length == 0) return;
            int n = text.Text.Length;
            int cut = n >= 2 && char.IsLowSurrogate(text.Text[n - 1]) && char.IsHighSurrogate(text.Text[n - 2]) ? 2 : 1;
            text.Text = text.Text.Substring(0, n - cut);
            TextEdited();
        }

        void StepTextSize(int dir)
        {
            float px = dir > 0 ? textPx * 1.12f : textPx / 1.12f;
            px = Math.Max(10 * dpi, Math.Min(400 * dpi, px));
            textPx = px;
            st.FontSize = px / dpi;
            if (text != null)
            {
                Point keep = TextCenter();
                text.FontPx = px;
                if (TextEmpty) PlaceText(textPlaced ? keep : CursorLocal());
                TextEdited();
                UpdateCursor();
            }
        }

        void CycleFont(int dir)
        {
            List<FontEntry> list = new List<FontEntry>();
            foreach (string k in st.FavoriteList())
            {
                FontEntry e = Fonts.Find(k);
                bool dup = false;
                foreach (FontEntry x in list) if (x.Key == e.Key) dup = true;
                if (!dup) list.Add(e);
            }
            if (list.Count == 0) return;
            int i = -1;
            for (int j = 0; j < list.Count; j++) if (list[j].Key == font.Key) i = j;
            i = i < 0 ? (dir > 0 ? 0 : list.Count - 1) : (i + dir + list.Count) % list.Count;
            font = list[i];
            st.FontKey = font.Key;
            if (text != null)
            {
                Point keep = TextCenter();
                text.Font = font;
                if (TextEmpty) PlaceText(textPlaced ? keep : CursorLocal());
                TextEdited();
                UpdateCursor();
            }
            ShowToast(font.Display, font);
        }

        void CommitText()
        {
            if (text == null) return;
            FinishComposition();
            Shape done = text;
            text = null;
            comp = "";
            if (done.Text.Trim().Length > 0) Commit(done.CloneText());
            InvalidateText();
        }

        void EndText()
        {
            if (text != null && IsHandleCreated) { bool? now = ReadHangul(); if (now.HasValue) Hangul = now; }
            CommitText();
            caretTimer.Stop();
            ImeOn(false);
            UpdateCursor();
        }

        // 글자를 쓸 때만 입력기를 켠다(그리기 중에는 R·G·B 같은 키가 한글로 바뀌지 않게 끈다).
        // 켤 때는 한/영 상태를 Hangul(쓰던 창에서 이어받거나, 글자 모드에서 마지막으로 쓴 상태)로 맞춘다.
        void ImeOn(bool on)
        {
            if (!IsHandleCreated) return;
            if (on)
            {
                Native.ImmAssociateContextEx(Handle, IntPtr.Zero, Native.IACE_DEFAULT);
                if (Hangul.HasValue) SetHangul(Hangul.Value);
            }
            else
            {
                bool? now = ReadHangul();
                if (now.HasValue && text != null) Hangul = now;
                Native.ImmAssociateContext(Handle, IntPtr.Zero);
            }
        }

        bool? ReadHangul()
        {
            IntPtr himc = Native.ImmGetContext(Handle);
            if (himc == IntPtr.Zero) return null;
            try
            {
                int conv, sent;
                if (!Native.ImmGetConversionStatus(himc, out conv, out sent)) return null;
                return (conv & Native.IME_CMODE_NATIVE) != 0;
            }
            finally { Native.ImmReleaseContext(Handle, himc); }
        }

        void SetHangul(bool hangul)
        {
            IntPtr himc = Native.ImmGetContext(Handle);
            if (himc == IntPtr.Zero) return;
            try
            {
                int conv, sent;
                if (!Native.ImmGetConversionStatus(himc, out conv, out sent)) { conv = 0; sent = 0; }
                Native.ImmSetOpenStatus(himc, true);
                conv = hangul ? conv | Native.IME_CMODE_NATIVE : conv & ~Native.IME_CMODE_NATIVE;
                Native.ImmSetConversionStatus(himc, conv, sent);
            }
            finally { Native.ImmReleaseContext(Handle, himc); }
        }

        void FinishComposition()
        {
            if (IsHandleCreated && comp.Length > 0)
            {
                IntPtr himc = Native.ImmGetContext(Handle);
                if (himc != IntPtr.Zero)
                {
                    Native.ImmNotifyIME(himc, Native.NI_COMPOSITIONSTR, Native.CPS_COMPLETE, 0);
                    Native.ImmReleaseContext(Handle, himc);
                }
            }
            if (text != null && comp.Length > 0) { text.Text += comp; comp = ""; }
        }

        void UpdateImePos()
        {
            if (text == null || !IsHandleCreated) return;
            IntPtr himc = Native.ImmGetContext(Handle);
            if (himc == IntPtr.Zero) return;
            try
            {
                TextLayout L = Painter.Layout(text, comp);
                Native.CANDIDATEFORM cf = new Native.CANDIDATEFORM();
                cf.dwIndex = 0;
                cf.dwStyle = Native.CFS_CANDIDATEPOS;
                cf.ptCurrentPos.X = (int)L.Caret.X;
                cf.ptCurrentPos.Y = (int)(L.Caret.Y + L.LineH);
                Native.ImmSetCandidateWindow(himc, ref cf);
                Native.COMPOSITIONFORM co = new Native.COMPOSITIONFORM();
                co.dwStyle = Native.CFS_POINT;
                co.ptCurrentPos.X = (int)L.Caret.X;
                co.ptCurrentPos.Y = (int)L.Caret.Y;
                Native.ImmSetCompositionWindow(himc, ref co);
            }
            finally { Native.ImmReleaseContext(Handle, himc); }
        }

        static string ImeString(IntPtr himc, int index)
        {
            int len = Native.ImmGetCompositionStringW(himc, index, null, 0);
            if (len <= 0) return "";
            byte[] buf = new byte[len];
            Native.ImmGetCompositionStringW(himc, index, buf, len);
            return Encoding.Unicode.GetString(buf);
        }

        void OnComposition(int flags)
        {
            IntPtr himc = Native.ImmGetContext(Handle);
            if (himc == IntPtr.Zero) return;
            EnsurePlaced();
            try
            {
                if ((flags & Native.GCS_RESULTSTR) != 0) text.Text += ImeString(himc, Native.GCS_RESULTSTR);
                comp = (flags & Native.GCS_COMPSTR) != 0 ? ImeString(himc, Native.GCS_COMPSTR) : "";
            }
            finally { Native.ImmReleaseContext(Handle, himc); }
            TextEdited();
        }

        protected override void WndProc(ref Message m)
        {
            if (App.KeyLog && ((m.Msg >= 0x100 && m.Msg <= 0x109) || (m.Msg >= 0x10D && m.Msg <= 0x10F) || m.Msg == 0x281 || m.Msg == 0x282 || m.Msg == 0x286 || m.Msg == 0x0007 || m.Msg == 0x0008))
                Log.Write("msg 0x" + m.Msg.ToString("X") + " w=0x" + m.WParam.ToInt64().ToString("X") + " l=0x" + m.LParam.ToInt64().ToString("X") + " text=" + (text != null) + " imc=" + (IsHandleCreated ? Native.ImmGetContext(Handle).ToInt64() : 0));
            switch (m.Msg)
            {
                case Native.WM_DPICHANGED:
                    return;   // 다른 배율 모니터로 옮겨져도 크기를 바꾸지 않는다(실제 픽셀 그대로)
                case Native.WM_IME_SETCONTEXT:
                    // 입력기 기본 조합 창을 숨긴다(조합 중인 글자는 우리가 제자리에 그린다)
                    m.LParam = new IntPtr(m.LParam.ToInt64() & ~0x80000000L);
                    break;
                case Native.WM_IME_STARTCOMPOSITION:
                    if (text != null) { EnsurePlaced(); UpdateImePos(); return; }
                    break;
                case Native.WM_IME_COMPOSITION:
                    if (text != null) { OnComposition((int)m.LParam.ToInt64()); return; }
                    break;
                case Native.WM_IME_ENDCOMPOSITION:
                    if (text != null) { comp = ""; TextEdited(); return; }
                    break;
                case Native.WM_IME_CHAR:
                    if (text != null) return;
                    break;
            }
            base.WndProc(ref m);
        }

        // ---------------- 화면 안내 ----------------

        void ShowToast(string msg, FontEntry f)
        {
            if (!st.ShowToasts) return;
            Rectangle old = toastRect;
            toast = msg;
            toastFont = f;
            toastRect = ToastRect();
            if (!old.IsEmpty) Invalidate(old);
            Invalidate(toastRect);
            toastTimer.Stop();
            toastTimer.Start();
        }

        void HideToast()
        {
            if (toast == null) return;
            toast = null;
            Invalidate(toastRect);
        }

        Font ToastFont()
        {
            if (toastFont != null) return new Font(toastFont.Family, 30 * dpi, Fonts.Style(toastFont.Family, false), GraphicsUnit.Pixel);
            return new Font(App.UiFont.FontFamily, 20 * dpi, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        Rectangle ToastRect()
        {
            using (Font f = ToastFont())
            {
                SizeF sz;
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) sz = g.MeasureString(toast, f);
                int w = (int)(sz.Width + 44 * dpi), h = (int)(sz.Height + 22 * dpi);
                return new Rectangle((W - w) / 2, H - h - (int)(72 * dpi), w, h);
            }
        }

        void DrawToast(Graphics g)
        {
            using (GraphicsPath p = App.Round(toastRect, 14 * dpi))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(200, 24, 26, 30)))
                g.FillPath(bg, p);
            using (Font f = ToastFont())
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(toast, f, Brushes.White, toastRect, sf);
        }

        // ---------------- 저장·복사 ----------------

        Bitmap CurrentImage()
        {
            Compose(new Rectangle(0, 0, W, H), false);
            Bitmap b = back.ToBitmap();
            Invalidate();
            return b;
        }

        public bool? TestReadHangul() { return IsHandleCreated ? ReadHangul() : null; }

        public Bitmap TestImage(bool live)
        {
            Compose(new Rectangle(0, 0, W, H), live);
            return back.ToBitmap();
        }

        void CopyImage()
        {
            try
            {
                using (Bitmap b = CurrentImage()) CopyToClipboard(b);
                ShowToast("복사했어요", null);
            }
            catch (Exception ex) { Log.Write("복사 실패: " + ex.Message); ShowToast("복사하지 못했어요", null); }
        }

        // 지금 화면(확대·그린 것 포함) 전체를 클립보드에. 어느 프로그램에 붙여 넣어도 같은 그림이 되게
        // 불투명 24비트 그림(Bitmap·DIB)과 PNG를 함께 넣는다(투명도 칸이 0이라 투명하게 붙는 프로그램이 있어서).
        public static void CopyToClipboard(Bitmap src)
        {
            DataObject data = ClipboardData(src);
            for (int i = 0; ; i++)
            {
                try { Clipboard.SetDataObject(data, true); break; }
                catch (ExternalException) { if (i >= 5) throw; System.Threading.Thread.Sleep(60); }   // 다른 프로그램이 클립보드를 잡고 있으면 잠깐 뒤 다시
            }
        }

        public static DataObject ClipboardData(Bitmap src)
        {
            Bitmap rgb = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(rgb)) g.DrawImage(src, 0, 0, src.Width, src.Height);
            MemoryStream png = new MemoryStream();
            rgb.Save(png, ImageFormat.Png);
            png.Position = 0;
            DataObject data = new DataObject();
            data.SetData(DataFormats.Bitmap, true, rgb);
            data.SetData("PNG", false, png);
            return data;
        }

        void SaveImage()
        {
            using (Bitmap b = CurrentImage())
            {
                inDialog = true;
                Native.Unclip();
                try
                {
                    using (SaveFileDialog d = new SaveFileDialog())
                    {
                        d.Title = "그림으로 저장";
                        d.Filter = "PNG 그림 (*.png)|*.png";
                        d.FileName = "wezoom-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png";
                        string dir = st.SaveDir;
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                        d.InitialDirectory = dir;
                        if (d.ShowDialog(this) == DialogResult.OK)
                        {
                            b.Save(d.FileName, ImageFormat.Png);
                            st.SaveDir = Path.GetDirectoryName(d.FileName);
                            st.Save();
                            ShowToast("저장했어요", null);
                        }
                    }
                }
                catch (Exception ex) { Log.Write("저장 실패: " + ex.Message); ShowToast("저장하지 못했어요", null); }
                finally
                {
                    inDialog = false;
                    if (!closing) { Activate(); Native.Clip(Mon); }
                }
            }
        }

        // ---------------- 키보드 ----------------

        protected override bool IsInputKey(Keys keyData) { return true; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((msg.Msg == 0x0100 || msg.Msg == 0x0104) && HandleKey(keyData)) return true;   // WM_KEYDOWN, WM_SYSKEYDOWN
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // 처리했으면 true. 글자를 쓰는 중에는 보통 글자 키를 false로 돌려 WM_CHAR(OnKeyPress)로 받는다.
        public bool HandleKey(Keys keyData)
        {
            if (App.KeyLog) Log.Write("HandleKey " + keyData + " text=" + (text != null) + " mode=" + mode + " hangul=" + Hangul);
            if (closing) return true;
            Keys key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0;
            if (text != null) return TextKey(key, ctrl, shift);
            if (key == Keys.ProcessKey && IsHandleCreated)
            {
                // 입력기가 키를 가져갔다(한글 상태). 원래 키로 되돌려 명령으로 쓴다.
                int vk = Native.ImmGetVirtualKey(Handle);
                if (vk != 0) key = (Keys)vk;
            }
            if (ctrl && key == Keys.C) { CopyImage(); return true; }
            if (ctrl && key == Keys.S) { SaveImage(); return true; }
            if (mode == Kind.Zoom)
            {
                switch (key)
                {
                    case Keys.Escape: ExitZoom(); return true;
                    case Keys.Up: case Keys.Add: case Keys.Oemplus: StepZoom(1); return true;
                    case Keys.Down: case Keys.Subtract: case Keys.OemMinus: StepZoom(-1); return true;
                }
                if (!ctrl && IsDrawCommand(key)) { EnterDraw(true); return DrawKey(key, ctrl, shift); }
                return true;
            }
            return DrawKey(key, ctrl, shift);
        }

        static bool IsDrawCommand(Keys key)
        {
            return Array.IndexOf(Ink.KeyOf, key) >= 0 || key == Keys.T || key == Keys.W || key == Keys.K;
        }

        bool DrawKey(Keys key, bool ctrl, bool shift)
        {
            if (ctrl)
            {
                if (key == Keys.Z) Undo();
                else if (key == Keys.Up) StepWidth(1);
                else if (key == Keys.Down) StepWidth(-1);
                return true;
            }
            int ci = Array.IndexOf(Ink.KeyOf, key);
            if (ci >= 0) { SetColor(ci, shift); return true; }
            switch (key)
            {
                case Keys.Escape: ExitDraw(); break;
                case Keys.E: EraseAll(); break;
                case Keys.W: ToggleBoard(1); break;
                case Keys.K: ToggleBoard(2); break;
                case Keys.T: StartText(shift); break;
                case Keys.F: CycleFont(shift ? -1 : 1); break;
                case Keys.Up: StepWidth(1); break;
                case Keys.Down: StepWidth(-1); break;
                case Keys.Space:
                    if (!TestCursor.HasValue) Cursor.Position = new Point(Mon.X + W / 2, Mon.Y + H / 2);
                    break;
            }
            return true;
        }

        bool TextKey(Keys key, bool ctrl, bool shift)
        {
            switch (key)
            {
                case Keys.ProcessKey: return false;   // 입력기가 조합 중인 키
                case Keys.Escape: EndText(); return true;
                case Keys.Enter: FinishComposition(); Insert("\n"); return true;
                case Keys.Back: Backspace(); return true;
                case Keys.Tab: CycleFont(shift ? -1 : 1); return true;
                case Keys.Up: StepTextSize(1); return true;
                case Keys.Down: StepTextSize(-1); return true;
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.Delete: case Keys.PageUp: case Keys.PageDown:
                    return true;
            }
            if (ctrl)
            {
                if (key == Keys.V)
                {
                    try
                    {
                        if (Clipboard.ContainsText()) Insert(Clipboard.GetText().Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    "));
                    }
                    catch { }
                }
                else if (key == Keys.C) CopyImage();
                else if (key == Keys.S) SaveImage();
                return true;
            }
            return false;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            HandleChar(e.KeyChar);
            e.Handled = true;
        }

        public void HandleChar(char c)
        {
            if (App.KeyLog) Log.Write("HandleChar " + (int)c + " text=" + (text != null) + (text != null ? " now='" + text.Text + "' at " + text.Anchor + " px=" + text.FontPx + " font=" + text.Font.Display : ""));
            if (text != null && !char.IsControl(c)) Insert(c.ToString());
        }

        // ---------------- 마우스 ----------------

        public void HandleMouse(int kind, MouseButtons button, Point p, int delta)
        {
            if (closing) return;
            if (kind == 0) MouseDownAt(button, p);
            else if (kind == 1) MouseMoveAt(p);
            else if (kind == 2) MouseUpAt(button, p);
            else if (kind == 3) Wheel(delta);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); HandleMouse(0, e.Button, e.Location, 0); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); HandleMouse(1, e.Button, e.Location, 0); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); HandleMouse(2, e.Button, e.Location, 0); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); HandleMouse(3, MouseButtons.None, e.Location, e.Delta); }

        void MouseDownAt(MouseButtons button, Point p)
        {
            if (button == MouseButtons.Right) { rightDown = true; return; }
            if (button != MouseButtons.Left) return;
            if (text != null)
            {
                // 글자 쓰는 중 클릭: 그 자리에 글자 커서를 둔다. 쓴 글자가 있으면 확정하고 그 자리에서 새 글자.
                // 글자 쓰기를 마치는 것은 Esc·오른쪽 클릭.
                if (TextEmpty) { PlaceTextAt(p); return; }
                bool right = text.Right;
                CommitText();
                StartText(right, p, true);
                return;
            }
            if (mode == Kind.Zoom) { EnterDraw(true); return; }
            cur = new Shape { Tool = PickTool(), Color = penColor, Width = penWidth, Highlight = highlight };
            cur.Pts.Add(p);
            if (cur.Tool != Tool.Pen) cur.Pts.Add(p);
            Capture = true;
            InvalidateF(Painter.Bounds(cur));
        }

        void MouseMoveAt(Point p)
        {
            if (mode == Kind.Zoom)
            {
                if (zoom > 1.0001 && !animTimer.Enabled) Invalidate();
                return;
            }
            if (text != null) return;   // 글자 자리는 클릭으로만 정한다(마우스를 따라다니지 않는다)
            if (cur == null) return;
            RectangleF old = Painter.Bounds(cur);
            if (cur.Tool == Tool.Pen)
            {
                PointF last = cur.Pts[cur.Pts.Count - 1];
                if (Math.Abs(last.X - p.X) + Math.Abs(last.Y - p.Y) < 1) return;
                cur.Pts.Add(p);
                // 펜은 새로 그은 마지막 토막만 다시 그린다
                RectangleF seg = RectangleF.FromLTRB(Math.Min(last.X, p.X), Math.Min(last.Y, p.Y), Math.Max(last.X, p.X), Math.Max(last.Y, p.Y));
                seg.Inflate(cur.Width + 3, cur.Width + 3);
                if (cur.Highlight) InvalidateF(Painter.Bounds(cur));
                else InvalidateF(seg);
                return;
            }
            cur.Pts[1] = p;
            InvalidateF(RectangleF.Union(old, Painter.Bounds(cur)));
        }

        void MouseUpAt(MouseButtons button, Point p)
        {
            if (button == MouseButtons.Right)
            {
                if (!rightDown) return;
                rightDown = false;
                if (text != null) EndText();
                else if (mode == Kind.Draw) ExitDraw();
                else ExitZoom();
                return;
            }
            if (button == MouseButtons.Left && cur != null)
            {
                Capture = false;
                Shape s = cur;
                cur = null;
                Commit(s);
            }
        }

        void Wheel(int delta)
        {
            int dir = Math.Sign(delta);
            if (dir == 0) return;
            if (text != null) { StepTextSize(dir); return; }
            if (mode == Kind.Zoom) { StepZoom(dir); return; }
            StepWidth(dir);
        }
    }
}
