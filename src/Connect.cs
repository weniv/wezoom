// AI 연결 메뉴: Claude Code·Claude Desktop에 wezoom을 MCP 서버로 넣고 뺀다.
//
//  - Claude Code: 설정 파일을 직접 고치지 않고 Claude Code 자신의 명령을 부른다.
//      claude mcp remove --scope user wezoom   (없으면 무시)
//      claude mcp add-json --scope user wezoom '{"type":"stdio","command":"<이 exe>","args":["--mcp"],"env":{}}'
//    claude.exe를 못 찾거나 명령이 실패하면 Claude Code 대화창에 붙여 넣을 등록 요청을 클립보드에 넣는다.
//  - Claude Desktop: claude_desktop_config.json의 mcpServers.wezoom만 넣고 뺀다. 다른 항목은 그대로 두고 .wezoom-backup을 남긴다.
//
// 시험은 CLAUDE_CONFIG_DIR(Claude Code)과 임시 설정 파일(Desktop)로 하고, 사용자의 실제 설정은 건드리지 않는다.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace WeZoom
{
    public class AiResult
    {
        public bool Ok;
        public string Message = "";
        public string ClipboardText;   // 자동으로 못 했을 때 사용자가 붙여 넣을 글
    }

    public static class AiConnect
    {
        public const string ServerName = "wezoom";

        public static string ServerJson(string exe)
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["type"] = "stdio";
            o["command"] = exe;
            o["args"] = new List<object> { "--mcp" };
            o["env"] = new Dictionary<string, object>();
            return Json.Write(o);
        }

        static string RequestText(string exe)
        {
            string json = ServerJson(exe);
            return "wezoom 앱의 MCP 서버를 Claude Code에 사용자 범위(--scope user)로 등록해 줘.\r\n"
                + "이미 'wezoom'이 있으면 먼저 `claude mcp remove --scope user wezoom`으로 빼고 다시 넣어 줘.\r\n"
                + "아래 JSON은 한 글자도 바꾸지 말고, 지금 쓰는 셸에 맞게 따옴표만 처리해서 실행해 줘. 끝나면 `claude mcp get wezoom`으로 확인해 줘.\r\n\r\n"
                + "claude mcp add-json --scope user wezoom '" + json + "'\r\n\r\nJSON:\r\n" + json;
        }

        // ---------------- Claude Code ----------------

        public static string FindClaude()
        {
            List<string> dirs = new List<string>();
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (d.Trim().Length > 0) dirs.Add(d.Trim().Trim('"'));
            string home = Environment.GetEnvironmentVariable("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            dirs.Add(Path.Combine(home, ".local\\bin"));
            dirs.Add(Path.Combine(home, ".claude\\local"));
            string roaming = Environment.GetEnvironmentVariable("APPDATA");
            if (!string.IsNullOrEmpty(roaming)) dirs.Add(Path.Combine(roaming, "npm"));
            foreach (string d in dirs)
            {
                try
                {
                    string f = Path.Combine(d, "claude.exe");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            // npm으로 깐 Claude Code: 패키지 안의 실행 파일을 바로 쓴다(.cmd를 셸로 돌리지 않는다)
            foreach (string d in dirs)
            {
                try
                {
                    string f = Path.Combine(d, "node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe");
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return null;
        }

        // 윈도우 명령줄 인자 하나를 따옴표로 감싼다(CommandLineToArgvW 규칙)
        public static string QuoteArg(string a)
        {
            StringBuilder b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in a)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { b.Append('\\', slashes * 2 + 1); b.Append('"'); }
                else { b.Append('\\', slashes); b.Append(c); }
                slashes = 0;
            }
            b.Append('\\', slashes * 2);
            b.Append('"');
            return b.ToString();
        }

        static int Run(string file, string[] args, int timeoutMs, out string output)
        {
            StringBuilder cmd = new StringBuilder();
            foreach (string a in args) { if (cmd.Length > 0) cmd.Append(' '); cmd.Append(QuoteArg(a)); }
            ProcessStartInfo psi = new ProcessStartInfo(file, cmd.ToString())
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            Process proc;
            try { proc = Process.Start(psi); }
            catch (Exception ex) { output = ex.Message; return -1; }
            using (Process p = proc)
            {
                StringBuilder o = new StringBuilder();
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (o) o.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (o) o.AppendLine(e.Data); };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    output = "시간 안에 끝나지 않았어요";
                    return -1;
                }
                p.WaitForExit();
                lock (o) output = o.ToString().Trim();
                return p.ExitCode;
            }
        }

        // claude: null이면 PATH 등에서 찾는다(시험은 찾은 것을 그대로 넘긴다)
        public static AiResult ConnectCode(string exe, string claude)
        {
            AiResult r = new AiResult();
            claude = claude ?? FindClaude();
            if (claude == null)
            {
                r.ClipboardText = RequestText(exe);
                r.Message = "Claude Code를 찾지 못했어요. 등록 요청을 클립보드에 넣었어요. Claude Code 대화창에 붙여 넣으면 Claude가 등록해 줘요.";
                return r;
            }
            string outp;
            Run(claude, new[] { "mcp", "remove", "--scope", "user", ServerName }, 60000, out outp);   // 없으면 실패해도 된다
            int code = Run(claude, new[] { "mcp", "add-json", "--scope", "user", ServerName, ServerJson(exe) }, 60000, out outp);
            if (code != 0)
            {
                r.ClipboardText = RequestText(exe);
                r.Message = "Claude Code에 넣지 못했어요(" + Shorten(outp) + "). 등록 요청을 클립보드에 넣었어요. Claude Code 대화창에 붙여 넣어 주세요.";
                return r;
            }
            r.Ok = true;
            r.Message = "Claude Code에 연결했어요. 새로 여는 Claude Code 대화부터 wezoom 도구(확대·그리기)를 쓸 수 있어요.";
            return r;
        }

        public static AiResult DisconnectCode(string claude)
        {
            AiResult r = new AiResult();
            claude = claude ?? FindClaude();
            if (claude == null) { r.Message = "Claude Code를 찾지 못했어요."; return r; }
            string outp;
            int code = Run(claude, new[] { "mcp", "remove", "--scope", "user", ServerName }, 60000, out outp);
            if (code != 0) { r.Message = "Claude Code에 연결돼 있지 않거나 뺄 수 없어요(" + Shorten(outp) + ")."; return r; }
            r.Ok = true;
            r.Message = "Claude Code 연결을 뺐어요.";
            return r;
        }

        static string Shorten(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 160 ? s.Substring(0, 160) + "…" : s;
        }

        // ---------------- Claude Desktop ----------------

        public static List<string> DesktopPaths()
        {
            List<string> list = new List<string>();
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetEnvironmentVariable("APPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            try
            {
                string data = Path.Combine(local, "Claude-Data");
                if (Directory.Exists(data))
                    foreach (string d in Directory.GetDirectories(data, "claude*"))
                        list.Add(Path.Combine(d, "claude_desktop_config.json"));
            }
            catch { }
            list.Add(Path.Combine(roaming, "Claude\\claude_desktop_config.json"));
            try
            {
                string pk = Path.Combine(local, "Packages");
                if (Directory.Exists(pk))
                    foreach (string d in Directory.GetDirectories(pk, "Claude_*"))
                    {
                        string dir = Path.Combine(d, "LocalCache\\Roaming\\Claude");
                        string f = Path.Combine(dir, "claude_desktop_config.json");
                        if (File.Exists(f) && Directory.GetFiles(dir, ".user-data-left.*").Length == 0) list.Add(f);
                    }
            }
            catch { }
            return list;
        }

        static Dictionary<string, object> ReadConfig(string file)
        {
            if (!File.Exists(file)) return new Dictionary<string, object>();
            string text = File.ReadAllText(file, Encoding.UTF8).TrimStart('﻿');
            if (text.Trim().Length == 0) return new Dictionary<string, object>();
            Dictionary<string, object> cfg;
            try { cfg = Json.Obj(Json.Parse(text)); }
            catch (Exception) { cfg = null; }
            object servers = cfg == null ? null : Json.Get(cfg, "mcpServers");
            if (cfg == null || (servers != null && Json.Obj(servers) == null))
                throw new InvalidDataException("Claude Desktop 설정 파일을 읽지 못했어요(JSON 형식 오류). 원래 설정은 바꾸지 않았어요: " + file);
            return cfg;
        }

        static void WriteConfig(string file, Dictionary<string, object> cfg)
        {
            if (File.Exists(file)) File.Copy(file, file + ".wezoom-backup", true);
            string tmp = file + ".wezoom-" + Process.GetCurrentProcess().Id + ".tmp";
            try
            {
                File.WriteAllText(tmp, Json.Write(cfg, true) + "\n", new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // 폴더가 있는 설정 자리에만 넣는다(Claude Desktop이 깔려 있지 않은 자리를 새로 만들지 않는다)
        public static AiResult ConnectDesktop(string exe, List<string> paths)
        {
            AiResult r = new AiResult();
            List<string> targets = new List<string>();
            foreach (string f in paths) if (Directory.Exists(Path.GetDirectoryName(f))) targets.Add(f);
            if (targets.Count == 0) { r.Message = "Claude Desktop을 찾지 못했어요. Claude Desktop을 한 번 실행한 뒤 다시 해 주세요."; return r; }
            try
            {
                List<Dictionary<string, object>> cfgs = new List<Dictionary<string, object>>();
                foreach (string f in targets) cfgs.Add(ReadConfig(f));   // 하나라도 깨졌으면 어느 것도 먼저 고치지 않는다
                for (int i = 0; i < targets.Count; i++)
                {
                    Dictionary<string, object> servers = Json.Obj(Json.Get(cfgs[i], "mcpServers"));
                    if (servers == null) { servers = new Dictionary<string, object>(); cfgs[i]["mcpServers"] = servers; }
                    Dictionary<string, object> entry = new Dictionary<string, object>();
                    entry["command"] = exe;
                    entry["args"] = new List<object> { "--mcp" };
                    servers[ServerName] = entry;
                    WriteConfig(targets[i], cfgs[i]);
                }
            }
            catch (Exception ex) { r.Message = ex.Message; return r; }
            r.Ok = true;
            r.Message = "Claude Desktop에 연결했어요. Claude Desktop을 완전히 끝냈다가(트레이 아이콘 → 끝내기) 다시 켜면 wezoom 도구를 쓸 수 있어요.";
            return r;
        }

        public static AiResult DisconnectDesktop(List<string> paths)
        {
            AiResult r = new AiResult();
            int removed = 0;
            try
            {
                List<string> found = new List<string>();
                List<Dictionary<string, object>> cfgs = new List<Dictionary<string, object>>();
                foreach (string f in paths)
                {
                    if (!File.Exists(f)) continue;
                    Dictionary<string, object> c = ReadConfig(f);
                    Dictionary<string, object> servers = Json.Obj(Json.Get(c, "mcpServers"));
                    if (servers != null && servers.ContainsKey(ServerName)) { found.Add(f); cfgs.Add(c); }
                }
                for (int i = 0; i < found.Count; i++)
                {
                    Json.Obj(Json.Get(cfgs[i], "mcpServers")).Remove(ServerName);
                    WriteConfig(found[i], cfgs[i]);
                    removed++;
                }
            }
            catch (Exception ex) { r.Message = ex.Message; return r; }
            if (removed == 0) { r.Message = "Claude Desktop에 연결돼 있지 않아요."; return r; }
            r.Ok = true;
            r.Message = "Claude Desktop 연결을 뺐어요. Claude Desktop을 다시 켜면 반영돼요.";
            return r;
        }

        public static bool IsDesktopConnected(List<string> paths)
        {
            foreach (string f in paths)
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    Dictionary<string, object> servers = Json.Obj(Json.Get(ReadConfig(f), "mcpServers"));
                    if (servers != null && servers.ContainsKey(ServerName)) return true;
                }
                catch { }
            }
            return false;
        }
    }
}
