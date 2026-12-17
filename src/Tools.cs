// 휴식 타이머(Ctrl+3)와 라이브 확대(Ctrl+4)

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WeZoom
{
    // 쉬는 시간을 크게 보여 준다. ↑↓·휠 1분씩, Esc·오른쪽 클릭으로 끝.
    public class BreakTimer : Form
    {
        readonly Controller ctl;
        readonly Settings st;
        public readonly Rectangle Mon;
        readonly int W, H;
        readonly float dpi;
        readonly Dib bg, back;
        readonly Timer timer;
        DateTime end;
        bool rang;
        string shown = "";
        readonly Color ink, inkSub;

        public BreakTimer(Controller ctl, Rectangle mon, Dib snapshot)
        {
            this.ctl = ctl;
            st = ctl.St;
            Mon = mon;
            W = mon.Width;
            H = mon.Height;
            dpi = Native.DpiScaleAt(new Point(mon.X + W / 2, mon.Y + H / 2));
            bg = snapshot;
            back = new Dib(W, H);
            if (st.BreakBack == 1) bg.Fill(Color.FromArgb(16, 18, 22));
            else if (st.BreakBack == 2) bg.Fill(Color.White);
            else using (Graphics g = bg.Graphics()) using (SolidBrush b = new SolidBrush(Color.FromArgb(205, 14, 16, 20))) g.FillRectangle(b, 0, 0, W, H);
            ink = st.BreakBack == 2 ? Color.FromArgb(30, 34, 40) : Color.White;
            inkSub = st.BreakBack == 2 ? Color.FromArgb(120, 126, 136) : Color.FromArgb(185, 190, 198);

            Text = "wezoom 휴식 타이머";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = mon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);

            end = DateTime.Now.AddMinutes(st.BreakMinutes);
            timer = new Timer { Interval = 200 };
            timer.Tick += delegate { Tick(); };
        }

        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW; return cp; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.NoTransitions(Handle);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Mon.X, Mon.Y, W, H, Native.SWP_NOACTIVATE);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); timer.Start(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED) return;
            base.WndProc(ref m);
        }

        public string TimeText()
        {
            TimeSpan left = end - DateTime.Now;
            if (left.TotalSeconds <= 0) return "00:00";
            int total = (int)Math.Ceiling(left.TotalSeconds);
            int h = total / 3600, m = (total / 60) % 60, s = total % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m.ToString("00") + ":" + s.ToString("00");
        }

        string OverText()
        {
            TimeSpan over = DateTime.Now - end;
            if (over.TotalSeconds < 1) return "";
            int total = (int)over.TotalSeconds;
            return "+" + (total / 60) + ":" + (total % 60).ToString("00") + " 지남";
        }

        void Tick()
        {
            string t = TimeText() + "|" + OverText();
            if (t != shown) { shown = t; Invalidate(); }
            if (!rang && DateTime.Now >= end)
            {
                rang = true;
                if (st.BreakSound) try { SystemSounds.Exclamation.Play(); } catch { }
            }
        }

        void Adjust(int minutes)
        {
            DateTime next = end.AddMinutes(minutes);
            if (next < DateTime.Now.AddSeconds(-1) && minutes < 0) next = DateTime.Now;
            end = next;
            if (end > DateTime.Now) rang = false;
            Tick();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Render();
            IntPtr hdc = e.Graphics.GetHdc();
            try { Native.BitBlt(hdc, 0, 0, W, H, back.Hdc, 0, 0, Native.SRCCOPY); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }

        void Render()
        {
            back.CopyFrom(bg);
            using (Graphics g = back.Graphics())
            {
                FontEntry fe = Fonts.Find(st.FontKey);
                bool done = DateTime.Now >= end;
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    float big = Math.Min(H * 0.26f, W * 0.16f);
                    using (Font f = new Font(fe.Family, big, Fonts.Style(fe.Family, true), GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(done ? Color.FromArgb(255, 140, 120) : ink))
                        g.DrawString(TimeText(), f, b, new RectangleF(0, H * 0.18f, W, H * 0.5f), sf);
                    using (Font f = new Font(fe.Family, 34 * dpi, Fonts.Style(fe.Family, false), GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(inkSub))
                    {
                        g.DrawString(done ? "쉬는 시간이 끝났어요  " + OverText() : "쉬는 시간", f, b, new RectangleF(0, H * 0.12f, W, H * 0.12f), sf);
                    }
                    using (Font f = new Font(App.UiFont.FontFamily, 18 * dpi, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(inkSub))
                        g.DrawString("↑ ↓  1분씩    ·    Esc  끝내기", f, b, new RectangleF(0, H * 0.84f, W, H * 0.08f), sf);
                }
            }
            Native.GdiFlush();
        }

        public Bitmap TestImage()
        {
            Render();
            return back.ToBitmap();
        }

        protected override bool IsInputKey(Keys keyData) { return true; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape: Close(); break;
                case Keys.Up: case Keys.Right: case Keys.Add: case Keys.Oemplus: Adjust(1); break;
                case Keys.Down: case Keys.Left: case Keys.Subtract: case Keys.OemMinus: Adjust(-1); break;
            }
            e.Handled = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right) Close();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Adjust(Math.Sign(e.Delta));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            bg.Dispose();
            back.Dispose();
            base.OnFormClosed(e);
            ctl.BreakClosed(this);
        }
    }

    // 라이브 확대: 화면이 계속 움직이는 채로 확대한다. 클릭은 그대로 아래 프로그램에 간다.
    // Windows 돋보기 컨트롤을 우리 창 안에 두고(자기 창은 빼고 확대), 커서 고정 비례 확대로 따라간다.
    // 그래서 실제 커서가 가리키는 곳 = 화면에 보이는 그 내용 = 클릭이 가는 곳이고, 녹화 프로그램의 커서 강조도 맞는다.
    public class LiveZoom : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MAGTRANSFORM
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 9)] public float[] v;
        }

        [DllImport("magnification.dll")] static extern bool MagInitialize();
        [DllImport("magnification.dll")] static extern bool MagSetWindowSource(IntPtr hwnd, Native.RECT rect);
        [DllImport("magnification.dll")] static extern bool MagSetWindowTransform(IntPtr hwnd, ref MAGTRANSFORM t);
        [DllImport("magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr hwnd, int mode, int count, IntPtr[] list);

        static bool magReady, magTried;

        readonly Controller ctl;
        readonly Settings st;
        public readonly Rectangle Mon;
        readonly int W, H;
        IntPtr mag;
        double zoom = 1, zoomFrom = 1, zoomTo = 1, animMs;
        readonly Stopwatch anim = new Stopwatch();
        readonly Timer timer;
        bool closing, paused, timerRes;
        Rectangle lastSrc;
        public bool Ok { get { return mag != IntPtr.Zero; } }
        public double ZoomLevel { get { return zoom; } }

        public LiveZoom(Controller ctl, Rectangle mon)
        {
            this.ctl = ctl;
            st = ctl.St;
            Mon = mon;
            W = mon.Width;
            H = mon.Height;
            Text = "wezoom 라이브 확대";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = mon;
            timer = new Timer { Interval = 10 };
            timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.NoTransitions(Handle);
            Native.SetLayeredWindowAttributes(Handle, 0, 255, 2);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Mon.X, Mon.Y, W, H, Native.SWP_NOACTIVATE);
            if (!magTried)
            {
                magTried = true;
                try { magReady = MagInitialize(); } catch (Exception ex) { Log.Write("돋보기 준비 실패: " + ex.Message); }
            }
            if (!magReady) return;
            mag = Native.CreateWindowEx(0, "Magnifier", "wezoom-live", Native.WS_CHILD | Native.WS_VISIBLE, 0, 0, W, H, Handle, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (mag == IntPtr.Zero) { Log.Write("돋보기 창 만들기 실패: " + Marshal.GetLastWin32Error()); return; }
            // 우리 창은 확대 대상에서 뺀다(자기 자신을 확대하는 되먹임을 막는다)
            if (!MagSetWindowFilterList(mag, 0, 1, new IntPtr[] { Handle })) Log.Write("돋보기 제외 목록 실패");
            Apply(true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED) return;
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!timerRes) { Native.timeBeginPeriod(1); timerRes = true; }
            timer.Start();
            double start = st.RememberZoom && st.LastZoom >= 1.1 ? st.LastZoom : st.ZoomLevel;
            AnimateTo(start, 280);
        }

        void AnimateTo(double target, double ms)
        {
            zoomFrom = zoom;
            zoomTo = target;
            animMs = st.Animate ? ms : 0;
            anim.Restart();
            if (animMs <= 0) zoom = zoomTo;
        }

        // AI 연결(MCP): 배율을 정한다
        public void SetLevel(double z, bool animate)
        {
            if (closing) return;
            bool old = st.Animate;
            if (!animate) st.Animate = false;
            try { AnimateTo(Math.Max(1.25, Math.Min(16, z)), 200); }
            finally { st.Animate = old; }
        }

        public double TargetZoom { get { return zoomTo; } }

        public void Step(int dir)
        {
            if (closing) return;
            double z = dir > 0 ? zoomTo * 1.25 : zoomTo / 1.25;
            z = Math.Max(1.25, Math.Min(16, z));
            AnimateTo(z, 140);
        }

        public void ZoomOutAndClose()
        {
            if (closing) { Close(); return; }
            closing = true;
            if (zoomTo > 1.01) st.LastZoom = zoomTo;
            AnimateTo(1, 200);
        }

        public void Pause() { paused = true; }
        public void Resume() { paused = false; Apply(true); }

        void Tick()
        {
            if (animMs > 0 && anim.IsRunning)
            {
                double t = Math.Min(1, anim.Elapsed.TotalMilliseconds / animMs);
                double e = 1 - Math.Pow(1 - t, 3);
                zoom = Math.Exp(Math.Log(zoomFrom) + (Math.Log(zoomTo) - Math.Log(zoomFrom)) * e);
                if (t >= 1) { zoom = zoomTo; anim.Stop(); }
            }
            else zoom = zoomTo;
            if (closing && Math.Abs(zoom - 1) < 0.001) { Close(); return; }
            if (!paused) Apply(false);
        }

        void Apply(bool force)
        {
            if (mag == IntPtr.Zero) return;
            Point s = Native.CursorPos();
            int cx = Math.Max(0, Math.Min(W - 1, s.X - Mon.X)), cy = Math.Max(0, Math.Min(H - 1, s.Y - Mon.Y));
            double x0, y0;
            Zoom.Origin(cx + 0.5, cy + 0.5, zoom, out x0, out y0);
            int sw = Math.Max(1, (int)Math.Round(W / zoom)), sh = Math.Max(1, (int)Math.Round(H / zoom));
            int sx = (int)Math.Round(x0), sy = (int)Math.Round(y0);
            sx = Math.Max(0, Math.Min(W - sw, sx));
            sy = Math.Max(0, Math.Min(H - sh, sy));
            Rectangle src = new Rectangle(Mon.X + sx, Mon.Y + sy, sw, sh);
            if (!force && src == lastSrc) return;
            lastSrc = src;
            MAGTRANSFORM t = new MAGTRANSFORM { v = new float[9] };
            t.v[0] = (float)W / sw;
            t.v[4] = (float)H / sh;
            t.v[8] = 1;
            MagSetWindowTransform(mag, ref t);
            Native.RECT r;
            r.Left = src.Left; r.Top = src.Top; r.Right = src.Right; r.Bottom = src.Bottom;
            MagSetWindowSource(mag, r);
            Native.InvalidateRect(mag, IntPtr.Zero, true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            if (timerRes) { Native.timeEndPeriod(1); timerRes = false; }
            if (mag != IntPtr.Zero) { Native.DestroyWindow(mag); mag = IntPtr.Zero; }
            st.Save();
            base.OnFormClosed(e);
            ctl.LiveClosed(this);
        }
    }
}
