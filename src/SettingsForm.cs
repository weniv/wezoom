// 설정 창(트레이 아이콘 두 번 클릭) — 단축키 · 확대 · 펜과 글꼴 · 휴식 타이머 · 사용법

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace WeZoom
{
    public static class Guide
    {
        public const string Text =
            "확대  (Ctrl+1)\r\n" +
            "  휠 · ↑↓  배율 바꾸기\r\n" +
            "  마우스 움직이기  둘러보기 (커서 아래 내용이 그대로 있어요)\r\n" +
            "  왼쪽 클릭  그 화면 위에 그리기\r\n" +
            "  Esc · 오른쪽 클릭 · Ctrl+1  끝내기\r\n" +
            "\r\n" +
            "그리기  (Ctrl+2, 또는 확대 중 클릭)\r\n" +
            "  드래그  펜\r\n" +
            "  Shift+드래그  직선      Ctrl+드래그  네모\r\n" +
            "  Tab+드래그  동그라미      Ctrl+Shift+드래그  화살표\r\n" +
            "  R G B O Y P  빨강·초록·파랑·주황·노랑·분홍\r\n" +
            "  Shift+색 키  형광펜\r\n" +
            "  휠 · Ctrl+↑↓  펜 굵기\r\n" +
            "  E  모두 지우기      Ctrl+Z  되돌리기\r\n" +
            "  W  흰 판      K  검은 판 (한 번 더 누르면 화면으로)\r\n" +
            "  Space  커서를 화면 가운데로\r\n" +
            "  Ctrl+C  복사      Ctrl+S  그림으로 저장\r\n" +
            "  Esc · 오른쪽 클릭  끝내기 (확대에서 왔으면 확대로)\r\n" +
            "\r\n" +
            "글자  (그리기 중 T, 오른쪽 맞춤은 Shift+T)\r\n" +
            "  그냥 입력  한글도 바로 써져요\r\n" +
            "  휠 · ↑↓  글자 크기      Tab  자주 쓰는 글꼴 바꾸기\r\n" +
            "  Enter  줄 바꿈      Ctrl+V  붙여 넣기\r\n" +
            "  T 다음 쓸 자리 클릭  그 자리에 글자 커서 (다른 곳을 클릭하면 확정하고 새 글자)\r\n" +
            "  Esc · 오른쪽 클릭  글자 쓰기 마치기\r\n" +
            "  (그리기 중 F로도 글꼴을 바꿀 수 있어요)\r\n" +
            "\r\n" +
            "휴식 타이머  (Ctrl+3)\r\n" +
            "  ↑↓ · 휠  1분씩      Esc  끝내기\r\n" +
            "\r\n" +
            "라이브 확대  (Ctrl+4)\r\n" +
            "  화면이 움직이는 채로 확대해요. 클릭은 그대로 아래 프로그램으로 가요.\r\n" +
            "  Ctrl+↑↓  배율      Ctrl+2  그 위에 그리기      Ctrl+4  끝내기\r\n" +
            "\r\n" +
            "녹화할 때\r\n" +
            "  커서가 가리키는 곳의 내용이 확대 전후로 같은 자리에 있어서,\r\n" +
            "  녹화 프로그램의 마우스 강조·클릭 효과가 확대 화면과 어긋나지 않아요.";
    }

    // 단축키 하나를 직접 눌러 고르는 작은 창
    public class HotkeyDialog : Form
    {
        readonly Label keysLabel, hintLabel;
        readonly Button okBtn;
        readonly Keys def;
        public Keys Chosen { get; private set; }

        public HotkeyDialog(string what, Keys current, Keys defaultKeys)
        {
            def = defaultKeys;
            Chosen = current;
            Text = "단축키 바꾸기";
            Font = App.UiFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(App.S(400), App.S(214));

            Label title = new Label { Text = what + "에 쓸 키를 눌러 주세요", Font = App.BoldFont, ForeColor = App.Ink };
            title.SetBounds(App.S(20), App.S(18), App.S(360), App.S(24));
            keysLabel = new Label { TextAlign = ContentAlignment.MiddleCenter, Font = App.TitleFont, ForeColor = App.Accent, BackColor = App.AccentSoft };
            keysLabel.SetBounds(App.S(20), App.S(50), App.S(360), App.S(52));
            hintLabel = new Label { Font = App.SmallFont };
            hintLabel.SetBounds(App.S(20), App.S(110), App.S(360), App.S(44));

            Button reset = new Button { Text = "기본값 (" + HotkeyKeys.Text(def) + ")" };
            reset.SetBounds(App.S(20), App.S(166), App.S(120), App.S(30));
            reset.Click += delegate { Pick(def); };
            Button off = new Button { Text = "끄기" };
            off.SetBounds(App.S(146), App.S(166), App.S(60), App.S(30));
            off.Click += delegate { Chosen = Keys.None; keysLabel.Text = "끔"; keysLabel.ForeColor = App.InkSub; hintLabel.Text = "이 기능은 단축키 없이 트레이 메뉴로만 써요."; hintLabel.ForeColor = App.InkSub; okBtn.Enabled = true; };
            okBtn = new Button { Text = "바꾸기", DialogResult = DialogResult.OK };
            okBtn.SetBounds(App.S(222), App.S(166), App.S(76), App.S(30));
            Button cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
            cancel.SetBounds(App.S(304), App.S(166), App.S(76), App.S(30));
            foreach (Button b in new Button[] { reset, off, okBtn, cancel }) { b.FlatStyle = FlatStyle.System; b.TabStop = false; }
            Controls.AddRange(new Control[] { title, keysLabel, hintLabel, reset, off, okBtn, cancel });
            if (current == Keys.None) { keysLabel.Text = "끔"; hintLabel.Text = "새 조합을 누르면 바뀌어요."; okBtn.Enabled = true; }
            else Pick(current);
        }

        void Pick(Keys k)
        {
            string problem = HotkeyKeys.Problem(k);
            keysLabel.Text = HotkeyKeys.Text(k);
            if (problem == null) Chosen = k;
            hintLabel.Text = problem ?? "이 조합으로 바꿔요. 다른 프로그램이 같은 키를 쓰고 있으면 알려 드려요.";
            hintLabel.ForeColor = problem == null ? App.InkSub : App.Warn;
            keysLabel.ForeColor = problem == null ? App.Accent : App.Warn;
            okBtn.Enabled = problem == null;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            if (keyData == Keys.Enter) { if (okBtn.Enabled) DialogResult = DialogResult.OK; return true; }
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu) return true;
            if (HotkeyKeys.Text(keyData) != "") Pick(keyData);
            else { hintLabel.Text = HotkeyKeys.Problem(keyData); hintLabel.ForeColor = App.Warn; okBtn.Enabled = false; }
            return true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.PrintScreen) { Pick(e.KeyData); e.Handled = true; }
            base.OnKeyUp(e);
        }
    }

    // 글꼴 목록: 함께 든 무료 글꼴 → 이 PC의 한글 글꼴 → 나머지. 왼쪽 ★를 누르면 '자주 쓰는 글꼴'(그리기 중 Tab·F로 돌려 쓰기).
    public class FontList : ListBox
    {
        public List<string> Favorites = new List<string>();
        public event EventHandler FavoritesChanged;

        public FontList()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = App.S(34);
            IntegralHeight = false;
            BorderStyle = BorderStyle.FixedSingle;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Graphics g = e.Graphics;
            object item = Items[e.Index];
            Rectangle r = e.Bounds;
            string header = item as string;
            if (header != null)
            {
                g.FillRectangle(new SolidBrush(Color.FromArgb(246, 247, 249)), r);
                TextRenderer.DrawText(g, header, App.SmallFont, new Rectangle(r.X + App.S(10), r.Y, r.Width, r.Height), App.InkSub, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                return;
            }
            FontEntry f = (FontEntry)item;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            g.FillRectangle(new SolidBrush(sel ? App.AccentSoft : Color.White), r);
            bool fav = Favorites.Contains(f.Key);
            TextRenderer.DrawText(g, fav ? "★" : "☆", App.UiFont, new Rectangle(r.X + App.S(6), r.Y, App.S(24), r.Height), fav ? Color.FromArgb(240, 170, 0) : Color.FromArgb(190, 194, 200), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int nameW = App.S(190);
            TextRenderer.DrawText(g, f.Display, App.UiFont, new Rectangle(r.X + App.S(34), r.Y, nameW, r.Height), App.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            try
            {
                using (Font sample = new Font(f.Family, App.S(17), Fonts.Style(f.Family, false), GraphicsUnit.Pixel))
                using (SolidBrush b = new SolidBrush(App.Ink))
                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(f.Korean ? "가나다 Abc 123" : "Abc 123", sample, b, new RectangleF(r.X + App.S(34) + nameW, r.Y, r.Width - nameW - App.S(40), r.Height), sf);
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            if (i >= 0 && Items[i] is string) return;   // 머리글은 고르지 않는다
            if (i >= 0 && e.X < App.S(32))
            {
                FontEntry f = (FontEntry)Items[i];
                if (Favorites.Contains(f.Key)) Favorites.Remove(f.Key);
                else Favorites.Add(f.Key);
                Invalidate(GetItemRectangle(i));
                if (FavoritesChanged != null) FavoritesChanged(this, EventArgs.Empty);
            }
            base.OnMouseDown(e);
        }
    }

    public class SettingsForm : Form
    {
        readonly Controller ctl;
        readonly Settings st;
        readonly Keys[] hk = new Keys[4];
        readonly Label[] hkLabels = new Label[4];
        static readonly string[] hkNames = { "확대", "그리기", "휴식 타이머", "라이브 확대" };
        static readonly Keys[] hkDefaults = { Keys.Control | Keys.D1, Keys.Control | Keys.D2, Keys.Control | Keys.D3, Keys.Control | Keys.D4 };
        readonly CheckBox autoStart, remember, animate, smooth, bold, outline, toasts, sound;
        readonly ComboBox zoomLevel, breakBack;
        readonly NumericUpDown penWidth, fontSize, breakMin;
        readonly FontList fontList;
        readonly Panel preview;
        readonly Label favLabel;
        readonly Label aiStatus;
        int penColor;
        readonly Panel[] swatches = new Panel[6];
        static readonly double[] levels = { 1.25, 1.5, 2, 2.5, 3, 4, 6, 8 };

        public SettingsForm(Controller ctl)
        {
            this.ctl = ctl;
            st = ctl.St;
            Text = "wezoom 설정";
            Font = App.UiFont;
            Icon = App.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.White;
            ClientSize = new Size(App.S(640), App.S(560));

            TabControl tabs = new TabControl();
            tabs.SetBounds(App.S(12), App.S(12), App.S(616), App.S(490));
            tabs.Padding = new Point(App.S(12), App.S(5));
            Controls.Add(tabs);

            // 단축키
            TabPage keys = Page(tabs, "단축키");
            int y = App.S(18);
            Label intro = Lbl(keys, "어디서든 누르면 바로 쓸 수 있어요.", App.S(18), y, App.S(560));
            intro.ForeColor = App.InkSub;
            y += App.S(36);
            hk[0] = st.HkZoom; hk[1] = st.HkDraw; hk[2] = st.HkBreak; hk[3] = st.HkLive;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                Lbl(keys, hkNames[i], App.S(18), y + App.S(6), App.S(140));
                hkLabels[i] = new Label { TextAlign = ContentAlignment.MiddleCenter, Font = App.BoldFont, BackColor = App.AccentSoft, ForeColor = App.Accent };
                hkLabels[i].SetBounds(App.S(160), y, App.S(160), App.S(32));
                keys.Controls.Add(hkLabels[i]);
                Button change = new Button { Text = "바꾸기", FlatStyle = FlatStyle.System };
                change.SetBounds(App.S(330), y, App.S(80), App.S(32));
                change.Click += delegate
                {
                    using (HotkeyDialog d = new HotkeyDialog(hkNames[idx], hk[idx], hkDefaults[idx]))
                        if (d.ShowDialog(this) == DialogResult.OK) { hk[idx] = d.Chosen; ShowHotkeys(); }
                };
                keys.Controls.Add(change);
                y += App.S(44);
            }
            ShowHotkeys();
            y += App.S(12);
            autoStart = Chk(keys, "Windows를 시작할 때 wezoom 켜기", st.AutoStart, App.S(18), y);
            y += App.S(32);
            toasts = Chk(keys, "그리기 중 화면 안내 보이기 (글꼴 바꿈·복사함 등)", st.ShowToasts, App.S(18), y);

            // 확대
            TabPage zp = Page(tabs, "확대");
            y = App.S(22);
            Lbl(zp, "처음 배율", App.S(18), y + App.S(4), App.S(120));
            zoomLevel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            zoomLevel.SetBounds(App.S(140), y, App.S(120), App.S(28));
            int sel = 2;
            for (int i = 0; i < levels.Length; i++)
            {
                zoomLevel.Items.Add(App.Num(levels[i]) + "배");
                if (Math.Abs(levels[i] - st.ZoomLevel) < 0.01) sel = i;
            }
            zoomLevel.SelectedIndex = sel;
            zp.Controls.Add(zoomLevel);
            y += App.S(46);
            remember = Chk(zp, "마지막에 쓴 배율 기억하기", st.RememberZoom, App.S(18), y);
            y += App.S(32);
            animate = Chk(zp, "확대·축소할 때 부드럽게 움직이기", st.Animate, App.S(18), y);
            y += App.S(32);
            smooth = Chk(zp, "확대한 화면을 매끄럽게 (끄면 픽셀이 또렷하게 보여요)", st.Smooth, App.S(18), y);
            y += App.S(48);
            Label rec = Lbl(zp, "녹화할 때도 그대로 쓰세요. 커서가 가리키는 곳의 내용이 확대 전후로 같은 자리에 있어서 " +
                "녹화 프로그램의 마우스 강조·클릭 효과가 확대 화면과 어긋나지 않아요. 배율이 다른 모니터(125%·150%)에서도 실제 픽셀 그대로 계산해요.",
                App.S(18), y, App.S(560));
            rec.Height = App.S(70);
            rec.ForeColor = App.InkSub;

            // 펜과 글꼴
            TabPage pp = Page(tabs, "펜과 글꼴");
            y = App.S(16);
            Lbl(pp, "펜 색", App.S(18), y + App.S(6), App.S(80));
            penColor = st.PenColor;
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                Panel sw = new Panel { BackColor = Ink.Colors[i], Cursor = Cursors.Hand };
                sw.SetBounds(App.S(100) + i * App.S(40), y, App.S(30), App.S(30));
                sw.Paint += delegate(object s, PaintEventArgs e)
                {
                    if (idx == penColor)
                        using (Pen p = new Pen(App.Ink, App.S(3))) e.Graphics.DrawRectangle(p, App.S(1), App.S(1), sw.Width - App.S(3), sw.Height - App.S(3));
                };
                sw.Click += delegate { penColor = idx; foreach (Panel p in swatches) p.Invalidate(); preview.Invalidate(); };
                new ToolTip().SetToolTip(sw, Ink.Names[i] + " (" + Ink.KeyOf[i] + ")");
                swatches[i] = sw;
                pp.Controls.Add(sw);
            }
            Lbl(pp, "굵기", App.S(360), y + App.S(6), App.S(40));
            penWidth = Num(pp, 1, 60, (decimal)Math.Round(st.PenWidth), App.S(404), y + App.S(2));
            y += App.S(44);
            Lbl(pp, "글꼴", App.S(18), y, App.S(80));
            favLabel = Lbl(pp, "", App.S(100), y, App.S(480));
            favLabel.ForeColor = App.InkSub;
            y += App.S(24);
            fontList = new FontList();
            fontList.SetBounds(App.S(18), y, App.S(572), App.S(220));
            fontList.Favorites = st.FavoriteList();
            fontList.FavoritesChanged += delegate { ShowFavorites(); };
            fontList.SelectedIndexChanged += delegate { preview.Invalidate(); };
            pp.Controls.Add(fontList);
            y += App.S(228);
            Lbl(pp, "크기", App.S(18), y + App.S(4), App.S(40));
            fontSize = Num(pp, 8, 300, (decimal)Math.Round(st.FontSize), App.S(62), y);
            bold = Chk(pp, "굵게", st.FontBold, App.S(150), y + App.S(2));
            outline = Chk(pp, "테두리 (어느 배경에서도 잘 보이게)", st.TextOutline, App.S(230), y + App.S(2));
            fontSize.ValueChanged += delegate { preview.Invalidate(); };
            bold.CheckedChanged += delegate { preview.Invalidate(); };
            outline.CheckedChanged += delegate { preview.Invalidate(); };
            y += App.S(34);
            preview = new Panel { BackColor = Color.FromArgb(236, 238, 242) };
            preview.SetBounds(App.S(18), y, App.S(572), App.S(66));
            preview.Paint += delegate(object s, PaintEventArgs e) { PaintPreview(e.Graphics); };
            pp.Controls.Add(preview);
            FillFonts(false);

            // 휴식 타이머
            TabPage bp = Page(tabs, "휴식 타이머");
            y = App.S(22);
            Lbl(bp, "시간", App.S(18), y + App.S(4), App.S(80));
            breakMin = Num(bp, 1, 180, st.BreakMinutes, App.S(100), y);
            Lbl(bp, "분", App.S(180), y + App.S(4), App.S(40));
            y += App.S(46);
            Lbl(bp, "배경", App.S(18), y + App.S(4), App.S(80));
            breakBack = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            breakBack.Items.AddRange(new object[] { "지금 화면을 어둡게", "검은 화면", "흰 화면" });
            breakBack.SelectedIndex = st.BreakBack;
            breakBack.SetBounds(App.S(100), y, App.S(180), App.S(28));
            bp.Controls.Add(breakBack);
            y += App.S(46);
            sound = Chk(bp, "시간이 다 되면 소리로 알리기", st.BreakSound, App.S(18), y);

            // AI 연결
            TabPage ap = Page(tabs, "AI 연결");
            y = App.S(18);
            Label aiIntro = Lbl(ap, "Claude Code나 Claude Desktop 같은 AI가 wezoom을 직접 쓰게 할 수 있어요. 화면을 녹화할 때 AI가 말에 맞춰 알맞은 자리를 확대하고, 네모·화살표·글자를 그리고 지워요.", App.S(18), y, App.S(560));
            aiIntro.Height = App.S(64);
            y += App.S(74);
            Lbl(ap, "AI가 쓸 수 있는 일: 모니터 보기(screens) · 확대(zoom) · 라이브 확대(live_zoom) · 그리기(draw) · 지우기(clear) · 끝내기(end) · 화면 보기(snapshot).", App.S(18), y, App.S(560)).Height = App.S(48);
            y += App.S(62);
            Button cc = new Button { Text = "Claude Code에 연결", FlatStyle = FlatStyle.System };
            cc.SetBounds(App.S(18), y, App.S(180), App.S(34));
            Button cd = new Button { Text = "Claude Desktop에 연결", FlatStyle = FlatStyle.System };
            cd.SetBounds(App.S(206), y, App.S(180), App.S(34));
            Button coff = new Button { Text = "연결 끊기", FlatStyle = FlatStyle.System };
            coff.SetBounds(App.S(394), y, App.S(120), App.S(34));
            ap.Controls.AddRange(new Control[] { cc, cd, coff });
            y += App.S(48);
            aiStatus = Lbl(ap, "", App.S(18), y, App.S(560));
            aiStatus.Height = App.S(72);
            aiStatus.ForeColor = App.InkSub;
            Lbl(ap, "연결하면 이 wezoom.exe의 위치를 AI에 알려요. 폴더를 옮기거나 새 버전으로 바꾼 뒤에는 다시 연결해 주세요. AI는 wezoom이 켜져 있지 않으면 알아서 켜요.", App.S(18), y + App.S(80), App.S(560)).Height = App.S(48);
            foreach (Button ab in new Button[] { cc, cd, coff })
            {
                string which = ab == cc ? "code" : ab == cd ? "desktop" : "off";
                Button btn = ab;
                ab.Click += delegate
                {
                    btn.Enabled = false;
                    aiStatus.ForeColor = App.InkSub;
                    aiStatus.Text = "연결하는 중이에요…";
                    ctl.ConnectAi(which, delegate(string msg) { if (!IsDisposed) { aiStatus.Text = msg; btn.Enabled = true; } });
                };
            }

            // 사용법
            TabPage gp = Page(tabs, "사용법");
            TextBox guide = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White, Text = Guide.Text };
            guide.SetBounds(App.S(16), App.S(14), App.S(570), App.S(390));
            gp.Controls.Add(guide);
            LinkLabel lic = new LinkLabel { Text = "오픈소스 라이선스", AutoSize = true };
            lic.Location = new Point(App.S(16), App.S(414));
            lic.LinkClicked += delegate { OpenLicenses(); };
            gp.Controls.Add(lic);
            Label ver = Lbl(gp, "wezoom " + App.Version + " · WENIV Corp.", App.S(300), App.S(414), App.S(286));
            ver.TextAlign = ContentAlignment.TopRight;
            ver.ForeColor = App.InkSub;

            Button ok = new Button { Text = "확인", FlatStyle = FlatStyle.System };
            ok.SetBounds(App.S(456), App.S(516), App.S(84), App.S(32));
            ok.Click += delegate { if (Apply()) Close(); };
            Button cancel = new Button { Text = "취소", FlatStyle = FlatStyle.System };
            cancel.SetBounds(App.S(546), App.S(516), App.S(84), App.S(32));
            cancel.Click += delegate { Close(); };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ShowFavorites();
        }

        // 설치된 글꼴 목록은 처음 '펜과 글꼴'을 열 때 만든다(글꼴이 많으면 조금 걸린다)
        void FillFonts(bool withInstalled)
        {
            fontList.BeginUpdate();
            fontList.Items.Clear();
            fontList.Items.Add("함께 들어 있는 무료 글꼴 (OFL)");
            foreach (FontEntry f in Fonts.Bundled) fontList.Items.Add(f);
            FontEntry chosen = Fonts.Find(st.FontKey);
            if (withInstalled)
            {
                bool koHeader = false, otherHeader = false;
                foreach (FontEntry f in Fonts.Installed)
                {
                    if (f.Korean && !koHeader) { fontList.Items.Add("이 PC의 한글 글꼴"); koHeader = true; }
                    if (!f.Korean && !otherHeader) { fontList.Items.Add("이 PC의 다른 글꼴"); otherHeader = true; }
                    fontList.Items.Add(f);
                }
            }
            else
            {
                fontList.Items.Add("이 PC의 글꼴 불러오는 중…");   // 창이 뜬 뒤(OnShown) 채운다
            }
            for (int i = 0; i < fontList.Items.Count; i++)
            {
                FontEntry f = fontList.Items[i] as FontEntry;
                if (f != null && f.Key == chosen.Key) { fontList.SelectedIndex = i; break; }
            }
            fontList.EndUpdate();
        }

        FontEntry SelectedFont { get { return fontList.SelectedItem as FontEntry ?? Fonts.Find(st.FontKey); } }

        void ShowFavorites()
        {
            List<string> names = new List<string>();
            foreach (string k in fontList.Favorites) names.Add(Fonts.Find(k).Display);
            favLabel.Text = names.Count == 0 ? "☆를 눌러 자주 쓰는 글꼴을 고르세요 (그리기 중 Tab·F로 바꿔 써요)"
                                             : "★ 자주 쓰는 글꼴: " + string.Join(", ", names.ToArray());
        }

        void PaintPreview(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Shape s = new Shape
            {
                Tool = Tool.Text, Color = Ink.Colors[penColor], Font = SelectedFont,
                FontPx = Math.Min(App.S(40), (float)fontSize.Value * App.Scale), Bold = bold.Checked, Outline = outline.Checked,
                Text = "안녕하세요 wezoom 123"
            };
            float lh = Painter.LineHeight(s.Font, Fonts.Style(s.Font.Family, s.Bold), s.FontPx);
            s.Anchor = new PointF(App.S(14), (preview.Height - lh) / 2);
            Painter.Draw(g, s);
        }

        void ShowHotkeys()
        {
            for (int i = 0; i < 4; i++)
            {
                hkLabels[i].Text = HotkeyKeys.Text(hk[i]);
                hkLabels[i].ForeColor = hk[i] == Keys.None ? App.InkSub : App.Accent;
            }
        }

        bool Apply()
        {
            for (int i = 0; i < 4; i++)
                for (int j = i + 1; j < 4; j++)
                    if (hk[i] != Keys.None && hk[i] == hk[j])
                    {
                        MessageBox.Show(this, hkNames[i] + "와(과) " + hkNames[j] + "의 단축키가 같아요. 하나를 바꿔 주세요.", "wezoom", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
            st.HkZoom = hk[0]; st.HkDraw = hk[1]; st.HkBreak = hk[2]; st.HkLive = hk[3];
            st.AutoStart = autoStart.Checked;
            st.ShowToasts = toasts.Checked;
            st.ZoomLevel = levels[Math.Max(0, zoomLevel.SelectedIndex)];
            st.RememberZoom = remember.Checked;
            if (!st.RememberZoom) st.LastZoom = 0;
            st.Animate = animate.Checked;
            st.Smooth = smooth.Checked;
            st.PenColor = penColor;
            st.PenWidth = (float)penWidth.Value;
            st.FontKey = SelectedFont.Key;
            if (!fontList.Favorites.Contains(st.FontKey) && fontList.Favorites.Count == 0) fontList.Favorites.Add(st.FontKey);
            st.SetFavorites(fontList.Favorites);
            st.FontSize = (float)fontSize.Value;
            st.FontBold = bold.Checked;
            st.TextOutline = outline.Checked;
            st.BreakMinutes = (int)breakMin.Value;
            st.BreakBack = breakBack.SelectedIndex;
            st.BreakSound = sound.Checked;
            st.Save();
            AutoRun.Apply(st.AutoStart);
            string failed = ctl.RegisterHotkeys();
            if (failed != null)
            {
                MessageBox.Show(this, failed + "\n다른 키로 바꿔 주세요.", "wezoom", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        // exe 안에 넣어 둔 고지문을 설정 폴더에 풀어 메모장으로 연다
        void OpenLicenses()
        {
            try
            {
                string path = Path.Combine(App.DataDir, "THIRD-PARTY-NOTICES.txt");
                using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("notices.txt"))
                {
                    if (s == null) return;
                    using (FileStream fs = File.Create(path)) s.CopyTo(fs);
                }
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Log.Write("라이선스 열기 실패: " + ex.Message); }
        }

        static TabPage Page(TabControl tabs, string text)
        {
            TabPage p = new TabPage(text) { BackColor = Color.White, UseVisualStyleBackColor = false };
            tabs.TabPages.Add(p);
            return p;
        }

        static Label Lbl(Control parent, string text, int x, int y, int w)
        {
            Label l = new Label { Text = text, ForeColor = App.Ink, AutoSize = false };
            l.SetBounds(x, y, w, App.S(24));
            parent.Controls.Add(l);
            return l;
        }

        static CheckBox Chk(Control parent, string text, bool on, int x, int y)
        {
            CheckBox c = new CheckBox { Text = text, Checked = on, AutoSize = true, FlatStyle = FlatStyle.System };
            c.Location = new Point(x, y);
            parent.Controls.Add(c);
            return c;
        }

        static NumericUpDown Num(Control parent, int min, int max, decimal value, int x, int y)
        {
            NumericUpDown n = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)) };
            n.SetBounds(x, y, App.S(70), App.S(28));
            parent.Controls.Add(n);
            return n;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed) return;
                Cursor = Cursors.WaitCursor;
                FillFonts(true);
                Cursor = Cursors.Default;
            }));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            ctl.SettingsClosed();
        }
    }
}
