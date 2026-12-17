// 자체 시험: wezoom.exe -selftest <결과 폴더>
// 창을 화면에 띄우지 않고 확대 계산·그리기·글자·설정을 확인하고, 눈으로 볼 그림을 결과 폴더에 남긴다.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WeZoom
{
    public static class SelfTest
    {
        static StringBuilder log;
        static int fails;

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "ok   " : "FAIL ") + what);
            if (!ok) fails++;
        }

        public static int Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Environment.SetEnvironmentVariable("WEZOOM_DATA", Path.Combine(outDir, "data"));
            App.Init();
            log = new StringBuilder();
            try { Body(outDir); McpBody(outDir); }
            catch (Exception ex) { log.AppendLine("FAIL 예외: " + ex); fails++; }
            log.AppendLine(fails == 0 ? "모두 통과" : "실패 " + fails + "개");
            File.WriteAllText(Path.Combine(outDir, "result.txt"), log.ToString(), Encoding.UTF8);
            return fails == 0 ? 0 : 1;
        }

        static Bitmap TestPicture(int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(250, 250, 252));
                using (Font f = new Font("Malgun Gothic", 22, GraphicsUnit.Pixel))
                    for (int i = 0; i < 40; i++)
                        g.DrawString("function zoom(" + i + ") { return 확대 * " + i + "; }", f, Brushes.DimGray, 40 + (i % 2) * 900, 30 + (i / 2) * 52);
                // 위치마다 색이 다른 바둑판(확대 계산 확인용)
                for (int y = 0; y < h; y += 8)
                    for (int x = 0; x < 300; x += 8)
                        using (SolidBrush br = new SolidBrush(Color.FromArgb((x * 7) % 256, (y * 3) % 256, ((x + y) * 5) % 256)))
                            g.FillRectangle(br, w - 320 + x, y, 8, 8);
            }
            return b;
        }

        static void Body(string outDir)
        {
            const int W = 1920, H = 1080;
            Dib src;
            using (Bitmap pic = TestPicture(W, H)) src = Dib.FromImage(pic, W, H);
            Dib dst = new Dib(W, H);

            // 1) 배율 1이면 그대로
            Zoom.Render(src, dst, 0, 0, 1, true);
            Check(Same(src, dst), "배율 1 = 원본 그대로 (부드럽게)");
            Zoom.Render(src, dst, 0, 0, 1, false);
            Check(Same(src, dst), "배율 1 = 원본 그대로 (또렷하게)");

            // 2) 커서 고정: 확대 화면의 커서 픽셀 = 원본의 커서 픽셀
            Random rnd = new Random(7);
            int bad = 0, total = 0;
            foreach (double z in new double[] { 1.25, 1.5, 2, 2.5, 3.7, 4, 8, 16 })
                for (int k = 0; k < 40; k++)
                {
                    int cx = rnd.Next(W), cy = rnd.Next(H);
                    double x0, y0;
                    Zoom.Origin(cx + 0.5, cy + 0.5, z, out x0, out y0);
                    Zoom.Render(src, dst, x0, y0, z, false);
                    total++;
                    if (Px(dst, cx, cy) != Px(src, cx, cy)) bad++;
                }
            Check(bad == 0, "커서 아래 내용이 확대 전후로 같음 (" + (total - bad) + "/" + total + ")");

            // 3) 부드럽게 모드도 커서 픽셀 색이 원본과 거의 같다
            int far = 0;
            for (int k = 0; k < 100; k++)
            {
                int cx = rnd.Next(W - 330, W - 20), cy = rnd.Next(H);
                double z = 2 + rnd.NextDouble() * 6, x0, y0;
                Zoom.Origin(cx + 0.5, cy + 0.5, z, out x0, out y0);
                Zoom.Render(src, dst, x0, y0, z, true);
                if (Diff(Px(dst, cx, cy), Px(src, cx, cy)) > 4) far++;
            }
            Check(far == 0, "부드럽게 확대해도 커서 픽셀 색이 원본과 같음 (어긋남 " + far + "/100)");

            // 4) 속도
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 30; i++) Zoom.Render(src, dst, 300 + i, 200, 2.3, true);
            double ms = sw.Elapsed.TotalMilliseconds / 30;
            Check(ms < 25, "1920×1080 확대 한 장 " + ms.ToString("0.0") + "ms");

            // 5) 글꼴
            List<FontEntry> b = Fonts.Bundled;
            Check(b.Count >= 7, "함께 든 글꼴 " + b.Count + "개: " + Names(b));
            foreach (FontEntry f in b)
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddString("한글", f.Family, (int)Fonts.Style(f.Family, false), 40, PointF.Empty, StringFormat.GenericTypographic);
                    Check(p.GetBounds().Width > 30, "글꼴 그리기: " + f.Display);
                }
            Check(Fonts.Find("Nanum Pen").Display == "나눔손글씨 펜", "영어 이름으로 찾기");
            Check(Fonts.Find("나눔손글씨 펜").Key == "Nanum Pen", "한국어 이름으로 찾기");
            Check(Fonts.Find("없는글꼴XYZ") != null, "없는 글꼴은 기본 글꼴로");

            // 6) 단축키·설정
            Check(HotkeyKeys.Parse("Ctrl+1") == (Keys.Control | Keys.D1), "Ctrl+1 읽기");
            Check(HotkeyKeys.Problem(Keys.Control | Keys.C) != null, "Ctrl+C는 거절");
            Check(HotkeyKeys.Problem(Keys.Control | Keys.D2) == null, "Ctrl+2는 허용");
            Settings s = new Settings();
            s.HkLive = Keys.None;
            s.FontKey = "Nanum Pen";
            s.ZoomLevel = 3;
            s.Save();
            Settings s2 = Settings.Load();
            Check(s2.HkLive == Keys.None && s2.FontKey == "Nanum Pen" && Math.Abs(s2.ZoomLevel - 3) < 0.001 && s2.HkZoom == (Keys.Control | Keys.D1), "설정 저장·읽기");

            // 7) 확대 화면
            Controller ctl = new Controller(new Settings());
            Rectangle mon = new Rectangle(-30000, -30000, W, H);   // 어느 모니터에도 없는 자리(화면에 띄우지 않는다)
            Overlay ov = new Overlay(ctl, mon, src.Clone(), false);
            ov.TestCursor = new Point(W - 160, 300);
            IntPtr h = ov.Handle;
            ov.HandleKey(Keys.Up);
            ov.HandleKey(Keys.Up);
            using (Bitmap img = ov.TestImage(false)) img.Save(Path.Combine(outDir, "1-zoom.png"), ImageFormat.Png);
            Check(ov.Mode == Overlay.Kind.Zoom && ov.ZoomLevel > 1.5, "확대 단계 올리기 (배율 " + App.Num(ov.ZoomLevel) + ")");

            // 8) 확대 중 클릭 → 그리기, 펜·네모·화살표·형광펜·글자
            ov.HandleMouse(0, MouseButtons.Left, new Point(100, 100), 0);
            Check(ov.Mode == Overlay.Kind.Draw, "확대 중 클릭하면 그리기");
            Stroke(ov, Keys.None, new Point(200, 500), new Point(600, 650));
            ov.HandleKey(Keys.B);
            Stroke(ov, Keys.Control, new Point(700, 450), new Point(1000, 650));
            ov.HandleKey(Keys.G);
            Stroke(ov, Keys.Control | Keys.Shift, new Point(1100, 700), new Point(1350, 520));
            ov.HandleKey(Keys.Y | Keys.Shift);
            Stroke(ov, Keys.Shift, new Point(120, 760), new Point(900, 760));
            ov.HandleKey(Keys.O);
            Stroke(ov, Keys.Tab, new Point(1450, 420), new Point(1700, 560));
            Check(ov.ShapeCount == 5, "도형 5개 (" + ov.ShapeCount + ")");
            ov.HandleKey(Keys.Control | Keys.Z);
            Check(ov.ShapeCount == 4, "Ctrl+Z 되돌리기");
            Stroke(ov, Keys.Tab, new Point(1450, 420), new Point(1700, 560));

            ov.HandleKey(Keys.R);
            ov.TestCursor = new Point(220, 900);
            ov.HandleKey(Keys.T);
            Check(ov.Typing, "T로 글자 쓰기");
            foreach (char c in "확대해서 설명해요 Abc") ov.HandleChar(c);
            ov.HandleKey(Keys.Enter);
            foreach (char c in "두 번째 줄") ov.HandleChar(c);
            using (Bitmap img = ov.TestImage(true)) img.Save(Path.Combine(outDir, "2-typing.png"), ImageFormat.Png);
            ov.HandleKey(Keys.Escape);
            Check(!ov.Typing && ov.ShapeCount == 6, "Esc로 글자 마침 (도형 " + ov.ShapeCount + ")");

            // 글자 쓰는 중 클릭: 비어 있으면 자리만 옮기고, 쓴 글자가 있으면 확정 후 그 자리에서 새 글자 (글자 모드 유지)
            int before = ov.ShapeCount;
            ov.HandleKey(Keys.T);
            Check(ov.Typing && !ov.TextPlaced, "T → 아직 글자 커서 없음 (쓸 자리 클릭 기다림)");
            Check(ov.Cursor != Cursors.IBeam && ov.Cursor != Cursors.Default, "T → 마우스 커서가 글자 색 막대");
            using (Bitmap cb = new Bitmap(160, 160))
            {
                using (Graphics g = Graphics.FromImage(cb)) { g.Clear(Color.FromArgb(40, 42, 48)); ov.Cursor.DrawStretched(g, new Rectangle(0, 0, 160, 160)); }
                cb.Save(Path.Combine(outDir, "6-text-cursor.png"), ImageFormat.Png);
            }
            ov.HandleMouse(1, MouseButtons.None, new Point(700, 700), 0);
            Check(!ov.TextPlaced, "마우스를 움직여도 글자 커서가 따라오지 않음");
            ov.HandleMouse(0, MouseButtons.Left, new Point(300, 300), 0);
            ov.HandleMouse(2, MouseButtons.Left, new Point(300, 300), 0);
            Check(ov.Typing && ov.TextPlaced && ov.ShapeCount == before, "클릭 → 그 자리에 글자 커서");
            foreach (char c in "첫째") ov.HandleChar(c);
            ov.HandleMouse(0, MouseButtons.Left, new Point(300, 420), 0);
            ov.HandleMouse(2, MouseButtons.Left, new Point(300, 420), 0);
            Check(ov.Typing && ov.ShapeCount == before + 1, "글자 뒤 클릭 → 확정하고 새 글자 (" + ov.ShapeCount + ")");
            ov.HandleMouse(0, MouseButtons.Right, new Point(300, 420), 0);
            ov.HandleMouse(2, MouseButtons.Right, new Point(300, 420), 0);
            Check(!ov.Typing && ov.Mode == Overlay.Kind.Draw, "오른쪽 클릭 → 글자 쓰기만 마침");
            ov.HandleKey(Keys.Control | Keys.Z);

            ov.TestCursor = new Point(1200, 860);
            ov.HandleKey(Keys.B);
            ov.HandleKey(Keys.T);
            ov.HandleKey(Keys.Tab);   // 다음 글꼴
            ov.HandleKey(Keys.Up);    // 크게
            foreach (char c in "나눔손글씨 펜으로") ov.HandleChar(c);
            ov.HandleKey(Keys.Escape);
            using (Bitmap img = ov.TestImage(false)) img.Save(Path.Combine(outDir, "3-draw.png"), ImageFormat.Png);

            ov.HandleKey(Keys.W);
            using (Bitmap img = ov.TestImage(false)) img.Save(Path.Combine(outDir, "4-whiteboard.png"), ImageFormat.Png);
            ov.HandleKey(Keys.E);
            Check(ov.ShapeCount == 0, "E 모두 지우기");
            ov.HandleKey(Keys.Control | Keys.Z);
            Check(ov.ShapeCount == 7, "지운 것 되돌리기 (" + ov.ShapeCount + ")");
            // 복사(Ctrl+C): 그린 것까지 들어간 화면 전체가 불투명 그림 + PNG로 (시스템 클립보드는 건드리지 않는다)
            using (Bitmap shot = ov.TestImage(false))
            {
                DataObject data = Overlay.ClipboardData(shot);
                Bitmap cb = data.GetData(DataFormats.Bitmap) as Bitmap;
                MemoryStream pngData = data.GetData("PNG") as MemoryStream;
                bool ok = cb != null && pngData != null && cb.Width == W && cb.Height == H;
                if (ok)
                {
                    Color a = shot.GetPixel(400, 560), c = cb.GetPixel(400, 560);
                    using (Bitmap fromPng = new Bitmap(pngData))
                    {
                        Color p = fromPng.GetPixel(400, 560);
                        ok = c.A == 255 && p.A == 255 && a.R == c.R && a.G == c.G && a.B == c.B && p.R == a.R && p.G == a.G && p.B == a.B && fromPng.Width == W;
                    }
                }
                Check(ok, "Ctrl+C 복사 데이터 = 그린 화면 전체 (불투명 그림 + PNG)");
            }

            // 한/영: 글자 모드에 들어가면 Hangul 상태로 맞추고, 나올 때 바뀐 상태를 기억한다
            if (((long)Native.GetKeyboardLayout(0) & 0xFFFF) == 0x0412)
            {
                ov.Hangul = true;
                ov.HandleKey(Keys.T);
                Check(ov.TestReadHangul() == true, "글자 모드가 한글 상태로 시작 (쓰던 창이 한글일 때)");
                ov.HandleKey(Keys.Escape);
                ov.Hangul = false;
                ov.HandleKey(Keys.T);
                Check(ov.TestReadHangul() == false, "글자 모드가 영문 상태로 시작 (쓰던 창이 영문일 때)");
                ov.HandleKey(Keys.Escape);
            }
            else log.AppendLine("skip 한/영 시험 (한국어 자판이 아님)");
            ov.HandleKey(Keys.Escape);
            Check(ov.Mode == Overlay.Kind.Zoom && ov.ShapeCount == 0, "Esc로 그리기 끝 → 확대로 돌아감");
            ov.ForceClose();
            ov.Dispose();

            // 9) 휴식 타이머
            BreakTimer bt = new BreakTimer(ctl, mon, src.Clone());
            using (Bitmap img = bt.TestImage()) img.Save(Path.Combine(outDir, "5-break.png"), ImageFormat.Png);
            Check(bt.TimeText().StartsWith("10:00") || bt.TimeText().StartsWith("09:5"), "휴식 타이머 " + bt.TimeText());
            bt.Dispose();

            // 9b) AI 연결이 쓰는 입구: 확대 → 원래 화면 좌표로 그리기 (창 없이)
            {
                Overlay o2 = new Overlay(ctl, mon, src.Clone(), false);
                IntPtr h2 = o2.Handle;
                o2.ApiMoveCursor(new Point(mon.X + 1000, mon.Y + 500));
                o2.ApiZoomTo(3, false);
                Shape bx = new Shape { Tool = Tool.Rect, Color = Ink.Colors[0], Width = 4 };
                bx.Pts.Add(new PointF(mon.X + 960, mon.Y + 480));
                bx.Pts.Add(new PointF(mon.X + 1040, mon.Y + 540));
                o2.ApiAddShapes(new List<Shape> { bx }, new List<bool> { false });
                using (Bitmap bi = o2.ApiImage())
                {
                    bi.Save(Path.Combine(outDir, "7-api-box.png"), ImageFormat.Png);
                    Color bg = bi.GetPixel(50, 50);
                    Check(o2.Mode == Overlay.Kind.Draw && bg.R > 200 && bg.G > 200, "API: 확대 화면을 얼린 그림 위에 그림 (배경 " + bg.R + "," + bg.G + "," + bg.B + ")");
                    double x0 = 1000.5 * (1 - 1.0 / 3);
                    int ex = (int)Math.Round((960 - x0) * 3);
                    Color e = bi.GetPixel(ex + 1, 500);
                    Check(e.R > 200 && e.G < 90, "API: 네모 왼쪽 변이 (960 - 원점) × 3 = " + ex + "에 옴");
                }
                o2.ForceClose();
                o2.Dispose();
            }

            // 10) 설정 창을 만들고 닫을 수 있다(창 핸들 전에 BeginInvoke 하던 버그 되풀이 방지)
            bool settingsOk = true;
            try
            {
                using (SettingsForm sf = new SettingsForm(ctl))
                {
                    IntPtr sh = sf.Handle;
                }
            }
            catch (Exception ex) { settingsOk = false; log.AppendLine("     " + ex.Message); }
            Check(settingsOk, "설정 창 만들기");

            src.Dispose();
            dst.Dispose();
        }

        // ---------------- AI 연결(MCP) ----------------
        // `--mcp` 프로세스를 시험 모드(WEZOOM_DATA·가짜 모니터·가짜 화면 그림)로 띄워 JSON-RPC를 실제로 주고받는다.
        // 그러면 앱이 알림 영역 모드로 따로 켜진다(시험 단축키 없음, 이름 다른 파이프·뮤텍스라 설치판과 겹치지 않는다).

        static Process mcpProc;
        static Stream mcpOut;
        static int rpcId;

        static string ReadRawLine(Stream s, int timeoutMs)
        {
            // BOM이 붙었는지도 보려고 바이트로 읽는다
            List<byte> buf = new List<byte>();
            DateTime until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            byte[] one = new byte[1];
            while (DateTime.UtcNow < until)
            {
                System.Threading.Tasks.Task<int> t = s.ReadAsync(one, 0, 1);
                if (!t.Wait(Math.Max(1, (int)(until - DateTime.UtcNow).TotalMilliseconds))) break;
                if (t.Result == 0) break;
                if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(buf.ToArray());
                buf.Add(one[0]);
            }
            return null;
        }

        static string lastRawReply;

        static Dictionary<string, object> Rpc(string method, Dictionary<string, object> prm, int timeoutMs)
        {
            Dictionary<string, object> req = new Dictionary<string, object>();
            req["jsonrpc"] = "2.0";
            req["id"] = ++rpcId;
            req["method"] = method;
            if (prm != null) req["params"] = prm;
            byte[] data = new UTF8Encoding(false).GetBytes(Json.Write(req) + "\n");
            mcpProc.StandardInput.BaseStream.Write(data, 0, data.Length);
            mcpProc.StandardInput.BaseStream.Flush();
            string line = ReadRawLine(mcpOut, timeoutMs);
            lastRawReply = line;
            return line == null ? null : Json.Obj(Json.Parse(line.TrimStart('\uFEFF')));
        }

        static Dictionary<string, object> Call(string tool, string argsJson, out string text, out bool isError, out Bitmap image)
        {
            Dictionary<string, object> prm = new Dictionary<string, object>();
            prm["name"] = tool;
            prm["arguments"] = Json.Parse(argsJson);
            Dictionary<string, object> r = Rpc("tools/call", prm, 60000);
            text = ""; isError = true; image = null;
            Dictionary<string, object> res = r == null ? null : Json.Obj(Json.Get(r, "result"));
            if (res == null) { text = r == null ? "(답 없음)" : Json.Write(r); return r; }
            isError = Json.Bool(res, "isError", false);
            foreach (object c in Json.Arr(Json.Get(res, "content")))
            {
                Dictionary<string, object> co = Json.Obj(c);
                if (Json.Str(co, "type") == "text") text += Json.Str(co, "text");
                else if (Json.Str(co, "type") == "image" && Json.Str(co, "mimeType") == "image/png")
                    using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(Json.Str(co, "data")))) image = new Bitmap(ms);
            }
            return r;
        }

        // 이미지에서 (y 줄) 가로로 훑어 빨강 같은 첫 칸의 x. 없으면 -1
        static int FirstRed(Bitmap b, int y, int x0, int x1)
        {
            for (int x = Math.Max(0, x0); x <= Math.Min(b.Width - 1, x1); x++)
            {
                Color c = b.GetPixel(x, y);
                if (c.R > 200 && c.G < 90 && c.B < 90) return x;
            }
            return -1;
        }

        static bool AnyRed(Bitmap b, Rectangle r)
        {
            for (int y = Math.Max(0, r.Top); y < Math.Min(b.Height, r.Bottom); y += 2)
                if (FirstRed(b, y, r.Left, r.Right) >= 0) return true;
            return false;
        }

        static string Mode(string stateText)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(stateText, @"""mode"":\s*""(\w+)""");
            return m.Success ? m.Groups[1].Value : "?";
        }

        static void McpBody(string outDir)
        {
            const int W = 1920, H = 1080, OX = -30000, OY = -30000;
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            string mcpData = Path.Combine(outDir, "mcp-data");
            string pic = Path.Combine(outDir, "mcp-input.png");
            using (Bitmap bm = TestPicture(W, H)) bm.Save(pic, ImageFormat.Png);
            string realClaude = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json");
            bool hadWezoomBefore = File.Exists(realClaude) && File.ReadAllText(realClaude).Contains("\"wezoom\"");

            // 앱 프로세스는 --mcp가 띄운다. 끝에 정리하려고 지금 떠 있는 같은 exe의 pid를 적어 둔다.
            HashSet<int> before = new HashSet<int>();
            foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))) before.Add(p.Id);

            ProcessStartInfo psi = new ProcessStartInfo(exe, "--mcp")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true,
                WorkingDirectory = outDir
            };
            psi.EnvironmentVariables["WEZOOM_DATA"] = mcpData;
            psi.EnvironmentVariables["WEZOOM_TEST_MONITOR"] = "-30000,-30000," + W + "," + H;
            psi.EnvironmentVariables["WEZOOM_TEST_IMAGE"] = pic;
            mcpProc = Process.Start(psi);
            mcpOut = mcpProc.StandardOutput.BaseStream;
            string text; bool err; Bitmap img;
            try
            {
                // initialize
                Dictionary<string, object> init = new Dictionary<string, object>();
                init["protocolVersion"] = "2025-06-18";
                init["capabilities"] = new Dictionary<string, object>();
                init["clientInfo"] = new Dictionary<string, object> { { "name", "selftest" }, { "version", "1" } };
                Dictionary<string, object> r = Rpc("initialize", init, 15000);
                Dictionary<string, object> res = r == null ? null : Json.Obj(Json.Get(r, "result"));
                bool initOk = res != null && Json.Str(res, "protocolVersion") == "2025-06-18"
                    && Json.Str(Json.Obj(Json.Get(res, "serverInfo")), "name") == "wezoom"
                    && Json.Str(Json.Obj(Json.Get(res, "serverInfo")), "version") == App.Version
                    && Json.Obj(Json.Get(res, "capabilities")) != null && Json.Obj(Json.Get(Json.Obj(Json.Get(res, "capabilities")), "tools")) != null;
                Check(initOk, "MCP initialize: 프로토콜 버전을 돌려주고 serverInfo wezoom " + App.Version);
                Check(lastRawReply != null && lastRawReply.Length > 0 && lastRawReply[0] == '{', "MCP 표준 출력에 BOM이 없음");

                byte[] note = new UTF8Encoding(false).GetBytes("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n");
                mcpProc.StandardInput.BaseStream.Write(note, 0, note.Length);
                mcpProc.StandardInput.BaseStream.Flush();
                r = Rpc("ping", null, 10000);
                Check(r != null && Json.Get(r, "id") != null && Json.Get(r, "id").ToString() == rpcId.ToString() && Json.Obj(Json.Get(r, "result")) != null, "알림(initialized)에는 답이 없고 ping에는 답함");
                r = Rpc("nope/nothing", null, 10000);
                Check(r != null && Json.Obj(Json.Get(r, "error")) != null && Json.Get(Json.Obj(Json.Get(r, "error")), "code").ToString() == "-32601", "모르는 메서드는 -32601");
                Dictionary<string, object> badTool = new Dictionary<string, object>();
                badTool["name"] = "없는도구";
                r = Rpc("tools/call", badTool, 10000);
                Check(r != null && Json.Obj(Json.Get(r, "error")) != null && Json.Get(Json.Obj(Json.Get(r, "error")), "code").ToString() == "-32602", "모르는 도구는 -32602");

                r = Rpc("tools/list", null, 10000);
                List<string> names = new List<string>();
                bool schemaOk = true;
                foreach (object t in Json.Arr(Json.Get(Json.Obj(Json.Get(r, "result")), "tools")))
                {
                    Dictionary<string, object> to = Json.Obj(t);
                    names.Add(Json.Str(to, "name"));
                    if (string.IsNullOrEmpty(Json.Str(to, "description")) || Json.Str(Json.Obj(Json.Get(to, "inputSchema")), "type") != "object") schemaOk = false;
                }
                Check(string.Join(",", names.ToArray()) == "screens,zoom,live_zoom,draw,clear,end,snapshot" && schemaOk, "tools/list: 도구 7개와 설명·스키마 (" + string.Join(",", names.ToArray()) + ")");

                // screens (앱이 이때 켜진다)
                Call("screens", "{}", out text, out err, out img);
                Dictionary<string, object> sc = err ? null : Json.Obj(Json.Parse(text));
                List<object> scr = sc == null ? null : Json.Arr(Json.Get(sc, "screens"));
                Dictionary<string, object> s0 = scr == null || scr.Count == 0 ? null : Json.Obj(scr[0]);
                double sw, sh; bool b0;
                Check(!err && s0 != null && Json.Num(s0, "width", out sw, out b0) && sw == W && Json.Num(s0, "height", out sh, out b0) && sh == H && Json.Bool(s0, "primary", false)
                    && Json.Obj(Json.Get(sc, "state")) != null, "screens: 모니터 경계·배율·주 모니터·상태 (" + text.Replace("\n", " ").Replace("  ", "") + ")");

                // 확대: (1000, 500)을 3배, 커서 고정
                const double Z = 3, CX = 1000, CY = 500;   // 모니터 안 좌표. API에는 모니터 왼쪽 위(-30000,-30000)를 더해 가상 화면 좌표로 보낸다
                Call("zoom", "{\"x\":" + (OX + 1000) + ",\"y\":" + (OY + 500) + ",\"level\":3,\"animate\":false}", out text, out err, out img);
                Check(!err && Mode(text) == "zoom", "zoom: 확대 중 상태 (" + Shorten(text) + ")");
                Call("zoom", "{\"x\":\"abc\",\"y\":500}", out text, out err, out img);
                Check(err, "zoom: 숫자가 아닌 x는 오류");
                Call("zoom", "{\"x\":" + (OX + 10) + ",\"y\":" + (OY + 10) + ",\"level\":99}", out text, out err, out img);
                Check(err, "zoom: 배율 범위 밖은 오류");
                Call("snapshot", "{}", out text, out err, out img);
                bool snapOk = !err && img != null && Math.Max(img.Width, img.Height) == 1568 && Math.Abs((double)img.Width / img.Height - (double)W / H) < 0.01;
                Check(snapOk, "snapshot: 긴 변 1568 이내로 줄인 PNG" + (img != null ? " (" + img.Width + "×" + img.Height + ")" : "") + " / " + Shorten(text));
                double k = img != null ? (double)img.Width / W : 1;
                if (img != null) { img.Save(Path.Combine(outDir, "mcp-1-zoom.png"), ImageFormat.Png); img.Dispose(); }

                // 확대 중 그린 네모 = 원래 화면 좌표의 그 자리: (960,480)-(1040,540) 빨강
                Call("draw", "{\"shapes\":[{\"type\":\"box\",\"x\":" + (OX + 960) + ",\"y\":" + (OY + 480) + ",\"w\":80,\"h\":60,\"color\":\"red\",\"size\":4}]}", out text, out err, out img);
                Check(!err && Mode(text) == "draw" && text.Contains("\"shapes\":1"), "draw: 네모 1개, 그리기 상태 (" + Shorten(text) + ")");
                Call("snapshot", "{}", out text, out err, out img);
                if (img != null)
                {
                    img.Save(Path.Combine(outDir, "mcp-2-box.png"), ImageFormat.Png);
                    double x0 = (CX + 0.5) * (1 - 1 / Z), y0 = (CY + 0.5) * (1 - 1 / Z);
                    int ex = (int)Math.Round((960 - x0) * Z * k), ey = (int)Math.Round((510 - y0) * Z * k);
                    int hit = FirstRed(img, ey, ex - 8, ex + 8);
                    Check(hit >= 0 && Math.Abs(hit - ex) <= 4, "확대 중 그린 네모의 왼쪽 변이 원래 화면 좌표의 자리에 옴 (기대 x≈" + ex + ", 찾은 x=" + hit + ")");
                    int topY = (int)Math.Round((480 - y0) * Z * k), hx = (int)Math.Round((1000 - x0) * Z * k);
                    int topHit = -1;
                    for (int yy = topY - 8; yy <= topY + 8; yy++) { Color c = img.GetPixel(hx, Math.Max(0, Math.Min(img.Height - 1, yy))); if (c.R > 200 && c.G < 90 && c.B < 90) { topHit = yy; break; } }
                    Check(topHit >= 0 && Math.Abs(topHit - topY) <= 4, "네모의 윗변도 같은 자리 (기대 y≈" + topY + ", 찾은 y=" + topHit + ")");
                    Check(!AnyRed(img, new Rectangle(0, 0, 60, 60)), "그 밖의 자리에는 빨강이 없음");
                    img.Dispose();
                }

                // 여러 도형
                string shapes = "{\"shapes\":["
                    + "{\"type\":\"ellipse\",\"x\":" + (OX + 1120) + ",\"y\":" + (OY + 420) + ",\"w\":120,\"h\":70,\"color\":\"blue\",\"size\":4},"
                    + "{\"type\":\"arrow\",\"x1\":" + (OX + 1100) + ",\"y1\":" + (OY + 600) + ",\"x2\":" + (OX + 1030) + ",\"y2\":" + (OY + 545) + ",\"color\":\"#00A848\",\"size\":5},"
                    + "{\"type\":\"line\",\"x1\":" + (OX + 900) + ",\"y1\":" + (OY + 560) + ",\"x2\":" + (OX + 1100) + ",\"y2\":" + (OY + 560) + ",\"color\":\"orange\"},"
                    + "{\"type\":\"pen\",\"points\":[[" + (OX + 900) + "," + (OY + 450) + "],[" + (OX + 920) + "," + (OY + 430) + "],[" + (OX + 940) + "," + (OY + 450) + "],[" + (OX + 960) + "," + (OY + 430) + "]],\"color\":\"pink\"},"
                    + "{\"type\":\"highlight\",\"x\":" + (OX + 900) + ",\"y\":" + (OY + 500) + ",\"w\":150,\"h\":24},"
                    + "{\"type\":\"text\",\"text\":\"여기를 보세요\nHere\",\"x\":" + (OX + 900) + ",\"y\":" + (OY + 380) + ",\"size\":44,\"color\":\"red\",\"outline\":true}]}";
                Call("draw", shapes, out text, out err, out img);
                Check(!err && text.Contains("\"shapes\":7"), "draw: 동그라미·화살표·선·펜·형광펜·글자 (" + Shorten(text) + ")");
                Call("snapshot", "{}", out text, out err, out img);
                if (img != null) { img.Save(Path.Combine(outDir, "mcp-3-shapes.png"), ImageFormat.Png); img.Dispose(); }

                // 틀린 도형이 하나라도 있으면 아무것도 그리지 않는다
                Call("draw", "{\"shapes\":[{\"type\":\"box\",\"x\":1,\"y\":1,\"w\":5,\"h\":5},{\"type\":\"star\"}]}", out text, out err, out img);
                Check(err && text.Contains("shapes[1]") && text.Contains("star"), "draw: 틀린 도형은 어느 것인지 알리고 아무것도 그리지 않음 (" + Shorten(text) + ")");
                Call("draw", "{\"shapes\":[{\"type\":\"box\",\"x\":1,\"y\":1,\"w\":-5,\"h\":5}]}", out text, out err, out img);
                Check(err, "draw: 크기가 0 이하면 오류");
                Call("draw", "{\"shapes\":[{\"type\":\"box\",\"x\":1,\"y\":1,\"w\":5,\"h\":5,\"color\":\"검정색깔\"}]}", out text, out err, out img);
                Check(err, "draw: 모르는 색은 오류");
                Call("screens", "{}", out text, out err, out img);
                Check(text.Contains("\"shapes\": 7"), "틀린 요청 뒤에도 도형은 그대로 7개 (" + Shorten(text.Replace("  ", "")) + ")");

                Call("clear", "{}", out text, out err, out img);
                Check(!err && text.Contains("\"shapes\":0") && Mode(text) == "draw", "clear: 모두 지움, 그리기 화면은 그대로 (" + Shorten(text) + ")");
                Call("snapshot", "{}", out text, out err, out img);
                if (img != null) { Check(!AnyRed(img, new Rectangle(0, 0, img.Width, img.Height)), "clear 뒤 화면에 빨강이 없음"); img.Dispose(); }

                Call("live_zoom", "{\"level\":2}", out text, out err, out img);
                Check(err, "live_zoom: 확대·그리기 중에는 쓸 수 없다고 알림");

                // 다시 확대하면 그리기에서 확대로 돌아가 배율·자리를 바꾼다
                Call("zoom", "{\"x\":" + (OX + 400) + ",\"y\":" + (OY + 300) + ",\"level\":4,\"animate\":false}", out text, out err, out img);
                Check(!err && Mode(text) == "zoom" && text.Contains("\"level\":4"), "zoom: 그리기 중 다시 부르면 확대로 돌아가 배율 4 (" + Shorten(text) + ")");

                Call("end", "{\"animate\":false}", out text, out err, out img);
                Call("screens", "{}", out text, out err, out img);
                Check(Mode(text) == "none", "end: 원래 화면으로 (" + Mode(text) + ")");
                Call("end", "{}", out text, out err, out img);
                Check(!err && text.Contains("이미"), "end: 이미 끝났으면 그렇다고 알림");

                // 확대 없이 바로 그리기(배율 1): 좌표가 그대로 맞는다
                Call("draw", "{\"shapes\":[{\"type\":\"box\",\"x\":" + (OX + 100) + ",\"y\":" + (OY + 200) + ",\"w\":300,\"h\":200,\"color\":\"red\",\"size\":6}]}", out text, out err, out img);
                Check(!err && Mode(text) == "draw", "draw: 확대 없이 바로 그리기 (" + Shorten(text) + ")");
                Call("snapshot", "{}", out text, out err, out img);
                if (img != null)
                {
                    k = (double)img.Width / W;
                    int ex = (int)Math.Round(100 * k), ey = (int)Math.Round(300 * k);
                    int hit = FirstRed(img, ey, ex - 6, ex + 6);
                    Check(hit >= 0 && Math.Abs(hit - ex) <= 4, "배율 1 그리기도 좌표 그대로 (기대 x≈" + ex + ", 찾은 x=" + hit + ")");
                    img.Save(Path.Combine(outDir, "mcp-4-direct.png"), ImageFormat.Png);
                    img.Dispose();
                }
                Call("end", "{\"animate\":false}", out text, out err, out img);
                Call("snapshot", "{}", out text, out err, out img);
                Check(!err && img != null && text.Contains("확대·그리기 없음"), "snapshot: 확대·그리기가 없을 때도 지금 화면을 돌려줌");
                if (img != null) img.Dispose();

                // 파이프는 지금 사용자만: 이 프로세스(같은 사용자)는 열 수 있다. 끝내기 요청으로 앱을 닫는다.
                string saved = Environment.GetEnvironmentVariable("WEZOOM_DATA");
                Environment.SetEnvironmentVariable("WEZOOM_DATA", mcpData);
                try
                {
                    Dictionary<string, object> resp;
                    string fail = Pipe.Call(exe, "quit", new Dictionary<string, object>(), out resp);
                    Check(fail == null && !Json.Bool(resp, "error", true), "앱 파이프로 직접 요청(시험 모드의 끝내기)");
                    System.Threading.Thread.Sleep(1500);
                    NamedPipeProbe probe = new NamedPipeProbe();
                    Check(!probe.Open(), "앱이 끝나면 파이프도 닫힘");
                }
                finally { Environment.SetEnvironmentVariable("WEZOOM_DATA", saved); }
            }
            finally
            {
                try { if (!mcpProc.HasExited) { mcpProc.StandardInput.Close(); if (!mcpProc.WaitForExit(3000)) mcpProc.Kill(); } } catch { }
                foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                {
                    try
                    {
                        if (before.Contains(p.Id) || p.Id == Process.GetCurrentProcess().Id) continue;
                        if (!string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!p.WaitForExit(2000)) { p.Kill(); log.AppendLine("     (시험이 띄운 wezoom이 안 꺼져 강제로 끝냄)"); }
                    }
                    catch { }
                }
            }

            ConnectBody(outDir, exe, hadWezoomBefore, realClaude);
        }

        static string Shorten(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return s.Length > 130 ? s.Substring(0, 130) + "…" : s;
        }

        // 지금 사용자의 시험 파이프를 열어 볼 수 있나
        class NamedPipeProbe
        {
            public bool Open()
            {
                string saved = Environment.GetEnvironmentVariable("WEZOOM_DATA");
                Environment.SetEnvironmentVariable("WEZOOM_DATA", Path.Combine(Path.GetDirectoryName(App.DataDir), "mcp-data"));
                try
                {
                    using (System.IO.Pipes.NamedPipeClientStream c = new System.IO.Pipes.NamedPipeClientStream(".", ApiServer.PipeName(), System.IO.Pipes.PipeDirection.InOut))
                    {
                        try { c.Connect(300); return true; } catch { return false; }
                    }
                }
                finally { Environment.SetEnvironmentVariable("WEZOOM_DATA", saved); }
            }
        }

        // ---------------- AI 연결 메뉴 (가짜 설정 폴더로) ----------------

        static void ConnectBody(string outDir, string exe, bool hadWezoomBefore, string realClaude)
        {
            string dir = Path.Combine(outDir, "connect");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            string fakeExe = "C:\\Program Files\\wezoom test\\wezoom.exe";

            // Claude Desktop: 임시 설정 파일
            string cfg = Path.Combine(dir, "claude_desktop_config.json");
            string original = "{\r\n  \"preferences\": { \"a\": 1, \"big\": 12345678901234, \"f\": 1.50, \"s\": \"한글 \\\"따옴표\\\"\" },\r\n  \"mcpServers\": { \"other\": { \"command\": \"x\", \"args\": [\"1\"] } }\r\n}";
            File.WriteAllText(cfg, original, new UTF8Encoding(true));
            List<string> paths = new List<string> { cfg, Path.Combine(dir, "없는폴더", "claude_desktop_config.json") };
            AiResult ar = AiConnect.ConnectDesktop(fakeExe, paths);
            Dictionary<string, object> after = Json.Obj(Json.Parse(File.ReadAllText(cfg, Encoding.UTF8).TrimStart('\uFEFF')));
            Dictionary<string, object> servers = Json.Obj(Json.Get(after, "mcpServers"));
            Dictionary<string, object> mine = Json.Obj(Json.Get(servers, "wezoom"));
            Check(ar.Ok && mine != null && Json.Str(mine, "command") == fakeExe && Json.Arr(Json.Get(mine, "args")).Count == 1 && (string)Json.Arr(Json.Get(mine, "args"))[0] == "--mcp", "Desktop 연결: mcpServers.wezoom 추가 (" + ar.Message + ")");
            Check(servers.ContainsKey("other") && Json.Get(Json.Obj(Json.Get(after, "preferences")), "big").ToString() == "12345678901234" && Json.Get(Json.Obj(Json.Get(after, "preferences")), "f").ToString() == "1.50"
                && Json.Str(Json.Obj(Json.Get(after, "preferences")), "s") == "한글 \"따옴표\"", "Desktop 연결: 다른 항목·숫자·한글은 그대로");
            Check(File.Exists(cfg + ".wezoom-backup") && File.ReadAllText(cfg + ".wezoom-backup", Encoding.UTF8).TrimStart('\uFEFF') == original, "Desktop 연결: .wezoom-backup에 원래 파일");
            Check(!Directory.Exists(Path.Combine(dir, "없는폴더")), "Desktop 연결: 없는 폴더(깔려 있지 않은 자리)는 새로 만들지 않음");
            Check(AiConnect.IsDesktopConnected(paths), "Desktop 연결 여부 읽기");
            // 두 번 연결해도 한 항목
            AiConnect.ConnectDesktop(fakeExe + "2", paths);
            after = Json.Obj(Json.Parse(File.ReadAllText(cfg, Encoding.UTF8).TrimStart('\uFEFF')));
            Check(Json.Str(Json.Obj(Json.Get(Json.Obj(Json.Get(after, "mcpServers")), "wezoom")), "command") == fakeExe + "2" && Json.Obj(Json.Get(after, "mcpServers")).Count == 2, "Desktop 다시 연결: 새 위치로 바뀌고 항목은 그대로 두 개");
            ar = AiConnect.DisconnectDesktop(paths);
            after = Json.Obj(Json.Parse(File.ReadAllText(cfg, Encoding.UTF8).TrimStart('\uFEFF')));
            Check(ar.Ok && !Json.Obj(Json.Get(after, "mcpServers")).ContainsKey("wezoom") && Json.Obj(Json.Get(after, "mcpServers")).ContainsKey("other"), "Desktop 연결 끊기: wezoom만 뺌");
            ar = AiConnect.DisconnectDesktop(paths);
            Check(!ar.Ok, "Desktop 연결 끊기: 없으면 그렇다고 알림");
            // 깨진 설정은 건드리지 않는다
            string broken = Path.Combine(dir, "broken", "claude_desktop_config.json");
            Directory.CreateDirectory(Path.GetDirectoryName(broken));
            File.WriteAllText(broken, "{ \"mcpServers\": { oops");
            ar = AiConnect.ConnectDesktop(fakeExe, new List<string> { broken });
            Check(!ar.Ok && File.ReadAllText(broken) == "{ \"mcpServers\": { oops" && !File.Exists(broken + ".wezoom-backup"), "Desktop 연결: 깨진 설정은 그대로 두고 이유를 알림");
            ar = AiConnect.ConnectDesktop(fakeExe, new List<string> { Path.Combine(dir, "none", "claude_desktop_config.json") });
            Check(!ar.Ok && ar.Message.Contains("찾지 못"), "Desktop 연결: Claude Desktop이 없으면 알림");

            // 명령줄 따옴표
            Check(AiConnect.QuoteArg("a\"b\\") == "\"a\\\"b\\\\\"", "명령줄 따옴표 처리");

            // Claude Code: CLAUDE_CONFIG_DIR을 임시 폴더로 (사용자의 실제 ~/.claude.json은 건드리지 않는다)
            string claude = AiConnect.FindClaude();
            if (claude == null) { log.AppendLine("skip Claude Code 연결 시험 (claude.exe를 찾지 못함)"); }
            else
            {
                string cdir = Path.Combine(dir, "claude-config");
                Directory.CreateDirectory(cdir);
                string savedDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", cdir);
                try
                {
                    ar = AiConnect.ConnectCode(fakeExe, claude);
                    string cj = Path.Combine(cdir, ".claude.json");
                    Dictionary<string, object> c = File.Exists(cj) ? Json.Obj(Json.Parse(File.ReadAllText(cj, Encoding.UTF8).TrimStart('\uFEFF'))) : null;
                    Dictionary<string, object> me = c == null ? null : Json.Obj(Json.Get(Json.Obj(Json.Get(c, "mcpServers")), "wezoom"));
                    Check(ar.Ok && me != null && Json.Str(me, "type") == "stdio" && Json.Str(me, "command") == fakeExe && (string)Json.Arr(Json.Get(me, "args"))[0] == "--mcp",
                        "Code 연결: claude mcp add-json으로 가짜 설정 폴더에 등록 (" + ar.Message + ")");
                    ar = AiConnect.ConnectCode(fakeExe + "2", claude);
                    c = Json.Obj(Json.Parse(File.ReadAllText(cj, Encoding.UTF8).TrimStart('\uFEFF')));
                    Check(ar.Ok && Json.Str(Json.Obj(Json.Get(Json.Obj(Json.Get(c, "mcpServers")), "wezoom")), "command") == fakeExe + "2", "Code 다시 연결: 새 위치로 바뀜");
                    ar = AiConnect.DisconnectCode(claude);
                    c = Json.Obj(Json.Parse(File.ReadAllText(cj, Encoding.UTF8).TrimStart('\uFEFF')));
                    Dictionary<string, object> srv = Json.Obj(Json.Get(c, "mcpServers"));
                    Check(ar.Ok && (srv == null || !srv.ContainsKey("wezoom")), "Code 연결 끊기: 가짜 설정 폴더에서 뺌");
                }
                finally { Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", savedDir); }
            }
            AiResult nf = AiConnect.ConnectCode(fakeExe, "C:\\없는\\claude.exe");
            Check(!nf.Ok, "Code 연결: 실행 파일이 틀리면 실패로 보고");
            AiResult none = new AiResult();
            string clip = AiConnect.ServerJson(fakeExe);
            Check(clip.Contains("\"args\":[\"--mcp\"]") && clip.Contains("\"type\":\"stdio\"") && clip.Contains("C:\\\\Program Files\\\\wezoom test\\\\wezoom.exe"), "Code 연결 JSON: stdio·--mcp·exe 경로");
            bool hasNow = File.Exists(realClaude) && File.ReadAllText(realClaude).Contains("\"wezoom\"");
            Check(hasNow == hadWezoomBefore, "사용자의 실제 ~/.claude.json은 시험 전후 wezoom 항목이 그대로");
        }

        static void Stroke(Overlay ov, Keys mods, Point a, Point b)
        {
            ov.TestMods = mods;
            ov.HandleMouse(0, MouseButtons.Left, a, 0);
            for (int i = 1; i <= 12; i++)
            {
                double t = i / 12.0;
                int x = (int)(a.X + (b.X - a.X) * t), y = (int)(a.Y + (b.Y - a.Y) * t + (mods == Keys.None ? Math.Sin(t * 6) * 40 : 0));
                ov.HandleMouse(1, MouseButtons.Left, new Point(x, y), 0);
            }
            ov.HandleMouse(2, MouseButtons.Left, b, 0);
            ov.TestMods = null;
        }

        static string Names(List<FontEntry> list)
        {
            List<string> n = new List<string>();
            foreach (FontEntry f in list) n.Add(f.Display);
            return string.Join(", ", n.ToArray());
        }

        static unsafe uint Px(Dib d, int x, int y) { return ((uint*)d.Bits.ToPointer())[(long)y * d.W + x] & 0xFFFFFF; }

        static int Diff(uint a, uint b)
        {
            int m = 0;
            for (int s = 0; s < 24; s += 8) m = Math.Max(m, Math.Abs((int)((a >> s) & 255) - (int)((b >> s) & 255)));
            return m;
        }

        static unsafe bool Same(Dib a, Dib b)
        {
            Native.GdiFlush();
            uint* pa = (uint*)a.Bits.ToPointer(), pb = (uint*)b.Bits.ToPointer();
            long n = (long)a.W * a.H;
            for (long i = 0; i < n; i++) if ((pa[i] & 0xFFFFFF) != (pb[i] & 0xFFFFFF)) return false;
            return true;
        }
    }
}
