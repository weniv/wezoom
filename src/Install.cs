// 설치·지우기 — 설치 파일(Setup.cs)과 wezoom.exe -uninstall이 함께 쓴다.
// 관리자 권한 없이 사용자 계정에만 설치한다: %LOCALAPPDATA%\Programs\wezoom

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace WeZoom
{
    public static class Install
    {
        public const string Publisher = "WENIV Corp.";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\wezoom";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static string LocalAppData { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Dir { get { return Path.Combine(Path.Combine(LocalAppData, "Programs"), "wezoom"); } }
        public static string ExePath { get { return Path.Combine(Dir, "wezoom.exe"); } }
        public static string DataDir { get { return Path.Combine(LocalAppData, "wezoom"); } }
        public static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "wezoom.lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "wezoom.lnk"); } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string message);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        static uint exitMsg;
        // 떠 있는 wezoom에게 "끝내라"라고 알리는 메시지 (설치·지우기 때 파일을 바꾸려고)
        public static uint ExitMessage
        {
            get
            {
                if (exitMsg == 0) exitMsg = RegisterWindowMessage("wezoom_exit_v1");
                return exitMsg;
            }
        }

        // 떠 있는 wezoom을 끄라고 알리고, 안 꺼지면 강제로 끈다
        public static void StopRunning()
        {
            int me = Process.GetCurrentProcess().Id;
            List<Process> others = new List<Process>();
            foreach (Process p in Process.GetProcessesByName("wezoom"))
                if (p.Id != me) others.Add(p);
            if (others.Count == 0) return;
            PostMessage(new IntPtr(0xFFFF), ExitMessage, IntPtr.Zero, IntPtr.Zero);
            foreach (Process p in others)
            {
                try
                {
                    if (!p.WaitForExit(8000)) { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
            }
        }

        public static void CreateShortcut(string link, string target)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                try
                {
                    Type lt = lnk.GetType();
                    lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                    lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
                    lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
                    lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "wezoom - 화면 확대·그리기" });
                    lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                }
                finally { Marshal.ReleaseComObject(lnk); }
            }
            finally { Marshal.ReleaseComObject(shell); }
        }

        // 설정 > 앱에 보이게 등록한다
        public static void Register(string version)
        {
            long size = new FileInfo(ExePath).Length;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "wezoom");
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", Publisher);
                k.SetValue("DisplayIcon", ExePath + ",0");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + ExePath + "\" -uninstall");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)Math.Max(1, size / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        // 설치할 때 고른 "Windows 시작할 때 실행"을 wezoom 설정 파일에 적는다(실제 등록은 wezoom이 켜질 때 한다)
        public static void SetAutoStart(bool on)
        {
            Directory.CreateDirectory(DataDir);
            string ini = Path.Combine(DataDir, "settings.ini");
            List<string> lines = File.Exists(ini) ? new List<string>(File.ReadAllLines(ini, Encoding.UTF8)) : new List<string>();
            lines.RemoveAll(delegate(string l) { return l.StartsWith("AutoStart="); });
            lines.Add("AutoStart=" + (on ? "1" : "0"));
            File.WriteAllLines(ini, lines.ToArray(), Encoding.UTF8);
            if (!on) RemoveRunEntry();
        }

        static void RemoveRunEntry()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (k != null && k.GetValue("wezoom") != null) k.DeleteValue("wezoom", false);
            }
            catch { }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        // 설정 > 앱 > wezoom > 제거 에서 불린다 (wezoom.exe -uninstall)
        public static void Uninstall()
        {
            if (MessageBox.Show("wezoom을 지울까요?", "wezoom 지우기", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            StopRunning();
            RemoveRunEntry();
            TryDelete(StartMenuLink);
            TryDelete(DesktopLink);
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }

            // 설정 폴더(설정·기록)는 작으니 함께 지운다
            if (Directory.Exists(DataDir))
            {
                try { FileSystem.DeleteDirectory(DataDir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
                catch { }
            }

            // 지금 돌고 있는 exe는 바로 못 지우니, 끝난 뒤 cmd가 지운다
            string exe = Application.ExecutablePath;
            if (string.Equals(Path.GetDirectoryName(exe), Dir, StringComparison.OrdinalIgnoreCase))
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                    "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + exe + "\" & rmdir \"" + Dir + "\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                try { Process.Start(psi); } catch { }
            }
            MessageBox.Show("wezoom을 지웠어요.", "wezoom 지우기", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
