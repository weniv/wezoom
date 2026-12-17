// wezoom — 화면 확대·그리기 (발표·강의 녹화를 돕는 도구)
//
// Ctrl+1 확대, Ctrl+2 그리기(T 글자), Ctrl+3 휴식 타이머, Ctrl+4 라이브 확대. 알림 영역(트레이)에 머문다.
//
// 녹화할 때 어긋나지 않게 하는 원칙
//  - 확대 화면은 "커서 고정" 비례 확대로 그린다: 원점 = 커서 × (1 − 1/배율).
//    그러면 확대 화면에서 실제 커서 아래에 보이는 내용 = 확대 전 그 자리의 내용이 늘 같아서,
//    녹화 프로그램이 실제 커서 위치에 그리는 강조·클릭 효과가 확대 화면의 내용과 정확히 겹친다.
//    확대·축소 애니메이션 중에도, 그리기로 넘어갈 때도 같다.
//  - 시스템 커서를 숨기고 가짜 커서를 그리지 않는다. 진짜 커서를 그대로 쓰고(그리기 때는 펜 모양 커서),
//    녹화 프로그램이 보는 커서 = 화면의 커서.
//  - 정지 확대·그리기 창은 보통의(레이어드가 아닌) 불투명 창이라 GDI·DXGI·WGC 어느 방식의 녹화에도 찍힌다.
//  - 모든 좌표는 실제 픽셀(모니터별 DPI 인식 v2). 배율 150% 화면에서도 어긋나지 않는다.
//  - Windows 돋보기의 전체 화면 변환(MagSetFullscreenTransform)은 쓰지 않는다. 그것은 커서와 입력 좌표를
//    바꿔서 녹화 프로그램이 보는 커서 위치와 화면이 달라진다. 라이브 확대도 창 안의 돋보기 컨트롤로 그린다.
//
// 빌드: 빌드.bat (윈도우 내장 csc.exe, .NET Framework 4.x, C# 5 문법)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("wezoom")]
[assembly: AssemblyDescription("wezoom - 화면 확대·그리기")]
[assembly: AssemblyCompany("WENIV Corp.")]
[assembly: AssemblyProduct("wezoom")]
[assembly: AssemblyCopyright("Copyright (c) 2026 WENIV Corp.")]
[assembly: AssemblyVersion("0.2.1.0")]
[assembly: AssemblyFileVersion("0.2.1.0")]
[assembly: AssemblyInformationalVersion("0.2.1")]

namespace WeZoom
{
    public static class App
    {
        public const string Name = "wezoom";
        public const string Version = "0.2.1";

        public static string DataDir, SettingsPath, LogPath, ExeDir, FontDir, LicenseDir;
        public static bool KeyLog = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEZOOM_KEYLOG"));   // 키·입력기 메시지를 log.txt에(문제 찾기용)
        public static bool IsTest;   // WEZOOM_DATA로 시험 폴더를 줬다 (자동 실행 등록을 건드리지 않는다)
        public static float Scale = 1f;
        public static Font UiFont, SmallFont, BoldFont, TitleFont;
        public static Icon AppIcon;

        public static readonly Color Accent = Color.FromArgb(46, 111, 242);
        public static readonly Color AccentSoft = Color.FromArgb(232, 240, 254);
        public static readonly Color Line = Color.FromArgb(222, 225, 230);
        public static readonly Color Ink = Color.FromArgb(30, 34, 40);
        public static readonly Color InkSub = Color.FromArgb(112, 118, 128);
        public static readonly Color Warn = Color.FromArgb(196, 64, 48);

        public static int S(float v) { return (int)Math.Round(v * Scale); }

        public static bool IsTestEnv() { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEZOOM_DATA")); }

        public static void Init()
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
            string testDir = Environment.GetEnvironmentVariable("WEZOOM_DATA");
            IsTest = !string.IsNullOrEmpty(testDir);
            if (IsTest) DataDir = testDir;
            Directory.CreateDirectory(DataDir);
            SettingsPath = Path.Combine(DataDir, "settings.ini");
            LogPath = Path.Combine(DataDir, "log.txt");
            ExeDir = Path.GetDirectoryName(Application.ExecutablePath);
            FontDir = Path.Combine(ExeDir, "fonts");
            LicenseDir = Path.Combine(ExeDir, "licenses");

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = Math.Max(1f, g.DpiX / 96f);

            string family = Fonts.FirstInstalled("Pretendard", "Pretendard Variable", "Malgun Gothic");
            UiFont = new Font(family, 9.5f);
            SmallFont = new Font(family, 8.5f);
            BoldFont = new Font(family, 9.5f, FontStyle.Bold);
            TitleFont = new Font(family, 15f, FontStyle.Bold);
            AppIcon = LoadIcon(Size.Empty) ?? SystemIcons.Application;
        }

        public static Icon LoadIcon(Size size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("wezoom.ico"))
                {
                    if (s == null) return null;
                    return size.IsEmpty ? new Icon(s) : new Icon(s, size);
                }
            }
            catch { return null; }
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static string Num(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
    }

    public static class Log
    {
        static readonly object gate = new object();

        public static void Write(string msg)
        {
            try
            {
                lock (gate)
                {
                    FileInfo fi = new FileInfo(App.LogPath);
                    if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                    File.AppendAllText(App.LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    // ---------------- Win32 ----------------

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

        [StructLayout(LayoutKind.Sequential)]
        public struct CANDIDATEFORM { public int dwIndex, dwStyle; public POINT ptCurrentPos; public RECT rcArea; }

        [StructLayout(LayoutKind.Sequential)]
        public struct COMPOSITIONFORM { public int dwStyle; public POINT ptCurrentPos; public RECT rcArea; }

        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string message);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("user32.dll")] public static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll", EntryPoint = "ClipCursor")] public static extern bool ClipCursorNone(IntPtr zero);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO ii);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr len);

        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, IntPtr bits);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern int GetGlyphIndices(IntPtr hdc, string s, int n, [Out] ushort[] idx, int flags);

        [DllImport("imm32.dll")] public static extern IntPtr ImmGetContext(IntPtr hwnd);
        [DllImport("imm32.dll")] public static extern bool ImmReleaseContext(IntPtr hwnd, IntPtr himc);
        [DllImport("imm32.dll", CharSet = CharSet.Unicode)] public static extern int ImmGetCompositionStringW(IntPtr himc, int index, byte[] buf, int len);
        [DllImport("imm32.dll")] public static extern IntPtr ImmAssociateContext(IntPtr hwnd, IntPtr himc);
        [DllImport("imm32.dll")] public static extern bool ImmAssociateContextEx(IntPtr hwnd, IntPtr himc, int flags);
        [DllImport("imm32.dll")] public static extern bool ImmSetCandidateWindow(IntPtr himc, ref CANDIDATEFORM cf);
        [DllImport("imm32.dll")] public static extern bool ImmSetCompositionWindow(IntPtr himc, ref COMPOSITIONFORM cf);
        [DllImport("imm32.dll")] public static extern bool ImmNotifyIME(IntPtr himc, int action, int index, int value);
        [DllImport("imm32.dll")] public static extern int ImmGetVirtualKey(IntPtr hwnd);
        [DllImport("imm32.dll")] public static extern IntPtr ImmGetDefaultIMEWnd(IntPtr hwnd);
        [DllImport("imm32.dll")] public static extern bool ImmGetConversionStatus(IntPtr himc, out int conv, out int sentence);
        [DllImport("imm32.dll")] public static extern bool ImmSetConversionStatus(IntPtr himc, int conv, int sentence);
        [DllImport("imm32.dll")] public static extern bool ImmSetOpenStatus(IntPtr himc, bool open);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint threadId);
        public const int IME_CMODE_NATIVE = 0x1;
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        // 단축키로 띄운 창을 앞으로. 보통은 SetForegroundWindow로 되지만, 막히면 앞 창의 입력에 잠깐 붙어서 가져온다.
        public static void BringToFront(IntPtr hwnd)
        {
            SetForegroundWindow(hwnd);
            if (GetForegroundWindow() == hwnd) return;
            uint pid;
            uint other = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
            if (other == 0 || other == me) return;
            AttachThreadInput(me, other, true);
            try { BringWindowToTop(hwnd); SetForegroundWindow(hwnd); }
            finally { AttachThreadInput(me, other, false); }
        }


        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);

        public const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const int WM_HOTKEY = 0x0312, WM_DPICHANGED = 0x02E0;
        public const int WM_IME_SETCONTEXT = 0x0281, WM_IME_STARTCOMPOSITION = 0x010D, WM_IME_ENDCOMPOSITION = 0x010E,
                         WM_IME_COMPOSITION = 0x010F, WM_IME_CHAR = 0x0286;
        public const int GCS_COMPSTR = 0x0008, GCS_RESULTSTR = 0x0800;
        public const int ISC_SHOWUICOMPOSITIONWINDOW = unchecked((int)0x80000000);
        public const int IACE_DEFAULT = 0x0010, NI_COMPOSITIONSTR = 0x0015, CPS_COMPLETE = 0x0001;
        public const int CFS_POINT = 0x0002, CFS_CANDIDATEPOS = 0x0040;
        public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
        public const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000;
        public const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        // 모니터마다 배율이 달라도 좌표가 실제 픽셀과 맞도록 모니터별 DPI 인식(v2)을 켠다
        public static void UseDpiAwareness()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) { }
            try { SetProcessDPIAware(); } catch { }
        }

        // 창이 뜨고 사라질 때의 Windows 애니메이션을 끈다(얼린 화면이 바로 뜨고 바로 사라지게)
        public static void NoTransitions(IntPtr hwnd)
        {
            try { int on = 1; DwmSetWindowAttribute(hwnd, 3, ref on, 4); } catch { }
        }

        public static Point CursorPos()
        {
            POINT p;
            if (GetCursorPos(out p)) return new Point(p.X, p.Y);
            return Cursor.Position;
        }

        public static float DpiScaleAt(Point pt)
        {
            try
            {
                POINT p; p.X = pt.X; p.Y = pt.Y;
                IntPtr mon = MonitorFromPoint(p, 2);
                uint dx, dy;
                if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) return dx / 96f;
            }
            catch { }
            return App.Scale;
        }

        public static void Clip(Rectangle r)
        {
            RECT rc; rc.Left = r.Left; rc.Top = r.Top; rc.Right = r.Right; rc.Bottom = r.Bottom;
            ClipCursor(ref rc);
        }

        public static void Unclip() { ClipCursorNone(IntPtr.Zero); }

        static uint showMsg, exitMsg, testMsg;
        // 두 번째로 실행된 wezoom이 떠 있는 wezoom에게 "설정 창을 보여라"
        public static uint WM_WEZOOM_SHOW { get { if (showMsg == 0) showMsg = RegisterWindowMessage("wezoom_show_window_v1"); return showMsg; } }
        // 설치·지우기 때 떠 있는 wezoom에게 "끝내라"
        public static uint WM_WEZOOM_EXIT { get { if (exitMsg == 0) exitMsg = RegisterWindowMessage("wezoom_exit_v1"); return exitMsg; } }
        // 시험(WEZOOM_DATA를 준 경우만): 단축키를 누르지 않고 기능을 띄운다
        public static uint WM_WEZOOM_TEST { get { if (testMsg == 0) testMsg = RegisterWindowMessage("wezoom_test_v1"); return testMsg; } }
    }

    // ---------------- 설정 ----------------

    public class Settings
    {
        public Keys HkZoom = Keys.Control | Keys.D1;
        public Keys HkDraw = Keys.Control | Keys.D2;
        public Keys HkBreak = Keys.Control | Keys.D3;
        public Keys HkLive = Keys.Control | Keys.D4;

        public double ZoomLevel = 2.0;        // 처음 배율
        public double LastZoom = 0;           // 마지막으로 쓴 배율(기억하기를 켜면 다음 확대에 쓴다)
        public bool RememberZoom = true;
        public bool Animate = true;
        public bool Smooth = true;            // 부드럽게(쌍선형). 끄면 픽셀이 또렷하게(최근접)

        public int PenColor = 0;              // Ink.Colors 순서: 빨강·초록·파랑·주황·노랑·분홍
        public float PenWidth = 5;            // 100% 화면 기준 픽셀
        public string FontKey = "NanumSquare Neo Bold";
        public string Favorites = "NanumSquare Neo Bold|Nanum Pen|Paperlogy 7 Bold|NanumMyeongjo|D2Coding";
        public float FontSize = 40;           // 100% 화면 기준 픽셀
        public bool FontBold = false;
        public int TextHangul = -1;           // 글자 모드의 한/영(1 한글, 0 영문, -1 아직 모름)
        public bool TextOutline = false;      // 글자에 얇은 테두리를 둘러 어떤 배경에서도 잘 보이게

        public int BreakMinutes = 10;
        public int BreakBack = 0;             // 0 화면 어둡게, 1 검은 화면, 2 흰 화면
        public bool BreakSound = false;

        public bool ShowToasts = true;        // 화면 안내(글꼴 바꿈·복사함 등)
        public bool AutoStart = true;
        public bool TrayTipShown = false;
        public bool FirstRunDone = false;
        public string SaveDir = "";

        public List<string> FavoriteList()
        {
            List<string> list = new List<string>();
            foreach (string s in (Favorites ?? "").Split('|'))
                if (s.Trim().Length > 0 && !list.Contains(s.Trim())) list.Add(s.Trim());
            return list;
        }

        public void SetFavorites(List<string> list) { Favorites = string.Join("|", list.ToArray()); }

        static bool B(string v) { return v == "1"; }
        static string B(bool v) { return v ? "1" : "0"; }
        static double D(string v, double def) { double d; return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def; }
        static int I(string v, int def) { int i; return int.TryParse(v, out i) ? i : def; }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(App.SettingsPath)) return s;
                foreach (string line in File.ReadAllLines(App.SettingsPath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    Keys hk;
                    switch (k)
                    {
                        case "HkZoom": hk = HotkeyKeys.ParseSetting(v, s.HkZoom); s.HkZoom = hk; break;
                        case "HkDraw": hk = HotkeyKeys.ParseSetting(v, s.HkDraw); s.HkDraw = hk; break;
                        case "HkBreak": hk = HotkeyKeys.ParseSetting(v, s.HkBreak); s.HkBreak = hk; break;
                        case "HkLive": hk = HotkeyKeys.ParseSetting(v, s.HkLive); s.HkLive = hk; break;
                        case "ZoomLevel": s.ZoomLevel = Math.Max(1.25, Math.Min(8, D(v, 2))); break;
                        case "LastZoom": s.LastZoom = Math.Max(0, Math.Min(32, D(v, 0))); break;
                        case "RememberZoom": s.RememberZoom = B(v); break;
                        case "Animate": s.Animate = B(v); break;
                        case "Smooth": s.Smooth = B(v); break;
                        case "PenColor": s.PenColor = Math.Max(0, Math.Min(Ink.Colors.Length - 1, I(v, 0))); break;
                        case "PenWidth": s.PenWidth = (float)Math.Max(1, Math.Min(60, D(v, 5))); break;
                        case "FontKey": if (v.Length > 0) s.FontKey = v; break;
                        case "Favorites": s.Favorites = v; break;
                        case "FontSize": s.FontSize = (float)Math.Max(8, Math.Min(300, D(v, 40))); break;
                        case "FontBold": s.FontBold = B(v); break;
                        case "TextOutline": s.TextOutline = B(v); break;
                        case "TextHangul": s.TextHangul = Math.Max(-1, Math.Min(1, I(v, -1))); break;
                        case "BreakMinutes": s.BreakMinutes = Math.Max(1, Math.Min(180, I(v, 10))); break;
                        case "BreakBack": s.BreakBack = Math.Max(0, Math.Min(2, I(v, 0))); break;
                        case "BreakSound": s.BreakSound = B(v); break;
                        case "ShowToasts": s.ShowToasts = B(v); break;
                        case "AutoStart": s.AutoStart = B(v); break;
                        case "TrayTipShown": s.TrayTipShown = B(v); break;
                        case "FirstRunDone": s.FirstRunDone = B(v); break;
                        case "SaveDir": s.SaveDir = v; break;
                    }
                }
            }
            catch (Exception ex) { Log.Write("설정 읽기 실패: " + ex.Message); }
            return s;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("HkZoom=" + HotkeyKeys.Text(HkZoom));
                sb.AppendLine("HkDraw=" + HotkeyKeys.Text(HkDraw));
                sb.AppendLine("HkBreak=" + HotkeyKeys.Text(HkBreak));
                sb.AppendLine("HkLive=" + HotkeyKeys.Text(HkLive));
                sb.AppendLine("ZoomLevel=" + App.Num(ZoomLevel));
                sb.AppendLine("LastZoom=" + App.Num(LastZoom));
                sb.AppendLine("RememberZoom=" + B(RememberZoom));
                sb.AppendLine("Animate=" + B(Animate));
                sb.AppendLine("Smooth=" + B(Smooth));
                sb.AppendLine("PenColor=" + PenColor);
                sb.AppendLine("PenWidth=" + App.Num(PenWidth));
                sb.AppendLine("FontKey=" + FontKey);
                sb.AppendLine("Favorites=" + Favorites);
                sb.AppendLine("FontSize=" + App.Num(FontSize));
                sb.AppendLine("FontBold=" + B(FontBold));
                sb.AppendLine("TextOutline=" + B(TextOutline));
                sb.AppendLine("TextHangul=" + TextHangul);
                sb.AppendLine("BreakMinutes=" + BreakMinutes);
                sb.AppendLine("BreakBack=" + BreakBack);
                sb.AppendLine("BreakSound=" + B(BreakSound));
                sb.AppendLine("ShowToasts=" + B(ShowToasts));
                sb.AppendLine("AutoStart=" + B(AutoStart));
                sb.AppendLine("TrayTipShown=" + B(TrayTipShown));
                sb.AppendLine("FirstRunDone=" + B(FirstRunDone));
                sb.AppendLine("SaveDir=" + SaveDir);
                File.WriteAllText(App.SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex) { Log.Write("설정 저장 실패: " + ex.Message); }
        }
    }

    public static class AutoRun
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static void Apply(bool on)
        {
            if (App.IsTest) return;   // 시험은 설치판의 자동 실행 값을 바꾸지 않는다
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(App.Name, "\"" + Application.ExecutablePath + "\" -tray");
                    else if (k.GetValue(App.Name) != null) k.DeleteValue(App.Name, false);
                }
            }
            catch (Exception ex) { Log.Write("자동 실행 설정 실패: " + ex.Message); }
        }
    }

    // ---------------- 단축키 ----------------

    // settings.ini에 "Ctrl+1"처럼 적는다. "끔"이면 그 기능의 단축키를 쓰지 않는다.
    public static class HotkeyKeys
    {
        static readonly Keys[] Named = { Keys.PrintScreen, Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Pause, Keys.Scroll };
        static readonly string[] Names = { "PrtScn", "Insert", "Delete", "Home", "End", "PageUp", "PageDown", "Pause", "ScrollLock" };

        static string KeyName(Keys k)
        {
            if (k >= Keys.A && k <= Keys.Z) return ((char)('A' + (k - Keys.A))).ToString();
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            if (k >= Keys.F1 && k <= Keys.F24) return "F" + (1 + (k - Keys.F1));
            int i = Array.IndexOf(Named, k);
            return i >= 0 ? Names[i] : null;
        }

        public static string Text(Keys k)
        {
            if (k == Keys.None) return "끔";
            string name = KeyName(k & Keys.KeyCode);
            if (name == null) return "";
            string s = "";
            if ((k & Keys.Control) != 0) s += "Ctrl+";
            if ((k & Keys.Alt) != 0) s += "Alt+";
            if ((k & Keys.Shift) != 0) s += "Shift+";
            return s + name;
        }

        public static Keys ParseSetting(string text, Keys def)
        {
            if (text == "끔" || text.Equals("off", StringComparison.OrdinalIgnoreCase)) return Keys.None;
            Keys k = Parse(text);
            return k == Keys.None ? def : k;
        }

        public static Keys Parse(string text)
        {
            Keys k = Keys.None;
            foreach (string raw in (text ?? "").Split('+'))
            {
                string p = raw.Trim();
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) k |= Keys.Control;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) k |= Keys.Alt;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) k |= Keys.Shift;
                else
                {
                    Keys found = Keys.None;
                    for (Keys c = Keys.A; c <= Keys.Z && found == Keys.None; c++) if (KeyName(c) == p.ToUpperInvariant()) found = c;
                    for (Keys c = Keys.D0; c <= Keys.D9 && found == Keys.None; c++) if (KeyName(c) == p) found = c;
                    for (Keys c = Keys.F1; c <= Keys.F24 && found == Keys.None; c++) if (KeyName(c) == p.ToUpperInvariant()) found = c;
                    int i = Array.IndexOf(Names, p);
                    if (found == Keys.None && i >= 0) found = Named[i];
                    if (found == Keys.None || (k & Keys.KeyCode) != Keys.None) return Keys.None;
                    k |= found;
                }
            }
            return Problem(k) == null ? k : Keys.None;
        }

        // 다른 프로그램이 늘 쓰는 기본 단축키(Ctrl+C 등)는 전역으로 잡으면 모든 프로그램에서 막히니 거절한다.
        // Ctrl+숫자는 기본값이라 허용한다.
        static readonly Keys[] Common = { Keys.A, Keys.C, Keys.V, Keys.X, Keys.Z, Keys.Y, Keys.S, Keys.F, Keys.P, Keys.N, Keys.O, Keys.W, Keys.T };

        // 쓸 수 없는 조합이면 그 이유, 쓸 수 있으면 null
        public static string Problem(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            if (KeyName(key) == null) return "글자·숫자·F1~F24·PrtScn 같은 키를 함께 눌러 주세요.";
            bool ctrl = (k & Keys.Control) != 0, alt = (k & Keys.Alt) != 0, shift = (k & Keys.Shift) != 0;
            int mods = (ctrl ? 1 : 0) + (alt ? 1 : 0) + (shift ? 1 : 0);
            if (key == Keys.PrintScreen || key == Keys.Pause || key == Keys.Scroll) return null;
            if (key >= Keys.F1 && key <= Keys.F24)
            {
                if (key == Keys.F4 && alt && mods == 1) return "Alt+F4는 창을 닫는 키라 쓸 수 없어요.";
                return null;
            }
            if (!ctrl && !alt) return "Ctrl이나 Alt를 함께 눌러 주세요.";
            if (key == Keys.Delete && ctrl && alt) return "Ctrl+Alt+Delete는 Windows가 쓰는 키라 쓸 수 없어요.";
            if (ctrl && mods == 1 && Array.IndexOf(Common, key) >= 0)
                return HotkeyKeys.Text(k) + "는 다른 프로그램이 늘 쓰는 키라 쓸 수 없어요. Shift나 Alt를 더해 주세요.";
            return null;
        }

        public static uint Mods(Keys k)
        {
            uint m = Native.MOD_NOREPEAT;
            if ((k & Keys.Control) != 0) m |= Native.MOD_CONTROL;
            if ((k & Keys.Alt) != 0) m |= Native.MOD_ALT;
            if ((k & Keys.Shift) != 0) m |= Native.MOD_SHIFT;
            return m;
        }
    }

    // ---------------- 글꼴 ----------------

    public class FontEntry
    {
        public string Key;          // 영어 이름(설정 파일에 적는 값, 언어와 상관없이 같다)
        public string Display;      // 화면에 보이는 이름(한국어 이름이 있으면 한국어)
        public FontFamily Family;
        public bool Bundled;        // wezoom에 함께 들어 있는 무료 글꼴
        public bool Korean;         // 한글 글자가 있다
        public override string ToString() { return Display; }
    }

    // wezoom 폴더의 fonts\*.ttf(모두 OFL 무료 글꼴)와 이 PC에 설치된 글꼴을 함께 쓴다
    public static class Fonts
    {
        static readonly List<PrivateFontCollection> collections = new List<PrivateFontCollection>();
        static List<FontEntry> bundled, installed;

        public static string FirstInstalled(params string[] names)
        {
            using (InstalledFontCollection fc = new InstalledFontCollection())
            {
                FontFamily[] all = fc.Families;
                foreach (string n in names)
                    foreach (FontFamily f in all)
                        if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(SafeName(f, 1033), n, StringComparison.OrdinalIgnoreCase)) return f.Name;
            }
            return names[names.Length - 1];
        }

        static string SafeName(FontFamily f, int lang)
        {
            try { return f.GetName(lang); } catch { return f.Name; }
        }

        public static List<FontEntry> Bundled
        {
            get
            {
                if (bundled != null) return bundled;
                bundled = new List<FontEntry>();
                try
                {
                    // exe 안에 넣어 둔 글꼴(빌드.bat의 /resource:fonts\*.ttf)을 설정 폴더의 fonts에 풀어 파일로 읽는다.
                    // 메모리 글꼴(AddMemoryFont)은 가끔 일부 글꼴이 목록에서 빠져서 쓰지 않는다. 글꼴마다 따로 모은다.
                    List<string> files = new List<string>();
                    Assembly asm = Assembly.GetExecutingAssembly();
                    string cache = Path.Combine(App.DataDir, "fonts");
                    foreach (string r in asm.GetManifestResourceNames())
                    {
                        if (!r.StartsWith("font.", StringComparison.OrdinalIgnoreCase)) continue;
                        string path = Path.Combine(cache, r.Substring(5));
                        try
                        {
                            using (Stream st = asm.GetManifestResourceStream(r))
                            {
                                FileInfo fi = new FileInfo(path);
                                if (!fi.Exists || fi.Length != st.Length)
                                {
                                    Directory.CreateDirectory(cache);
                                    string tmp = path + ".tmp";
                                    using (FileStream fs = File.Create(tmp)) st.CopyTo(fs);
                                    if (File.Exists(path)) File.Delete(path);
                                    File.Move(tmp, path);
                                }
                                files.Add(path);
                            }
                        }
                        catch (Exception ex)
                        {
                            // 다른 wezoom이 같은 파일을 쓰고 있으면 바꾸지 못한다. 있던 파일을 그대로 쓴다.
                            Log.Write("글꼴 풀기 실패: " + r + " " + ex.Message);
                            if (File.Exists(path)) files.Add(path);
                        }
                    }
                    if (files.Count == 0 && Directory.Exists(App.FontDir)) files.AddRange(Directory.GetFiles(App.FontDir, "*.ttf"));   // 개발 중
                    files.Sort(StringComparer.OrdinalIgnoreCase);
                    // 같은 글꼴의 굵기 파일(NanumMyeongjo-Regular·-Bold)은 한 묶음에 넣어야 굵게가 진짜 굵은 글꼴로 나온다
                    Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string f in files)
                    {
                        string name = Path.GetFileNameWithoutExtension(f);
                        string g = name.IndexOf('-') > 0 ? name.Substring(0, name.IndexOf('-')) : name;
                        if (!groups.ContainsKey(g)) groups[g] = new List<string>();
                        groups[g].Add(f);
                    }
                    List<FontFamily> fams = new List<FontFamily>();
                    foreach (List<string> group in groups.Values)
                    {
                        try
                        {
                            PrivateFontCollection one = new PrivateFontCollection();
                            foreach (string f in group) one.AddFontFile(f);
                            collections.Add(one);
                            foreach (FontFamily fam in one.Families) fams.Add(fam);
                        }
                        catch (Exception ex) { Log.Write("글꼴 읽기 실패: " + string.Join(", ", group.ToArray()) + " " + ex.Message); }
                    }
                    foreach (FontFamily f in fams)
                        bundled.Add(new FontEntry { Key = SafeName(f, 1033), Display = SafeName(f, 1042), Family = f, Bundled = true, Korean = true });
                    bundled.Sort(delegate(FontEntry a, FontEntry b) { return BundledOrder(a.Key).CompareTo(BundledOrder(b.Key)); });
                }
                catch (Exception ex) { Log.Write("함께 든 글꼴 읽기 실패: " + ex.Message); }
                return bundled;
            }
        }

        static int BundledOrder(string key)
        {
            string[] order = { "NanumSquare Neo Bold", "NanumSquare Neo Regular", "Nanum Pen", "Paperlogy 7 Bold", "Paperlogy 4 Regular", "NanumMyeongjo", "D2Coding" };
            int i = Array.IndexOf(order, key);
            return i < 0 ? 99 : i;
        }

        // 설치된 글꼴 목록(한글 되는 글꼴 먼저). 처음 부를 때 한 번 만든다.
        public static List<FontEntry> Installed
        {
            get
            {
                if (installed != null) return installed;
                installed = new List<FontEntry>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (FontEntry b in Bundled) seen.Add(b.Key);
                IntPtr hdc = Native.CreateCompatibleDC(IntPtr.Zero);
                try
                {
                    using (InstalledFontCollection fc = new InstalledFontCollection())
                    {
                        foreach (FontFamily f in fc.Families)
                        {
                            string key = SafeName(f, 1033);
                            if (key.StartsWith("@") || !seen.Add(key)) continue;
                            if (!f.IsStyleAvailable(FontStyle.Regular) && !f.IsStyleAvailable(FontStyle.Bold)) continue;
                            installed.Add(new FontEntry { Key = key, Display = SafeName(f, 1042), Family = f, Korean = HasHangul(hdc, f) });
                        }
                    }
                }
                finally { Native.DeleteDC(hdc); }
                installed.Sort(delegate(FontEntry a, FontEntry b)
                {
                    if (a.Korean != b.Korean) return a.Korean ? -1 : 1;
                    return string.Compare(a.Display, b.Display, StringComparison.CurrentCulture);
                });
                return installed;
            }
        }

        static bool HasHangul(IntPtr hdc, FontFamily f)
        {
            try
            {
                FontStyle st = f.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
                using (Font font = new Font(f, 12, st, GraphicsUnit.Pixel))
                {
                    IntPtr hf = font.ToHfont();
                    IntPtr old = Native.SelectObject(hdc, hf);
                    ushort[] idx = new ushort[2];
                    int n = Native.GetGlyphIndices(hdc, "가한", 2, idx, 1);
                    Native.SelectObject(hdc, old);
                    Native.DeleteObject(hf);
                    return n == 2 && idx[0] != 0xFFFF && idx[1] != 0xFFFF;
                }
            }
            catch { return false; }
        }

        // 이름으로 글꼴을 찾는다. 함께 든 글꼴 → 설치된 글꼴 → 맑은 고딕 순.
        public static FontEntry Find(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                foreach (FontEntry e in Bundled)
                    if (string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Display, key, StringComparison.OrdinalIgnoreCase)) return e;
                try
                {
                    FontFamily f = new FontFamily(key);
                    return new FontEntry { Key = SafeName(f, 1033), Display = SafeName(f, 1042), Family = f, Korean = true };
                }
                catch { }
            }
            if (Bundled.Count > 0) return Bundled[0];
            FontFamily fb = new FontFamily(FirstInstalled("Malgun Gothic"));
            return new FontEntry { Key = SafeName(fb, 1033), Display = SafeName(fb, 1042), Family = fb, Korean = true };
        }

        public static FontStyle Style(FontFamily f, bool bold)
        {
            FontStyle want = bold ? FontStyle.Bold : FontStyle.Regular;
            if (f.IsStyleAvailable(want)) return want;
            FontStyle other = bold ? FontStyle.Regular : FontStyle.Bold;
            return f.IsStyleAvailable(other) ? other : FontStyle.Italic;
        }
    }

    // ---------------- 화면 그림 버퍼 ----------------

    // GDI 비트맵(DIB section). GDI(BitBlt)와 GDI+(Image)가 같은 메모리를 함께 쓴다.
    public sealed class Dib : IDisposable
    {
        public readonly int W, H;
        public IntPtr Hdc, Hbmp, Bits;
        readonly IntPtr old;
        public readonly Bitmap Image;

        public Dib(int w, int h)
        {
            W = Math.Max(1, w); H = Math.Max(1, h);
            Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
            bi.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bi.biWidth = W; bi.biHeight = -H; bi.biPlanes = 1; bi.biBitCount = 32;
            Hbmp = Native.CreateDIBSection(IntPtr.Zero, ref bi, 0, out Bits, IntPtr.Zero, 0);
            if (Hbmp == IntPtr.Zero) throw new OutOfMemoryException("화면 크기의 그림 버퍼를 만들지 못했어요.");
            Hdc = Native.CreateCompatibleDC(IntPtr.Zero);
            old = Native.SelectObject(Hdc, Hbmp);
            Image = new Bitmap(W, H, W * 4, PixelFormat.Format32bppRgb, Bits);
        }

        public Graphics Graphics()
        {
            Native.GdiFlush();
            Graphics g = System.Drawing.Graphics.FromImage(Image);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            return g;
        }

        public void CopyFrom(Dib src) { CopyFrom(src, new Rectangle(0, 0, W, H)); }

        public void CopyFrom(Dib src, Rectangle r)
        {
            Native.BitBlt(Hdc, r.X, r.Y, r.Width, r.Height, src.Hdc, r.X, r.Y, Native.SRCCOPY);
            Native.GdiFlush();
        }

        public void Fill(Color c)
        {
            using (Graphics g = Graphics()) g.Clear(c);
        }

        public Dib Clone()
        {
            Dib d = new Dib(W, H);
            d.CopyFrom(this);
            return d;
        }

        // 저장·복사용으로 떼어 낸 보통 비트맵
        public Bitmap ToBitmap()
        {
            Native.GdiFlush();
            Bitmap b = new Bitmap(W, H, PixelFormat.Format32bppRgb);
            BitmapData bd = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                UIntPtr len = new UIntPtr((uint)(W * 4));
                for (int y = 0; y < H; y++)
                    Native.CopyMemory(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), new IntPtr(Bits.ToInt64() + (long)y * W * 4), len);
            }
            finally { b.UnlockBits(bd); }
            return b;
        }

        public static Dib FromImage(Image img, int w, int h)
        {
            Dib d = new Dib(w, h);
            using (Graphics g = d.Graphics())
            {
                g.Clear(Color.Black);
                g.DrawImage(img, 0, 0, w, h);
            }
            return d;
        }

        // 모니터 한 대를 그대로 찍는다(레이어드 창까지 함께)
        public static Dib CaptureScreen(Rectangle mon)
        {
            Dib d = new Dib(mon.Width, mon.Height);
            IntPtr sdc = Native.GetDC(IntPtr.Zero);
            try { Native.BitBlt(d.Hdc, 0, 0, d.W, d.H, sdc, mon.X, mon.Y, Native.SRCCOPY | Native.CAPTUREBLT); }
            finally { Native.ReleaseDC(IntPtr.Zero, sdc); }
            Native.GdiFlush();
            return d;
        }

        public void Dispose()
        {
            Image.Dispose();
            if (Hdc != IntPtr.Zero) { Native.SelectObject(Hdc, old); Native.DeleteDC(Hdc); Hdc = IntPtr.Zero; }
            if (Hbmp != IntPtr.Zero) { Native.DeleteObject(Hbmp); Hbmp = IntPtr.Zero; }
        }
    }

    // ---------------- 확대 ----------------

    public static class Zoom
    {
        // 커서 고정 비례 확대의 원점. p는 커서 픽셀의 가운데(커서 + 0.5).
        // 원점 + p/배율 = p 이므로 확대 화면에서 커서 아래 내용 = 확대 전 그 자리 내용.
        public static void Origin(double px, double py, double z, out double x0, out double y0)
        {
            x0 = px * (1 - 1 / z);
            y0 = py * (1 - 1 / z);
        }

        // 확대 화면의 점(화면 좌표) → 원본 그림의 점
        public static PointF ToSource(PointF screen, double px, double py, double z)
        {
            double x0, y0;
            Origin(px, py, z, out x0, out y0);
            return new PointF((float)(x0 + screen.X / z), (float)(y0 + screen.Y / z));
        }

        // src를 배율 z로, 원점 (x0, y0)부터 dst 전체에 그린다. 여러 스레드로 나눠 4K도 몇 ms 안에 끝난다.
        // smooth: 쌍선형(부드럽게), 아니면 최근접(픽셀이 또렷하게).
        public static unsafe void Render(Dib src, Dib dst, double x0, double y0, double z, bool smooth)
        {
            Native.GdiFlush();
            int sw = src.W, sh = src.H, dw = dst.W, dh = dst.H;
            int[] xi = new int[dw];
            int[] xf = new int[dw];
            for (int x = 0; x < dw; x++)
            {
                double sx = x0 + (x + 0.5) / z - (smooth ? 0.5 : 0);
                if (smooth)
                {
                    if (sx < 0) sx = 0;
                    if (sx > sw - 1) sx = sw - 1;
                    int i = (int)sx;
                    if (i >= sw - 1) i = Math.Max(0, sw - 2);
                    xi[x] = i;
                    xf[x] = Math.Max(0, Math.Min(256, (int)((sx - i) * 256 + 0.5)));
                }
                else xi[x] = Math.Max(0, Math.Min(sw - 1, (int)Math.Floor(sx)));
            }
            IntPtr sBase = src.Bits, dBase = dst.Bits;
            Parallel.For(0, dh, delegate(int y)
            {
                uint* s = (uint*)sBase.ToPointer();
                uint* d = (uint*)dBase.ToPointer() + (long)y * dw;
                double sy = y0 + (y + 0.5) / z - (smooth ? 0.5 : 0);
                if (!smooth)
                {
                    int j = Math.Max(0, Math.Min(sh - 1, (int)Math.Floor(sy)));
                    uint* r = s + (long)j * sw;
                    for (int x = 0; x < dw; x++) d[x] = r[xi[x]];
                    return;
                }
                if (sy < 0) sy = 0;
                if (sy > sh - 1) sy = sh - 1;
                int jj = (int)sy;
                if (jj >= sh - 1) jj = Math.Max(0, sh - 2);
                uint fy = (uint)Math.Max(0, Math.Min(256, (int)((sy - jj) * 256 + 0.5))), fy1 = 256 - fy;
                uint* r0 = s + (long)jj * sw;
                uint* r1 = sh > 1 ? r0 + sw : r0;
                bool one = sw < 2;
                for (int x = 0; x < dw; x++)
                {
                    int i = xi[x];
                    uint fx = (uint)xf[x], fx1 = 256 - fx;
                    uint a = r0[i], b = one ? a : r0[i + 1], c = r1[i], e = one ? c : r1[i + 1];
                    uint rb0 = (((a & 0xFF00FF) * fx1 + (b & 0xFF00FF) * fx) >> 8) & 0xFF00FF;
                    uint g0 = (((a & 0xFF00) * fx1 + (b & 0xFF00) * fx) >> 8) & 0xFF00;
                    uint rb1 = (((c & 0xFF00FF) * fx1 + (e & 0xFF00FF) * fx) >> 8) & 0xFF00FF;
                    uint g1 = (((c & 0xFF00) * fx1 + (e & 0xFF00) * fx) >> 8) & 0xFF00;
                    d[x] = 0xFF000000 | ((((rb0 * fy1) + (rb1 * fy)) >> 8) & 0xFF00FF) | ((((g0 * fy1) + (g1 * fy)) >> 8) & 0xFF00);
                }
            });
        }
    }
}
