// AI 연결(MCP) — 떠 있는 wezoom 앱 쪽. `wezoom.exe --mcp`(Mcp.cs)가 이름 있는 파이프로 보낸 요청을 받아
// 사람이 단축키로 하는 것과 같은 코드(Controller·Overlay)로 실행한다. 모든 일은 화면(UI) 스레드에서 한다.
//
// 좌표는 모두 "가상 화면의 실제 픽셀"(모니터 경계는 screens 도구가 알려 준다).
// 확대 중에도 도형 좌표는 확대 전 원래 화면 기준이다: 원래 화면의 점 p는 확대된 화면의 (p − 원점) × 배율에 그려진다.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace WeZoom
{
    public class ApiResult
    {
        public bool Error;
        public string Text = "";
        public byte[] Png;
        public int WaitMs;   // 애니메이션이 끝날 때까지 답을 미룬다(화면 스레드를 막지 않고 파이프 스레드가 기다린다)

        public static ApiResult Fail(string text) { return new ApiResult { Error = true, Text = text }; }
        public static ApiResult Ok(string text) { return new ApiResult { Text = text }; }
    }

    public partial class Controller
    {
        public const double MaxZoom = 32;

        ApiServer apiServer;
        Control invoker;

        void StartApi()
        {
            invoker = new Control();
            IntPtr h = invoker.Handle;   // 화면 스레드에서 핸들을 만들어 둔다(파이프 스레드가 여기로 일을 넘긴다)
            apiServer = new ApiServer(this, invoker);
            apiServer.Start();
        }

        void StopApi()
        {
            if (apiServer != null) apiServer.Stop();
            apiServer = null;
        }

        public void Notify(string text, bool warn)
        {
            if (tray != null) tray.ShowBalloonTip(5000, "wezoom", text, warn ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        // ---------------- 모니터 ----------------

        List<Rectangle> Monitors(out int primary)
        {
            List<Rectangle> list = new List<Rectangle>();
            primary = 0;
            if (App.IsTest)
            {
                string t = Environment.GetEnvironmentVariable("WEZOOM_TEST_MONITOR");
                if (!string.IsNullOrEmpty(t))
                {
                    string[] p = t.Split(',');
                    if (p.Length == 4) { list.Add(new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]))); return list; }
                }
            }
            Screen[] all = Screen.AllScreens;
            for (int i = 0; i < all.Length; i++)
            {
                list.Add(all[i].Bounds);
                if (all[i].Primary) primary = i;
            }
            return list;
        }

        Rectangle MonitorAt(Point p) { return MonitorAtCursor(p); }

        // ---------------- 요청 처리 ----------------

        public ApiResult ApiCall(string tool, Dictionary<string, object> a)
        {
            try
            {
                switch (tool)
                {
                    case "screens": return ApiScreens();
                    case "zoom": return ApiZoom(a);
                    case "live_zoom": return ApiLive(a);
                    case "draw": return ApiDraw(a);
                    case "clear": return ApiClear();
                    case "end": return ApiEnd(a);
                    case "snapshot": return ApiSnapshot(a);
                    case "ping": return ApiResult.Ok("pong");
                    case "quit":
                        if (!App.IsTest) return ApiResult.Fail("알 수 없는 도구예요: quit");
                        invoker.BeginInvoke(new Action(delegate { Quit(); }));
                        return ApiResult.Ok("끝내요");
                    default: return ApiResult.Fail("알 수 없는 도구예요: " + tool);
                }
            }
            catch (Exception ex)
            {
                Log.Write("MCP 도구 실패(" + tool + "): " + ex);
                return ApiResult.Fail("wezoom이 " + tool + "을(를) 하지 못했어요: " + ex.Message);
            }
        }

        string ModeName()
        {
            if (overlay != null) return overlay.Mode == Overlay.Kind.Draw ? "draw" : "zoom";
            if (live != null) return "live";
            if (brk != null) return "break";
            return "none";
        }

        Dictionary<string, object> State()
        {
            Dictionary<string, object> s = new Dictionary<string, object>();
            s["mode"] = ModeName();
            if (overlay != null)
            {
                s["level"] = Math.Round(overlay.TargetZoom, 3);
                s["shapes"] = overlay.ShapeCount;
                s["monitor"] = MonitorBox(overlay.Mon);
            }
            else if (live != null)
            {
                s["level"] = Math.Round(live.TargetZoom, 3);
                s["monitor"] = MonitorBox(live.Mon);
            }
            return s;
        }

        static Dictionary<string, object> MonitorBox(Rectangle r)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["x"] = r.X; m["y"] = r.Y; m["width"] = r.Width; m["height"] = r.Height;
            return m;
        }

        ApiResult ApiScreens()
        {
            int primary;
            List<Rectangle> mons = Monitors(out primary);
            List<object> list = new List<object>();
            for (int i = 0; i < mons.Count; i++)
            {
                Dictionary<string, object> m = MonitorBox(mons[i]);
                Dictionary<string, object> full = new Dictionary<string, object>();
                full["index"] = i;
                foreach (KeyValuePair<string, object> kv in m) full[kv.Key] = kv.Value;
                full["scale"] = Math.Round(Native.DpiScaleAt(new Point(mons[i].X + mons[i].Width / 2, mons[i].Y + mons[i].Height / 2)), 2);
                full["primary"] = i == primary;
                list.Add(full);
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["screens"] = list;
            r["state"] = State();
            r["cursor"] = App.IsTest ? null : (object)PointObj(Native.CursorPos());
            r["note"] = "좌표는 모두 가상 화면의 실제 픽셀이에요(위 x·y는 그 모니터의 왼쪽 위).";
            return ApiResult.Ok(Json.Write(r, true));
        }

        static Dictionary<string, object> PointObj(Point p)
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["x"] = p.X; o["y"] = p.Y;
            return o;
        }

        // 필수 숫자 하나 (없거나 숫자가 아니면 오류 글을 돌려준다)
        static string Need(Dictionary<string, object> a, string key, out double v)
        {
            bool bad;
            if (Json.Num(a, key, out v, out bad)) return null;
            return bad ? key + "는 숫자여야 해요" : key + "가 필요해요";
        }

        ApiResult ApiZoom(Dictionary<string, object> a)
        {
            double x, y, level;
            string err = Need(a, "x", out x);
            if (err == null) err = Need(a, "y", out y); else y = 0;
            if (err != null) return ApiResult.Fail("zoom: " + err);
            bool bad;
            if (!Json.Num(a, "level", out level, out bad))
            {
                if (bad) return ApiResult.Fail("zoom: level은 숫자여야 해요");
                level = St.ZoomLevel;
            }
            if (level < 1.1 || level > MaxZoom) return ApiResult.Fail("zoom: level은 1.1 ~ " + MaxZoom + " 사이여야 해요 (지금 " + App.Num(level) + ")");
            bool animate = Json.Bool(a, "animate", true);
            if (brk != null) return ApiResult.Fail("zoom: 휴식 타이머가 떠 있어요. 먼저 끝내 주세요.");

            Point p = new Point((int)Math.Round(x), (int)Math.Round(y));
            Rectangle mon = MonitorAt(p);
            Point c = new Point(Math.Max(mon.Left, Math.Min(mon.Right - 1, p.X)), Math.Max(mon.Top, Math.Min(mon.Bottom - 1, p.Y)));
            if (live != null) live.Close();
            // 다른 모니터이거나, 확대에서 오지 않은 그리기(Ctrl+2로 시작한 것)면 닫고 새로 시작한다
            if (overlay != null && (overlay.Mon != mon || (overlay.Mode == Overlay.Kind.Draw && !overlay.DrawFromZoom))) overlay.ForceClose();

            if (overlay != null)
            {
                overlay.ApiMoveCursor(c);
                overlay.ApiZoomTo(level, animate);
            }
            else
            {
                Overlay ov = new Overlay(this, mon, Capture(mon), false);
                ov.ApiDriven = true;
                ov.ApiStartLevel = level;
                ov.ApiAnimate = animate;
                ov.ApiMoveCursor(c);
                overlay = ov;
                ShowFront(ov);
                ov.ApiZoomTo(level, animate);   // Shown을 기다리지 않고 바로 시작(상태·스냅샷이 곧바로 맞게)
            }
            ApiResult r = ApiResult.Ok("(" + c.X + ", " + c.Y + ") 자리를 " + App.Num(level) + "배로 확대했어요. 이 자리는 화면에서 제자리에 있고 둘레가 커져요."
                + (c != p ? " 요청한 자리가 그 모니터 밖이라 (" + c.X + ", " + c.Y + ")로 맞췄어요." : "")
                + " 상태: " + Json.Write(State()));
            r.WaitMs = animate ? 340 : 40;
            return r;
        }

        ApiResult ApiLive(Dictionary<string, object> a)
        {
            if (Json.Bool(a, "off", false))
            {
                if (live == null) return ApiResult.Ok("라이브 확대는 꺼져 있어요.");
                live.ZoomOutAndClose();
                ApiResult o = ApiResult.Ok("라이브 확대를 끄는 중이에요.");
                o.WaitMs = 280;
                return o;
            }
            if (overlay != null || brk != null) return ApiResult.Fail("live_zoom: 확대·그리기(또는 휴식 타이머)가 떠 있어요. end로 먼저 끝내 주세요.");
            double level = 0, x = 0, y = 0;
            bool bad;
            bool hasLevel = Json.Num(a, "level", out level, out bad);
            if (bad) return ApiResult.Fail("live_zoom: level은 숫자여야 해요");
            if (hasLevel && (level < 1.25 || level > 16)) return ApiResult.Fail("live_zoom: level은 1.25 ~ 16 사이여야 해요");
            bool hasXy = Json.Num(a, "x", out x, out bad) && Json.Num(a, "y", out y, out bad);
            bool animate = Json.Bool(a, "animate", true);
            if (hasXy && !App.IsTest) Native.SetCursorPos((int)Math.Round(x), (int)Math.Round(y));
            bool started = false;
            if (live == null) { StartLive(); started = true; }
            if (live == null) return ApiResult.Fail("live_zoom: 이 PC에서는 라이브 확대를 쓸 수 없어요.");
            if (hasLevel) live.SetLevel(level, animate);
            ApiResult r = ApiResult.Ok((started ? "라이브 확대를 켰어요" : "라이브 확대 배율을 바꿨어요") + ". 이 확대는 실제 커서를 따라다니고 클릭은 아래 프로그램으로 가요. 상태: " + Json.Write(State()));
            r.WaitMs = animate ? 340 : 40;
            return r;
        }

        // ---------------- 그리기 ----------------

        static bool ParseColor(string name, out Color c)
        {
            c = Color.Empty;
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.Trim().ToLowerInvariant();
            string[] en = { "red", "green", "blue", "orange", "yellow", "pink" };
            for (int i = 0; i < en.Length; i++)
                if (n == en[i] || n == Ink.Names[i]) { c = Ink.Colors[i]; return true; }
            if (n.Length == 7 && n[0] == '#')
            {
                int v;
                if (int.TryParse(n.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) { c = Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); return true; }
            }
            return false;
        }

        // 도형 목록 읽기. 하나라도 틀리면 아무것도 그리지 않도록 오류 글을 돌려준다.
        string ParseShapes(List<object> arr, double dpi, List<Shape> shapes, List<bool> widthInSource)
        {
            for (int i = 0; i < arr.Count; i++)
            {
                Dictionary<string, object> o = Json.Obj(arr[i]);
                string where = "shapes[" + i + "]";
                if (o == null) return where + "는 {type: ...} 모양이어야 해요";
                string type = (Json.Str(o, "type") ?? "").ToLowerInvariant();
                where += "(" + type + ")";
                Shape s = new Shape();
                s.Color = Ink.Colors[0];
                s.Width = (float)Math.Max(1, St.PenWidth * dpi);
                bool wis = false;
                string err;
                double v1, v2, v3, v4;
                bool bad;

                string cname = Json.Str(o, "color");
                if (cname != null)
                {
                    Color col;
                    if (!ParseColor(cname, out col)) return where + ": color '" + cname + "'를 몰라요 (red green blue orange yellow pink 또는 #RRGGBB)";
                    s.Color = col;
                }
                else if (type == "highlight") s.Color = Ink.Colors[4];
                if (Json.Num(o, "size", out v1, out bad))
                {
                    if (v1 <= 0 || v1 > 1000) return where + ": size가 너무 작거나 커요";
                    if (type != "text") s.Width = (float)v1;
                }
                else if (bad) return where + ": size는 숫자여야 해요";

                switch (type)
                {
                    case "box":
                    case "ellipse":
                        err = Need(o, "x", out v1) ?? Need(o, "y", out v2) ?? Need(o, "w", out v3) ?? Need(o, "h", out v4);
                        if (err != null) return where + ": " + err;
                        Need(o, "y", out v2); Need(o, "w", out v3); Need(o, "h", out v4);
                        if (v3 <= 0 || v4 <= 0) return where + ": w·h는 0보다 커야 해요";
                        s.Tool = type == "box" ? Tool.Rect : Tool.Ellipse;
                        s.Pts.Add(new PointF((float)v1, (float)v2));
                        s.Pts.Add(new PointF((float)(v1 + v3), (float)(v2 + v4)));
                        break;
                    case "arrow":
                    case "line":
                        err = Need(o, "x1", out v1) ?? Need(o, "y1", out v2) ?? Need(o, "x2", out v3) ?? Need(o, "y2", out v4);
                        if (err != null) return where + ": " + err;
                        Need(o, "y1", out v2); Need(o, "x2", out v3); Need(o, "y2", out v4);
                        s.Tool = type == "arrow" ? Tool.Arrow : Tool.Line;
                        s.Pts.Add(new PointF((float)v1, (float)v2));
                        s.Pts.Add(new PointF((float)v3, (float)v4));
                        break;
                    case "pen":
                        List<object> pts = Json.Arr(Json.Get(o, "points"));
                        if (pts == null || pts.Count < 1) return where + ": points가 필요해요 ([[x,y], ...])";
                        if (pts.Count > 5000) return where + ": points가 너무 많아요 (5000개까지)";
                        s.Tool = Tool.Pen;
                        foreach (object po in pts)
                        {
                            List<object> xy = Json.Arr(po);
                            JNum px = xy != null && xy.Count == 2 ? xy[0] as JNum : null, py = xy != null && xy.Count == 2 ? xy[1] as JNum : null;
                            if (px == null || py == null) return where + ": points의 점은 [x, y]여야 해요";
                            s.Pts.Add(new PointF((float)px.Value, (float)py.Value));
                        }
                        break;
                    case "highlight":
                        s.Highlight = true;
                        s.Tool = Tool.Line;
                        if (Json.Get(o, "w") != null || Json.Get(o, "h") != null)
                        {
                            // 네모 영역을 형광펜으로 칠한다 (x, y, w, h는 원래 화면 좌표)
                            err = Need(o, "x", out v1) ?? Need(o, "y", out v2) ?? Need(o, "w", out v3) ?? Need(o, "h", out v4);
                            if (err != null) return where + ": " + err;
                            Need(o, "y", out v2); Need(o, "w", out v3); Need(o, "h", out v4);
                            if (v3 <= 0 || v4 <= 0) return where + ": w·h는 0보다 커야 해요";
                            double half = v4 / 2;
                            s.Width = (float)v4;
                            wis = true;
                            s.Pts.Add(new PointF((float)(v1 + half), (float)(v2 + half)));
                            s.Pts.Add(new PointF((float)Math.Max(v1 + half + 2, v1 + v3 - half), (float)(v2 + half)));
                            s.Highlight = true;
                        }
                        else
                        {
                            err = Need(o, "x1", out v1) ?? Need(o, "y1", out v2) ?? Need(o, "x2", out v3) ?? Need(o, "y2", out v4);
                            if (err != null) return where + ": highlight는 x,y,w,h(칠할 네모) 또는 x1,y1,x2,y2(굵은 선)가 필요해요";
                            Need(o, "y1", out v2); Need(o, "x2", out v3); Need(o, "y2", out v4);
                            if (Json.Get(o, "size") == null) s.Width = (float)(30 * dpi);
                            s.Pts.Add(new PointF((float)v1, (float)v2));
                            s.Pts.Add(new PointF((float)v3, (float)v4));
                        }
                        break;
                    case "text":
                        string text = Json.Str(o, "text");
                        if (string.IsNullOrEmpty(text)) return where + ": text가 필요해요";
                        err = Need(o, "x", out v1) ?? Need(o, "y", out v2);
                        if (err != null) return where + ": " + err;
                        Need(o, "y", out v2);
                        s.Tool = Tool.Text;
                        s.Text = text.Replace("\r\n", "\n");
                        s.Font = Fonts.Find(St.FontKey);
                        double px2 = St.FontSize * dpi;
                        double sz;
                        if (Json.Num(o, "size", out sz, out bad)) px2 = sz;
                        s.FontPx = (float)px2;
                        s.Bold = Json.Bool(o, "bold", St.FontBold);
                        s.Outline = Json.Bool(o, "outline", St.TextOutline);
                        string align = (Json.Str(o, "align") ?? "left").ToLowerInvariant();
                        if (align != "left" && align != "right") return where + ": align은 left 또는 right예요";
                        s.Right = align == "right";
                        s.Anchor = new PointF((float)v1, (float)v2);   // 글자 덩어리의 왼쪽 위(오른쪽 맞춤이면 오른쪽 위)
                        break;
                    default:
                        return where + ": type은 box ellipse arrow line pen highlight text 중 하나예요";
                }
                shapes.Add(s);
                widthInSource.Add(wis);
            }
            return null;
        }

        ApiResult ApiDraw(Dictionary<string, object> a)
        {
            List<object> arr = Json.Arr(Json.Get(a, "shapes"));
            if (arr == null || arr.Count == 0) return ApiResult.Fail("draw: shapes가 필요해요 (도형 목록)");
            if (arr.Count > 200) return ApiResult.Fail("draw: 한 번에 200개까지만 그릴 수 있어요");
            if (brk != null) return ApiResult.Fail("draw: 휴식 타이머가 떠 있어요.");

            // 어느 모니터에 그리나: 이미 떠 있는 화면, 라이브 확대, 아니면 첫 도형이 있는 모니터
            Rectangle mon;
            if (overlay != null) mon = overlay.Mon;
            else if (live != null) mon = live.Mon;
            else
            {
                Point first = Native.CursorPos();
                Dictionary<string, object> o0 = Json.Obj(arr[0]);
                double fx, fy;
                bool bad;
                if (o0 != null && (Json.Num(o0, "x", out fx, out bad) || Json.Num(o0, "x1", out fx, out bad))
                    && (Json.Num(o0, "y", out fy, out bad) || Json.Num(o0, "y1", out fy, out bad)))
                    first = new Point((int)fx, (int)fy);
                mon = MonitorAt(first);
            }
            double dpi = Native.DpiScaleAt(new Point(mon.X + mon.Width / 2, mon.Y + mon.Height / 2));
            List<Shape> shapes = new List<Shape>();
            List<bool> wis = new List<bool>();
            string err = ParseShapes(arr, dpi, shapes, wis);
            if (err != null) return ApiResult.Fail("draw: " + err + " (아무것도 그리지 않았어요)");

            if (overlay != null && overlay.Mode == Overlay.Kind.Zoom && overlay.TargetZoom < 1.01) { /* 배율 1이어도 그리기는 된다 */ }
            if (overlay == null)
            {
                if (live != null)
                {
                    live.Pause();
                    overlay = new Overlay(this, live.Mon, Dib.CaptureScreen(live.Mon), true) { FromLive = true };
                }
                else overlay = new Overlay(this, mon, Capture(mon), true);
                overlay.ApiDriven = true;
                ShowFront(overlay);
            }
            overlay.ApiAddShapes(shapes, wis);
            overlay.Update();
            ApiResult r = ApiResult.Ok(shapes.Count + "개를 그렸어요. 상태: " + Json.Write(State()));
            r.WaitMs = 30;
            return r;
        }

        ApiResult ApiClear()
        {
            if (overlay == null || overlay.Mode != Overlay.Kind.Draw) return ApiResult.Ok("지울 그림이 없어요. 상태: " + Json.Write(State()));
            int n = overlay.ApiClear();
            overlay.Update();
            return ApiResult.Ok(n + "개를 지웠어요. 확대·그리기 화면은 그대로예요. 상태: " + Json.Write(State()));
        }

        ApiResult ApiEnd(Dictionary<string, object> a)
        {
            bool animate = Json.Bool(a, "animate", true);
            bool any = false;
            if (live != null) { live.ZoomOutAndClose(); any = true; }
            if (overlay != null) { overlay.ApiEnd(animate); any = true; }
            if (brk != null) { brk.Close(); any = true; }
            if (!any) return ApiResult.Ok("이미 원래 화면이에요.");
            ApiResult r = ApiResult.Ok("확대·그리기를 끝내고 원래 화면으로 돌아와요.");
            r.WaitMs = animate ? 360 : 60;
            return r;
        }

        ApiResult ApiSnapshot(Dictionary<string, object> a)
        {
            Bitmap bmp;
            Rectangle mon;
            string what;
            if (overlay != null)
            {
                mon = overlay.Mon;
                bmp = overlay.ApiImage();
                what = overlay.Mode == Overlay.Kind.Draw ? "그리기 화면(확대 중이었다면 확대된 그림)" : "확대 화면(배율 " + App.Num(overlay.ZoomLevel) + ")";
            }
            else
            {
                int primary;
                List<Rectangle> mons = Monitors(out primary);
                double sidx;
                bool bad;
                int idx = Json.Num(a, "screen", out sidx, out bad) ? (int)sidx : -1;
                if (idx >= mons.Count || (idx < 0 && bad)) return ApiResult.Fail("snapshot: screen은 0 ~ " + (mons.Count - 1) + "이에요");
                mon = live != null ? live.Mon : idx >= 0 ? mons[idx] : MonitorAt(App.IsTest ? mons[0].Location : Native.CursorPos());
                using (Dib d = Capture(mon)) bmp = d.ToBitmap();
                what = live != null ? "라이브 확대 화면" : "지금 화면(확대·그리기 없음)";
            }
            using (bmp)
            {
                int w = bmp.Width, h = bmp.Height;
                int maxSide = 1568;
                double k = Math.Min(1.0, (double)maxSide / Math.Max(w, h));
                int tw = Math.Max(1, (int)Math.Round(w * k)), th = Math.Max(1, (int)Math.Round(h * k));
                Bitmap use = bmp;
                if (tw != w || th != h)
                {
                    use = new Bitmap(tw, th, PixelFormat.Format24bppRgb);
                    using (Graphics g = Graphics.FromImage(use))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(bmp, new Rectangle(0, 0, tw, th), new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);
                    }
                }
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        use.Save(ms, ImageFormat.Png);
                        ApiResult r = ApiResult.Ok(what + "를 그림으로 돌려줘요. 모니터 (" + mon.X + ", " + mon.Y + ") " + mon.Width + "×" + mon.Height + " 전체이고, 그림은 " + tw + "×" + th
                            + (k < 1 ? " (실제의 " + (k * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%로 줄였어요. 그림 위 점 × " + (1 / k).ToString("0.###", CultureInfo.InvariantCulture) + " + 모니터 왼쪽 위 = 화면 좌표)" : " (실제 크기)")
                            + ". 상태: " + Json.Write(State()));
                        r.Png = ms.ToArray();
                        return r;
                    }
                }
                finally { if (use != bmp) use.Dispose(); }
            }
        }
    }
}
