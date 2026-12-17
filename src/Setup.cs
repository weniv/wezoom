// wezoom 설치 파일. 서명한 wezoom.exe를 리소스로 품고 있다가 사용자 계정에 설치한다.
// 만들기: tools\release.ps1 (버전은 WePick.cs의 App.Version에서 가져와 SetupInfo로 넣는다)

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WeZoom
{
    public class SetupForm : Form
    {
        readonly CheckBox desktop, autostart;
        readonly Button installBtn, cancelBtn;
        readonly float scale;
        readonly Font font, small, title;

        int S(float v) { return (int)Math.Round(v * scale); }

        public SetupForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, g.DpiX / 96f);
            string family = HasFont("Pretendard") ? "Pretendard" : "Malgun Gothic";
            font = new Font(family, 9.5f);
            small = new Font(family, 8.5f);
            title = new Font(family, 14f, FontStyle.Bold);

            Text = "wezoom 설치";
            AutoScaleMode = AutoScaleMode.None;
            Font = font;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(480), S(300));
            Icon icon = LoadIcon(new Size(32, 32));
            if (icon != null) Icon = icon;

            PictureBox logo = new PictureBox();
            logo.Bounds = new Rectangle(S(24), S(24), S(48), S(48));
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            Icon big = LoadIcon(new Size(256, 256));
            if (big != null) logo.Image = big.ToBitmap();
            Controls.Add(logo);

            Label name = new Label();
            name.Text = "wezoom " + SetupInfo.Version;
            name.Font = title;
            name.AutoSize = true;
            name.Location = new Point(S(88), S(24));
            Controls.Add(name);

            Label about = new Label();
            about.Text = "Ctrl+1 확대, Ctrl+2 그리기, T 글자 — 녹화할 때도 어긋나지 않아요.";
            about.ForeColor = Color.FromArgb(90, 96, 106);
            about.AutoEllipsis = true;
            about.Bounds = new Rectangle(S(90), S(58), S(366), S(24));
            Controls.Add(about);

            Label where = new Label();
            where.Text = "설치 위치  " + Install.Dir;
            where.Font = small;
            where.ForeColor = Color.FromArgb(112, 118, 128);
            where.AutoEllipsis = true;
            where.Bounds = new Rectangle(S(24), S(100), S(432), S(20));
            Controls.Add(where);

            desktop = new CheckBox();
            desktop.Text = "바탕 화면에 바로 가기 만들기";
            desktop.Checked = true;
            desktop.AutoSize = true;
            desktop.Location = new Point(S(24), S(132));
            Controls.Add(desktop);

            autostart = new CheckBox();
            autostart.Text = "Windows 시작할 때 실행 (알림 영역에서 기다림)";
            autostart.Checked = true;
            autostart.AutoSize = true;
            autostart.Location = new Point(S(24), S(162));
            Controls.Add(autostart);

            if (Process.GetProcessesByName("ZoomIt").Length > 0 || Process.GetProcessesByName("ZoomIt64").Length > 0)
            {
                Label warn = new Label();
                warn.Text = "ZoomIt이 켜져 있어요. ZoomIt이 Ctrl+1~4를 먼저 차지하니, ZoomIt을 끄고 ZoomIt의 자동 실행도 꺼 주세요.";
                warn.Font = small;
                warn.ForeColor = Color.FromArgb(196, 64, 48);
                warn.Bounds = new Rectangle(S(24), S(196), S(432), S(40));
                Controls.Add(warn);
            }

            installBtn = new Button();
            installBtn.Text = "설치";
            installBtn.Bounds = new Rectangle(S(260), S(250), S(100), S(32));
            installBtn.Click += delegate { DoInstall(); };
            Controls.Add(installBtn);
            AcceptButton = installBtn;

            cancelBtn = new Button();
            cancelBtn.Text = "취소";
            cancelBtn.Bounds = new Rectangle(S(368), S(250), S(88), S(32));
            cancelBtn.Click += delegate { Close(); };
            Controls.Add(cancelBtn);
            CancelButton = cancelBtn;
        }

        static bool HasFont(string name)
        {
            using (InstalledFontCollection fc = new InstalledFontCollection())
                foreach (FontFamily f in fc.Families)
                    if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static Icon LoadIcon(Size size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("wezoom.ico"))
                    return s == null ? null : new Icon(s, size);
            }
            catch { return null; }
        }

        void DoInstall()
        {
            installBtn.Enabled = false;
            cancelBtn.Enabled = false;
            UseWaitCursor = true;
            Application.DoEvents();
            try
            {
                Install.StopRunning();
                Directory.CreateDirectory(Install.Dir);
                string tmp = Install.ExePath + ".new";
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("wezoom.exe"))
                using (FileStream fs = File.Create(tmp))
                    s.CopyTo(fs);
                // 막 끈 wezoom이 파일을 놓을 때까지 조금 기다린다
                for (int i = 0; ; i++)
                {
                    try
                    {
                        if (File.Exists(Install.ExePath)) File.Delete(Install.ExePath);
                        break;
                    }
                    catch (Exception)
                    {
                        if (i >= 20) throw;
                        Thread.Sleep(250);
                    }
                }
                File.Move(tmp, Install.ExePath);

                Install.CreateShortcut(Install.StartMenuLink, Install.ExePath);
                if (desktop.Checked) Install.CreateShortcut(Install.DesktopLink, Install.ExePath);
                else if (File.Exists(Install.DesktopLink)) File.Delete(Install.DesktopLink);
                Install.SetAutoStart(autostart.Checked);
                Install.Register(SetupInfo.Version);
            }
            catch (Exception ex)
            {
                UseWaitCursor = false;
                MessageBox.Show(this, "설치하지 못했어요.\n" + ex.Message, "wezoom 설치", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                installBtn.Enabled = true;
                cancelBtn.Enabled = true;
                return;
            }

            try { Process.Start(Install.ExePath); } catch { }
            Close();
        }
    }

    public static class SetupProgram
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}
