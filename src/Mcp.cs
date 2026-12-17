// AI 연결(MCP) — `wezoom.exe --mcp` (표준 입출력 MCP 서버)와, 떠 있는 wezoom 앱으로 요청을 넘기는 이름 있는 파이프.
//
//   AI(Claude Code·Claude Desktop) ⇄ [--mcp 프로세스: JSON-RPC 한 줄씩] ⇄ 파이프 ⇄ [알림 영역에 떠 있는 wezoom 앱: Api.cs]
//
// --mcp 프로세스는 직접 일하지 않는다. 앱이 꺼져 있으면 알림 영역 모드로 켜고 파이프가 열릴 때까지(최대 10초) 기다린다.
// 파이프는 지금 사용자만 열 수 있다(PipeSecurity). 시험(WEZOOM_DATA)에서는 이름을 달리해 설치판과 겹치지 않는다.
// 표준 출력은 BOM 없는 UTF-8로 직접 쓴다(GUI exe라 콘솔을 만들지 않고, 리다이렉트된 표준 입출력만 쓴다).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WeZoom
{
    // ---------------- 앱 쪽 파이프 서버 ----------------

    public class ApiServer
    {
        readonly Controller ctl;
        readonly Control inv;
        Thread th;
        volatile bool stop;

        public ApiServer(Controller ctl, Control inv) { this.ctl = ctl; this.inv = inv; }

        public static string PipeName()
        {
            string sid = WindowsIdentity.GetCurrent().User.Value;
            string test = Environment.GetEnvironmentVariable("WEZOOM_DATA");
            if (string.IsNullOrEmpty(test)) return "wezoom-mcp-v1-" + sid;
            uint h = 2166136261;   // 시험 폴더 이름으로 갈라 두면 시험끼리도 겹치지 않는다
            foreach (char c in test.Trim().TrimEnd('\\', '/').ToLowerInvariant()) h = (h ^ c) * 16777619;
            return "wezoom-mcp-v1-test-" + h.ToString("x8") + "-" + sid;
        }

        public void Start()
        {
            th = new Thread(Loop) { IsBackground = true, Name = "wezoom-mcp-pipe" };
            th.Start();
        }

        public void Stop()
        {
            stop = true;
            try { using (NamedPipeClientStream c = new NamedPipeClientStream(".", PipeName(), PipeDirection.InOut)) c.Connect(200); } catch { }
        }

        static NamedPipeServerStream Create()
        {
            PipeSecurity ps = new PipeSecurity();
            ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(PipeName(), PipeDirection.InOut, 16, PipeTransmissionMode.Byte, PipeOptions.None, 65536, 65536, ps);
        }

        void Loop()
        {
            while (!stop)
            {
                NamedPipeServerStream s = null;
                try
                {
                    s = Create();
                    s.WaitForConnection();
                    if (stop) { s.Dispose(); return; }
                    NamedPipeServerStream conn = s;
                    s = null;
                    Thread t = new Thread(delegate() { Serve(conn); }) { IsBackground = true, Name = "wezoom-mcp-client" };
                    t.Start();
                }
                catch (Exception ex)
                {
                    if (s != null) s.Dispose();
                    if (stop) return;
                    Log.Write("MCP 파이프 오류: " + ex.Message);
                    Thread.Sleep(500);
                }
            }
        }

        void Serve(NamedPipeServerStream pipe)
        {
            try
            {
                using (pipe)
                {
                    Encoding utf8 = new UTF8Encoding(false);
                    StreamReader rd = new StreamReader(pipe, utf8);
                    StreamWriter wr = new StreamWriter(pipe, utf8) { AutoFlush = true, NewLine = "\n" };
                    string line;
                    while (!stop && (line = rd.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        Dictionary<string, object> resp = new Dictionary<string, object>();
                        try
                        {
                            Dictionary<string, object> req = Json.Obj(Json.Parse(line));
                            string tool = Json.Str(req, "tool") ?? "";
                            Dictionary<string, object> args = Json.Obj(Json.Get(req, "args")) ?? new Dictionary<string, object>();
                            ApiResult r = (ApiResult)inv.Invoke(new Func<ApiResult>(delegate { return ctl.ApiCall(tool, args); }));
                            if (r.WaitMs > 0) Thread.Sleep(r.WaitMs);   // 애니메이션이 끝난 뒤 답한다
                            resp["error"] = r.Error;
                            resp["text"] = r.Text;
                            if (r.Png != null) resp["image"] = Convert.ToBase64String(r.Png);
                        }
                        catch (Exception ex)
                        {
                            resp["error"] = true;
                            resp["text"] = "wezoom이 요청을 처리하지 못했어요: " + ex.Message;
                        }
                        wr.WriteLine(Json.Write(resp));
                    }
                }
            }
            catch (Exception ex) { Log.Write("MCP 연결 끝: " + ex.Message); }
        }
    }

    // ---------------- --mcp 프로세스 ----------------

    public static class McpServer
    {
        static readonly string[] Colors = { "red", "green", "blue", "orange", "yellow", "pink" };

        static Dictionary<string, object> Obj(params object[] kv)
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) o[(string)kv[i]] = kv[i + 1];
            return o;
        }

        static Dictionary<string, object> Num(string desc) { return Obj("type", "number", "description", desc); }

        static Dictionary<string, object> Schema(Dictionary<string, object> props, params string[] required)
        {
            Dictionary<string, object> s = Obj("type", "object", "properties", props);
            if (required.Length > 0) s["required"] = new List<object>(required);
            return s;
        }

        static Dictionary<string, object> Tool(string name, string desc, Dictionary<string, object> schema)
        {
            return Obj("name", name, "description", desc, "inputSchema", schema);
        }

        public static List<object> Tools()
        {
            List<object> t = new List<object>();
            t.Add(Tool("screens",
                "모니터 목록(실제 픽셀 경계·화면 배율·주 모니터 여부)과 wezoom의 지금 상태(확대 중·그리기 중·라이브 확대·그린 도형 수)를 알려줘요. 다른 도구의 좌표는 모두 여기서 나온 '가상 화면의 실제 픽셀'이에요. 가장 먼저 한 번 불러 보세요.",
                Schema(new Dictionary<string, object>())));
            t.Add(Tool("zoom",
                "화면의 한 자리(x, y)를 확대해요. 사람이 Ctrl+1을 누른 것과 같은 '커서 고정' 방식이라, 그 자리는 화면에서 제자리에 있고 둘레만 커져요(커서를 그 자리로 옮겨요). 그래서 녹화 프로그램이 그리는 마우스 강조와 어긋나지 않아요. 확대 중에 다시 부르면 자리와 배율만 바꿔요(그리기 중이면 그린 것이 지워져요). 끝내려면 end.",
                Schema(Obj("x", Num("확대할 자리의 가로(가상 화면의 실제 픽셀)"), "y", Num("확대할 자리의 세로"),
                    "level", Num("배율 1.1~32 (생략하면 설정에 정해 둔 배율, 보통 2)"),
                    "animate", Obj("type", "boolean", "description", "부드럽게 다가갈지 (기본 true, 약 0.3초). false면 바로 확대")), "x", "y")));
            t.Add(Tool("live_zoom",
                "라이브 확대(Ctrl+4)를 켜거나 배율을 바꾸거나 꺼요. 화면이 움직이는 채로 확대하고 클릭은 아래 프로그램으로 가요. 실제 커서를 따라다니므로 x, y를 주면 커서를 그 자리로 옮기고 시작해요. 확대·그리기(zoom, draw) 중에는 쓸 수 없어요.",
                Schema(Obj("level", Num("배율 1.25~16"), "x", Num("커서를 옮길 가로 (선택)"), "y", Num("커서를 옮길 세로 (선택)"),
                    "off", Obj("type", "boolean", "description", "true면 라이브 확대를 꺼요"),
                    "animate", Obj("type", "boolean", "description", "부드럽게 (기본 true)")))));
            Dictionary<string, object> shape = Obj("type", "object",
                "description", "도형 하나. type에 따라 필요한 칸이 달라요: box·ellipse = x,y,w,h (왼쪽 위와 크기) / arrow·line = x1,y1,x2,y2 (화살표는 끝점 x2,y2에 머리) / pen = points [[x,y],...] / highlight = x,y,w,h(칠할 네모) 또는 x1,y1,x2,y2(굵은 선), 기본 노랑 / text = text,x,y (글자 덩어리의 왼쪽 위, align:right면 오른쪽 위)",
                "properties", Obj(
                    "type", Obj("type", "string", "enum", new List<object>(new object[] { "box", "ellipse", "arrow", "line", "pen", "highlight", "text" })),
                    "x", Num("가로"), "y", Num("세로"), "w", Num("너비"), "h", Num("높이"),
                    "x1", Num("시작 가로"), "y1", Num("시작 세로"), "x2", Num("끝 가로"), "y2", Num("끝 세로"),
                    "points", Obj("type", "array", "items", Obj("type", "array", "items", Obj("type", "number")), "description", "pen의 점들 [[x,y],...]"),
                    "color", Obj("type", "string", "description", "red green blue orange yellow pink(빨강 초록 파랑 주황 노랑 분홍도 돼요) 또는 #RRGGBB. 기본 red(highlight는 yellow)"),
                    "size", Num("선 굵기, 글자는 글자 크기(둘 다 화면에 보이는 픽셀). 생략하면 설정값"),
                    "text", Obj("type", "string", "description", "text 도형의 글. \\n으로 줄 바꿈"),
                    "align", Obj("type", "string", "enum", new List<object>(new object[] { "left", "right" })),
                    "bold", Obj("type", "boolean"), "outline", Obj("type", "boolean", "description", "글자에 얇은 테두리")),
                "required", new List<object>(new object[] { "type" }));
            t.Add(Tool("draw",
                "화면에 도형·글자를 그려요(사람이 Ctrl+2로 그리는 것과 같은 그리기 화면). 처음 부르면 지금 화면을 얼려 그 위에 그리고, 확대 중이면 확대된 화면 위에 그려요. 좌표는 확대 전 '원래 화면'의 실제 픽셀이에요: 확대 중이어도 원래 화면에서 본 자리를 그대로 쓰면 확대된 화면의 그 자리에 그려져요(선 굵기·글자 크기만 보이는 그대로의 픽셀). 하나라도 틀리면 아무것도 그리지 않고 이유를 알려줘요. 여러 번 부르면 이어서 그려요.",
                Schema(Obj("shapes", Obj("type", "array", "items", shape, "description", "그릴 도형들 (한 번에 200개까지)")), "shapes")));
            t.Add(Tool("clear", "그린 것을 모두 지워요(E와 같아요). 확대·그리기 화면은 그대로 두고 그림만 지워요.", Schema(new Dictionary<string, object>())));
            t.Add(Tool("end",
                "확대·그리기·라이브 확대를 모두 끝내고 원래 화면으로 돌아와요(Esc를 끝까지 누른 것과 같아요). 부드럽게 줄어든 뒤에 답해요.",
                Schema(Obj("animate", Obj("type", "boolean", "description", "부드럽게 줄어들지 (기본 true)")))));
            t.Add(Tool("snapshot",
                "지금 보이는 화면(확대·그린 것 포함)을 그림으로 돌려줘요. 결과를 눈으로 확인하는 용도예요. 긴 변이 1568픽셀을 넘으면 줄여서 주고, 줄인 비율은 글로 알려줘요. 확대·그리기 중이 아니면 모니터 하나의 지금 화면을 찍어요.",
                Schema(Obj("screen", Num("확대·그리기 중이 아닐 때 찍을 모니터 번호 (screens의 index, 생략하면 커서가 있는 모니터)")))));
            return t;
        }

        static readonly List<string> ToolNames = new List<string> { "screens", "zoom", "live_zoom", "draw", "clear", "end", "snapshot" };

        static string exe;

        public static int Run()
        {
            Stream stdin = Console.OpenStandardInput();
            Stream stdout = Console.OpenStandardOutput();
            Encoding utf8 = new UTF8Encoding(false);
            StreamReader rd = new StreamReader(stdin, utf8);
            StreamWriter wr = new StreamWriter(stdout, utf8) { AutoFlush = true, NewLine = "\n" };
            try { exe = Process.GetCurrentProcess().MainModule.FileName; } catch { exe = Application.ExecutablePath; }
            string line;
            while ((line = rd.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                string reply = Handle(line, exe);
                if (reply != null) wr.WriteLine(reply);
            }
            return 0;
        }

        // 한 줄을 받아 답할 한 줄을 돌려준다(알림이면 null). 시험도 이것을 바로 부른다.
        public static string Handle(string line, string exePath)
        {
            Dictionary<string, object> req;
            try { req = Json.Obj(Json.Parse(line)); }
            catch (Exception ex) { return Error(null, -32700, "JSON을 읽지 못했어요: " + ex.Message); }
            if (req == null) return Error(null, -32600, "요청은 JSON 객체여야 해요");
            object id = Json.Get(req, "id");
            bool isNote = !req.ContainsKey("id");
            string method = Json.Str(req, "method");
            Dictionary<string, object> p = Json.Obj(Json.Get(req, "params")) ?? new Dictionary<string, object>();
            if (method == null) return isNote ? null : Error(id, -32600, "method가 없어요");
            try
            {
                switch (method)
                {
                    case "initialize":
                        string ver = Json.Str(p, "protocolVersion") ?? "2025-03-26";
                        return Result(id, Obj("protocolVersion", ver,
                            "capabilities", Obj("tools", Obj("listChanged", false)),
                            "serverInfo", Obj("name", "wezoom", "version", App.Version),
                            "instructions", "wezoom은 화면을 확대하고 그 위에 그리는 Windows 앱이에요. 녹화 중 대본에 맞춰 특정 자리를 확대(zoom)하고 네모·화살표·글자를 그린(draw) 뒤 end로 돌아와요. 먼저 screens로 모니터와 좌표를 확인하세요."));
                    case "notifications/initialized":
                    case "notifications/cancelled":
                        return null;
                    case "ping":
                        return Result(id, new Dictionary<string, object>());
                    case "tools/list":
                        return Result(id, Obj("tools", Tools()));
                    case "tools/call":
                        string name = Json.Str(p, "name");
                        if (name == null || !ToolNames.Contains(name)) return Error(id, -32602, "알 수 없는 도구예요: " + name);
                        Dictionary<string, object> args = Json.Obj(Json.Get(p, "arguments")) ?? new Dictionary<string, object>();
                        return Result(id, CallTool(name, args, exePath));
                    default:
                        return isNote ? null : Error(id, -32601, "지원하지 않는 메서드예요: " + method);
                }
            }
            catch (Exception ex)
            {
                return isNote ? null : Error(id, -32603, "내부 오류: " + ex.Message);
            }
        }

        static Dictionary<string, object> CallTool(string name, Dictionary<string, object> args, string exePath)
        {
            Dictionary<string, object> resp;
            string failure = Pipe.Call(exePath, name, args, out resp);
            List<object> content = new List<object>();
            if (failure != null)
            {
                content.Add(Obj("type", "text", "text", failure));
                return Obj("content", content, "isError", true);
            }
            bool err = Json.Bool(resp, "error", false);
            content.Add(Obj("type", "text", "text", Json.Str(resp, "text") ?? ""));
            string img = Json.Str(resp, "image");
            if (img != null) content.Add(Obj("type", "image", "data", img, "mimeType", "image/png"));
            Dictionary<string, object> r = Obj("content", content);
            if (err) r["isError"] = true;
            return r;
        }

        static string Result(object id, object result) { return Json.Write(Obj("jsonrpc", "2.0", "id", id, "result", result)); }

        static string Error(object id, int code, string message)
        {
            return Json.Write(Obj("jsonrpc", "2.0", "id", id, "error", Obj("code", code, "message", message)));
        }
    }

    // --mcp 프로세스 → 앱
    public static class Pipe
    {
        static NamedPipeClientStream TryOpen(int timeoutMs)
        {
            NamedPipeClientStream c = new NamedPipeClientStream(".", ApiServer.PipeName(), PipeDirection.InOut);
            try { c.Connect(timeoutMs); return c; }
            catch { c.Dispose(); return null; }
        }

        // 앱에 요청을 보내고 답을 받는다. 실패하면 이유 글을 돌려준다(성공이면 null).
        public static string Call(string exePath, string tool, Dictionary<string, object> args, out Dictionary<string, object> resp)
        {
            resp = null;
            NamedPipeClientStream c = TryOpen(300);
            if (c == null)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(exePath, "-tray") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath) };
                    Process.Start(psi);
                }
                catch (Exception ex) { return "wezoom을 켜지 못했어요: " + ex.Message; }
                DateTime until = DateTime.UtcNow.AddSeconds(10);
                while (c == null && DateTime.UtcNow < until) c = TryOpen(500);
                if (c == null) return "wezoom을 켰지만 10초 안에 연결되지 않았어요. 알림 영역에 wezoom이 떠 있는지 확인해 주세요.";
            }
            using (c)
            {
                try
                {
                    Encoding utf8 = new UTF8Encoding(false);
                    StreamWriter wr = new StreamWriter(c, utf8) { AutoFlush = true, NewLine = "\n" };
                    StreamReader rd = new StreamReader(c, utf8);
                    Dictionary<string, object> req = new Dictionary<string, object>();
                    req["tool"] = tool;
                    req["args"] = args;
                    wr.WriteLine(Json.Write(req));
                    string line = rd.ReadLine();
                    if (line == null) return "wezoom이 답하지 않고 연결을 닫았어요.";
                    resp = Json.Obj(Json.Parse(line));
                    return resp == null ? "wezoom의 답을 읽지 못했어요." : null;
                }
                catch (Exception ex) { return "wezoom과 이야기하지 못했어요: " + ex.Message; }
            }
        }
    }
}
