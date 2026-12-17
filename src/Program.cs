// 트레이·전역 단축키·시작

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WeZoom
{
    // 단축키와 다른 wezoom이 보내는 메시지를 받는 보이지 않는 창
    class MsgWindow : NativeWindow
    {
        readonly Controller ctl;

        public MsgWindow(Controller ctl)
        {
            this.ctl = ctl;
            CreateHandle(new CreateParams { Caption = "wezoom_msg" });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) { ctl.OnHotkey(m.WParam.ToInt32()); return; }
            if (m.Msg == (int)Native.WM_WEZOOM_SHOW) { ctl.ShowSettings(); return; }
            if (m.Msg == (int)Native.WM_WEZOOM_EXIT) { ctl.Quit(); return; }
            if (App.IsTest && m.Msg == (int)Native.WM_WEZOOM_TEST) { ctl.Test(m.WParam.ToInt32(), m.LParam.ToInt64()); return; }
            base.WndProc(ref m);
        }
    }

    public partial class Controller : ApplicationContext
    {
        public const int IdZoom = 1, IdDraw = 2, IdBreak = 3, IdLive = 4, IdLiveIn = 5, IdLiveOut = 6;

        public readonly Settings St;
        readonly MsgWindow win;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem miZoom, miDraw, miBreak, miLive;
        Overlay overlay;
        BreakTimer brk;
        LiveZoom live;
        SettingsForm settingsForm;
        int testShot;

        // 시험용(SelfTest): 트레이·단축키 없이 설정만
        public Controller(Settings settings) { St = settings; }

        public Controller(bool startHidden)
        {
            St = Settings.Load();
            win = new MsgWindow(this);

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = App.UiFont;
            miZoom = new ToolStripMenuItem("확대", null, delegate { BeginStart(IdZoom); });
            miDraw = new ToolStripMenuItem("그리기", null, delegate { BeginStart(IdDraw); });
            miBreak = new ToolStripMenuItem("휴식 타이머", null, delegate { BeginStart(IdBreak); });
            miLive = new ToolStripMenuItem("라이브 확대", null, delegate { BeginStart(IdLive); });
            menu.Items.AddRange(new ToolStripItem[] { miZoom, miDraw, miBreak, miLive, new ToolStripSeparator() });
            ToolStripMenuItem ai = new ToolStripMenuItem("AI 연결");
            ai.DropDownItems.Add(new ToolStripMenuItem("Claude Code에 연결", null, delegate { ConnectAi("code", null); }));
            ai.DropDownItems.Add(new ToolStripMenuItem("Claude Desktop에 연결", null, delegate { ConnectAi("desktop", null); }));
            ai.DropDownItems.Add(new ToolStripMenuItem("연결 끊기", null, delegate { ConnectAi("off", null); }));
            menu.Items.Add(ai);
            ToolStripMenuItem settings = new ToolStripMenuItem("설정·사용법…", null, delegate { ShowSettings(); });
            settings.Font = App.BoldFont;
            menu.Items.Add(settings);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("끝내기", null, delegate { Quit(); }));

            tray = new NotifyIcon { Icon = App.LoadIcon(new Size(16, 16)) ?? App.AppIcon, Text = "wezoom", ContextMenuStrip = menu, Visible = !App.IsTest };
            tray.DoubleClick += delegate { ShowSettings(); };

            string failed = RegisterHotkeys();
            AutoRun.Apply(St.AutoStart);
            StartApi();

            if (!App.IsTest && (!startHidden || !St.FirstRunDone))
            {
                St.FirstRunDone = true;
                St.Save();
                ShowSettings();
            }
            if (failed != null) tray.ShowBalloonTip(6000, "wezoom", failed + " 설정에서 다른 키로 바꿔 주세요.", ToolTipIcon.Warning);
            else if (!St.TrayTipShown && !App.IsTest)
            {
                St.TrayTipShown = true;
                St.Save();
                tray.ShowBalloonTip(5000, "wezoom이 켜져 있어요", HotkeyKeys.Text(St.HkZoom) + " 확대 · " + HotkeyKeys.Text(St.HkDraw) + " 그리기. 아이콘을 두 번 누르면 설정이 열려요.", ToolTipIcon.Info);
            }
        }

        // 트레이 메뉴에서 고르면 메뉴가 닫히고 화면이 다시 그려진 뒤에 찍는다
        void BeginStart(int id)
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 250 };
            t.Tick += delegate { t.Stop(); t.Dispose(); OnHotkey(id); };
            t.Start();
        }

        public string RegisterHotkeys()
        {
            if (App.IsTest) return null;   // 시험은 단축키를 등록하지 않는다(떠 있는 설치판과 겹치지 않게)
            for (int id = IdZoom; id <= IdLive; id++) Native.UnregisterHotKey(win.Handle, id);
            List<string> fails = new List<string>();
            Keys[] keys = { St.HkZoom, St.HkDraw, St.HkBreak, St.HkLive };
            for (int i = 0; i < 4; i++)
            {
                if (keys[i] == Keys.None) continue;
                if (!Native.RegisterHotKey(win.Handle, IdZoom + i, HotkeyKeys.Mods(keys[i]), (uint)(keys[i] & Keys.KeyCode)))
                    fails.Add(HotkeyKeys.Text(keys[i]));
            }
            miZoom.ShortcutKeyDisplayString = HotkeyKeys.Text(St.HkZoom);
            miDraw.ShortcutKeyDisplayString = HotkeyKeys.Text(St.HkDraw);
            miBreak.ShortcutKeyDisplayString = HotkeyKeys.Text(St.HkBreak);
            miLive.ShortcutKeyDisplayString = HotkeyKeys.Text(St.HkLive);
            if (fails.Count == 0) return null;
            Log.Write("단축키 등록 실패: " + string.Join(", ", fails.ToArray()));
            return string.Join(", ", fails.ToArray()) + "를 다른 프로그램(ZoomIt 등)이 쓰고 있어요.";
        }

        public void OnHotkey(int id)
        {
            try
            {
                switch (id)
                {
                    case IdZoom:
                        if (brk != null) return;
                        if (overlay != null) { overlay.HotkeyZoom(); return; }
                        if (live != null) { live.Close(); }
                        StartZoom();
                        break;
                    case IdDraw:
                        if (brk != null) return;
                        if (overlay != null) { overlay.HotkeyDraw(); return; }
                        StartDraw();
                        break;
                    case IdBreak:
                        if (brk != null) { brk.Close(); return; }
                        if (overlay != null) overlay.ForceClose();
                        if (live != null) live.Close();
                        StartBreak();
                        break;
                    case IdLive:
                        if (overlay != null || brk != null) return;
                        if (live != null) { live.ZoomOutAndClose(); return; }
                        StartLive();
                        break;
                    case IdLiveIn: if (live != null) live.Step(1); break;
                    case IdLiveOut: if (live != null) live.Step(-1); break;
                }
            }
            catch (Exception ex)
            {
                Log.Write("기능 실행 실패(" + id + "): " + ex);
                tray.ShowBalloonTip(4000, "wezoom", "화면을 준비하지 못했어요: " + ex.Message, ToolTipIcon.Error);
            }
        }

        // 커서가 있는 모니터(실제 픽셀). 시험은 WEZOOM_TEST_MONITOR="x,y,w,h"로 정할 수 있다.
        static Rectangle MonitorAtCursor() { return MonitorAtCursor(Native.CursorPos()); }

        static Rectangle MonitorAtCursor(Point cursor)
        {
            if (App.IsTest)
            {
                string t = Environment.GetEnvironmentVariable("WEZOOM_TEST_MONITOR");
                if (!string.IsNullOrEmpty(t))
                {
                    string[] p = t.Split(',');
                    if (p.Length == 4) return new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                }
            }
            return Screen.FromPoint(cursor).Bounds;
        }

        static Dib Capture(Rectangle mon)
        {
            if (App.IsTest)
            {
                string img = Environment.GetEnvironmentVariable("WEZOOM_TEST_IMAGE");
                if (!string.IsNullOrEmpty(img) && File.Exists(img))
                    using (Image i = Image.FromFile(img)) return Dib.FromImage(i, mon.Width, mon.Height);
            }
            return Dib.CaptureScreen(mon);
        }

        void ShowFront(Form f)
        {
            // 글자 모드의 한/영: 지난번 글자 모드에서 쓴 상태(설정에 기억). 처음이면 한국어 자판일 때 한글.
            // 다른 프로그램의 입력기에 상태를 묻는 방법(WM_IME_CONTROL)은 그 직후 그 창이 포커스를 되찾아 가서 쓰지 않는다.
            Overlay ov = f as Overlay;
            if (ov != null)
            {
                string forced = App.IsTest ? Environment.GetEnvironmentVariable("WEZOOM_TEST_HANGUL") : null;
                if (!string.IsNullOrEmpty(forced)) ov.Hangul = forced == "1";
                else if (St.TextHangul >= 0) ov.Hangul = St.TextHangul == 1;
                else ov.Hangul = ((long)Native.GetKeyboardLayout(0) & 0xFFFF) == 0x0412;
            }
            f.Show();
            f.Activate();
            Native.BringToFront(f.Handle);
        }

        void StartZoom()
        {
            Rectangle mon = MonitorAtCursor();
            overlay = new Overlay(this, mon, Capture(mon), false);
            ShowFront(overlay);
        }

        void StartDraw()
        {
            if (live != null)
            {
                // 라이브 확대 화면(우리 창 포함)을 그대로 얼려서 그 위에 그린다
                live.Pause();
                overlay = new Overlay(this, live.Mon, Dib.CaptureScreen(live.Mon), true) { FromLive = true };
            }
            else
            {
                Rectangle mon = MonitorAtCursor();
                overlay = new Overlay(this, mon, Capture(mon), true);
            }
            ShowFront(overlay);
        }

        void StartBreak()
        {
            Rectangle mon = MonitorAtCursor();
            brk = new BreakTimer(this, mon, Capture(mon));
            ShowFront(brk);
        }

        void StartLive()
        {
            Rectangle mon = MonitorAtCursor();
            live = new LiveZoom(this, mon);
            live.CreateControl();
            IntPtr h = live.Handle;
            if (!live.Ok)
            {
                live.Close();
                live = null;
                tray.ShowBalloonTip(5000, "wezoom", "이 PC에서는 라이브 확대를 쓸 수 없어요(Windows 돋보기 기능을 준비하지 못했어요).", ToolTipIcon.Warning);
                return;
            }
            live.Show();
            Native.RegisterHotKey(win.Handle, IdLiveIn, Native.MOD_CONTROL | Native.MOD_NOREPEAT, (uint)Keys.Up);
            Native.RegisterHotKey(win.Handle, IdLiveOut, Native.MOD_CONTROL | Native.MOD_NOREPEAT, (uint)Keys.Down);
        }

        public void OverlayClosed(Overlay ov)
        {
            if (ov.Hangul.HasValue) { St.TextHangul = ov.Hangul.Value ? 1 : 0; St.Save(); }
            if (overlay == ov) overlay = null;
            if (ov.FromLive && live != null) live.Resume();
        }

        public void BreakClosed(BreakTimer b) { if (brk == b) brk = null; }

        public void LiveClosed(LiveZoom l)
        {
            if (live != l) return;
            live = null;
            Native.UnregisterHotKey(win.Handle, IdLiveIn);
            Native.UnregisterHotKey(win.Handle, IdLiveOut);
        }

        // AI 연결 메뉴: which = code | desktop | off. 끝나면 done(안내 글)을 화면 스레드에서 부른다.
        public void ConnectAi(string which, Action<string> done)
        {
            string exe = Application.ExecutablePath;
            Task.Factory.StartNew(delegate
            {
                AiResult r;
                if (which == "code") r = AiConnect.ConnectCode(exe, null);
                else if (which == "desktop") r = AiConnect.ConnectDesktop(exe, AiConnect.DesktopPaths());
                else
                {
                    AiResult a = AiConnect.DisconnectCode(null);
                    AiResult b = AiConnect.DisconnectDesktop(AiConnect.DesktopPaths());
                    r = new AiResult { Ok = a.Ok || b.Ok, Message = (a.Ok || b.Ok) ? (a.Ok ? a.Message + " " : "") + (b.Ok ? b.Message : "") : "연결돼 있는 곳이 없어요." };
                }
                invoker.BeginInvoke(new Action(delegate
                {
                    if (!string.IsNullOrEmpty(r.ClipboardText))
                        try { Clipboard.SetText(r.ClipboardText); } catch (Exception ex) { Log.Write("클립보드 실패: " + ex.Message); }
                    Notify(r.Message, !r.Ok);
                    if (done != null) done(r.Message);
                }));
            });
        }

        public void ShowSettings()
        {
            if (settingsForm == null || settingsForm.IsDisposed) settingsForm = new SettingsForm(this);
            settingsForm.Show();
            if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
            settingsForm.Activate();
        }

        public void SettingsClosed() { settingsForm = null; }

        public void Quit()
        {
            if (overlay != null) overlay.ForceClose();
            if (brk != null) brk.Close();
            if (live != null) live.Close();
            if (settingsForm != null) settingsForm.Close();
            StopApi();
            for (int id = IdZoom; id <= IdLiveOut; id++) Native.UnregisterHotKey(win.Handle, id);
            tray.Visible = false;
            tray.Dispose();
            St.Save();
            win.DestroyHandle();
            ExitThread();
        }

        // 시험용(WEZOOM_DATA를 준 경우만): 1 확대 · 2 그리기 · 3 휴식 · 4 라이브 · 5 화면 찍어 두기 · 7 키 보내기 · 9 모두 닫기 · 10 끝내기
        public void Test(int cmd, long arg)
        {
            switch (cmd)
            {
                case 1: case 2: case 3: case 4: OnHotkey(cmd); break;
                case 5:
                    try
                    {
                        Rectangle mon = MonitorAtCursor();
                        using (Dib d = Dib.CaptureScreen(mon))
                        using (Bitmap b = d.ToBitmap())
                            b.Save(Path.Combine(App.DataDir, "shot-" + (++testShot) + ".png"), ImageFormat.Png);
                        File.AppendAllText(Path.Combine(App.DataDir, "state.txt"), testShot + " overlay=" + (overlay != null ? overlay.Mode + "/" + App.Num(overlay.ZoomLevel) + "/typing=" + overlay.Typing + "/shapes=" + overlay.ShapeCount : "none") +
                            " live=" + (live != null ? App.Num(live.ZoomLevel) : "none") + " break=" + (brk != null) + Environment.NewLine);
                    }
                    catch (Exception ex) { Log.Write("시험 찍기 실패: " + ex.Message); }
                    break;
                case 7: if (overlay != null) overlay.HandleKey((Keys)arg); break;
                case 9:
                    if (overlay != null) overlay.ForceClose();
                    if (brk != null) brk.Close();
                    if (live != null) live.Close();
                    break;
                case 10: Quit(); break;
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length >= 1 && string.Equals(args[0], "--mcp", StringComparison.OrdinalIgnoreCase))
                return McpServer.Run();   // AI 연결: 표준 입출력 MCP 서버(창·콘솔 없음)

            foreach (string a in args)
                if (string.Equals(a, "-uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    Install.Uninstall();
                    return 0;
                }

            if (args.Length >= 2 && args[0] == "-selftest")
            {
                Native.UseDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return SelfTest.Run(args[1]);
            }

            bool first;
            using (Mutex mtx = new Mutex(true, App.IsTestEnv() ? "wezoom_single_instance_test_v1" : "wezoom_single_instance_v1", out first))
            {
                if (!first)
                {
                    // AI 연결(--mcp)이 앱을 켜려다 이미 떠 있으면 설정 창을 띄우지 않고 조용히 돌아간다
                    bool quiet = false;
                    foreach (string a in args) if (string.Equals(a, "-tray", StringComparison.OrdinalIgnoreCase)) quiet = true;
                    if (quiet) return 0;
                    Native.AllowSetForegroundWindow(-1);
                    Native.PostMessage(Native.HWND_BROADCAST, Native.WM_WEZOOM_SHOW, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                Native.UseDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                App.Init();
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs te) { Log.Write("오류: " + te.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ue) { Log.Write("치명적 오류: " + ue.ExceptionObject); };

                bool startHidden = false;
                foreach (string a in args)
                    if (string.Equals(a, "-tray", StringComparison.OrdinalIgnoreCase)) startHidden = true;

                Application.Run(new Controller(startHidden));
                GC.KeepAlive(mtx);
            }
            return 0;
        }
    }
}
