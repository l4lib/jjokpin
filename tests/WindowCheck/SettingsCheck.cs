using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>트레이 메뉴와 설정 창. 업데이트는 이 프로그램이 띄운 가짜 서버에만 묻는다.</summary>
static partial class WindowCheck
{
    /// <summary>받은 요청을 적고 정해 둔 답을 준다.</summary>
    sealed class FakeServer : IDisposable
    {
        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        public readonly List<string> Asked = new List<string>();
        public string Answer = "";
        public string Address => "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/latest";

        public FakeServer()
        {
            listener.Start();
            new Thread(() =>
            {
                try
                {
                    while (true)
                        using (var client = listener.AcceptTcpClient())
                        using (var stream = client.GetStream())
                        {
                            var text = "";
                            var part = new byte[4096];
                            while (!text.Contains("\r\n\r\n")) { var n = stream.Read(part, 0, part.Length); if (n == 0) break; text += Encoding.ASCII.GetString(part, 0, n); }
                            lock (Asked) Asked.Add(text);
                            var bytes = Encoding.UTF8.GetBytes(Answer);
                            stream.Write(bytes, 0, bytes.Length);
                        }
                }
                catch (SocketException) { }
                catch (IOException) { }
            }) { IsBackground = true }.Start();
        }

        public static string Ok(string body) => Http("200 OK", body);
        public static string Http(string status, string body) => "HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\nConnection: close\r\n\r\n" + body;
        public void Dispose() => listener.Stop();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
    static bool OnTop(Form f) => (GetWindowLong(f.Handle, -20) & 8) != 0; // WS_EX_TOPMOST

    // 목록의 한 칸을 그리게 하고 고른 모양인지 본다
    static bool Lit(ListBox side, int row, DrawItemState state)
    {
        using (var shot = new Bitmap(side.Width, side.ItemHeight))
        using (var g = Graphics.FromImage(shot))
        {
            typeof(ListBox).GetMethod("OnDrawItem", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(side, new object[] { new DrawItemEventArgs(g, side.Font, new Rectangle(0, 0, shot.Width, shot.Height), row, state) });
            return Lit(shot, 0, side);
        }
    }
    static bool Lit(Bitmap shot, int top, ListBox side) => shot.GetPixel(side.Width - 10, top + side.ItemHeight / 2).ToArgb() != side.BackColor.ToArgb();

    // 설명과 그 아래 것이 겹치거나 4px 보다 가까운 것, 다 들어가지 않은 설명. 굵은 작은 제목은 보지 않는다
    static List<string> Touching(Control parent)
    {
        var bad = new List<string>();
        var all = parent.Controls.Cast<Control>().Where(c => (c.Text.Length > 0 || c is Panel) && !(c is Label && c.Font.Bold)).OrderBy(c => c.Top).ToList();
        Func<Control, string> name = c => c.Text.Length > 0 ? c.Text.Substring(0, Math.Min(12, c.Text.Length)) : c.AccessibleName ?? c.GetType().Name;
        foreach (var c in all)
        {
            if (c is Panel) bad.AddRange(Touching(c));
            if (c is RoundRadio radio && radio.Detail != null && radio.Height < Menus.S(23) + TextRenderer.MeasureText(radio.Detail, radio.Font, new Size(radio.Width - Menus.S(26), int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.WordBreak).Height) bad.Add("cut: " + name(c));
            foreach (var d in all.Where(d => d != c && d.Top >= c.Top && all.IndexOf(d) > all.IndexOf(c)))
            {
                var near = c.Bounds;
                if (c is Label) near.Height += 4;
                if (near.IntersectsWith(d.Bounds)) bad.Add(name(c) + " > " + name(d));
            }
        }
        return bad;
    }

    // 암호와 이름을 묻는 창의 안내 글이 다 보이고 그 아래 칸, 단추와 겹치지 않는다. 고치기 전 코드에는 CardForm.Body 가 없어 보통 글자로만 본다
    static void Prompts()
    {
        var body = typeof(CardForm).GetField("Body", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var normal = (Font)body?.GetValue(null);
        var asks = new Dictionary<string, Func<PromptForm>>
        {
            { "first lock", () => new PromptForm("마스터 암호 정하기", "쪽핀을 다시 열 때 쓸 암호입니다. 메모를 잠글 때도 이 암호를 씁니다.\n쪽핀 잠금은 화면을 가리는 기능입니다.\n암호화하지 않은 메모 파일은 폴더에서 그대로 열립니다.\n파일까지 지키려면 잠금 설정에서 ‘전체 잠그기’를 쓰세요.", new[] { "새 암호", "새 암호 다시" }, true, "알고 있어요.", "정하기", v => null) },
            { "long alias", () => new PromptForm("메모 잠금 풀기", "‘" + string.Concat(Enumerable.Repeat("가나 다라 & 마바 ", 3)).Substring(0, NoteMeta.MaxAlias) + "’ 메모를 엽니다.", new[] { "마스터 암호" }, true, null, "풀기", v => null) },
            { "one line", () => new PromptForm("쪽핀 풀기", "쪽핀이 잠겨 있습니다.", new[] { "마스터 암호" }, true, null, "풀기", v => null) },
        };
        foreach (var points in body == null ? new[] { 9f } : new[] { 9f, 9.75f, 10.5f })
            using (var wide = new Font("Malgun Gothic", points))
            {
                body?.SetValue(null, wide);
                try
                {
                    foreach (var ask in asks)
                        using (var form = ask.Value())
                        {
                            form.Show();
                            Pump(50);
                            var all = form.Controls.Cast<Control>().OrderBy(c => c.Top).ToList();
                            var label = (Label)all[0];
                            var needs = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                            var error = Field<Label>(form, "error");
                            var button = all.OfType<RoundButton>().Min(b => b.Top);
                            Check("letters of " + points + " pt, question all there: " + ask.Key, label.Height >= needs && all[1].Top >= label.Top + needs && error.Bottom <= button,
                                "has " + label.Height + ", needs " + needs + ", next at " + (all[1].Top - label.Top) + ", error to " + error.Bottom + ", buttons at " + button);
                            if (ask.Key == "long alias" && points == 9f) Check("the & in an alias is shown", !label.UseMnemonic);
                        }
                }
                finally { body?.SetValue(null, normal); }
            }
    }

    static void Settles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-settings-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 3; i++) File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"Hotkey\":\"Ctrl+Alt+N\",\"HotkeyLock\":\"Ctrl+Alt+K\"}");
        using (var server = new FakeServer())
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            UpdateCheck.Address = server.Address;
            Pump(500);
            var settings = Field<Settings>(app, "settings");
            var tray = Field<NotifyIcon>(app, "tray");
            var menu = tray.ContextMenuStrip;
            var v = UpdateCheck.Current;
            Func<ToolStripItem[]> shown = () => menu.Items.Cast<ToolStripItem>().Where(i => i.Available).ToArray();
            Func<string, string> value = text => shown().Single(i => i.Text == text).Tag.ToString();

            Check("version has no commit in it", v.Split('.').Length == 3 && !v.Contains("+"), v);
            Check("tip and first line: three notes", tray.Text == "쪽핀 " + v + " · 메모 3개" && shown()[0].Text == tray.Text, tray.Text);
            Forms(app)[0].HideNote();
            Check("one hidden", tray.Text.EndsWith("메모 3개 (숨김 1)") && shown()[0].Text == tray.Text, tray.Text);
            Forms(app)[0].BringUp();
            app.NewNote();
            Check("shown again, one more", tray.Text.EndsWith("메모 4개"), tray.Text);
            app.Delete(Forms(app).Last(), null);
            Check("one deleted", tray.Text.EndsWith("메모 3개"), tray.Text);
            Check("menu in groups", string.Join(",", shown().Skip(1).Select(i => i is ToolStripSeparator ? "|" : i.Text)) ==
                "|,새 메모,모두 보이기,모두 숨기기,모두 위에 고정,노트 목록…,쪽핀 잠그기,|,설정…,어두운 테마,데이터 폴더 열기,|,업데이트 확인…,쪽핀 정보,|,종료", string.Join(",", shown().Select(i => i.Text)));
            Check("keys on the right, only those that are set", value("새 메모") == "Ctrl+Alt+N" && value("쪽핀 잠그기") == "Ctrl+Alt+K" && value("노트 목록…") == "");

            Action<SettingsTab, Action<SettingsForm>> dialog = (tab, act) =>
            {
                using (var once = new System.Windows.Forms.Timer { Interval = 300 })
                {
                    once.Tick += (s, e) =>
                    {
                        var form = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
                        if (form == null) return;
                        once.Stop();
                        try { act(form); }
                        finally { if (!form.IsDisposed && form.DialogResult == DialogResult.None) form.DialogResult = DialogResult.Cancel; }
                    };
                    once.Start();
                    Call(app, "OpenSettings", tab);
                }
            };
            Func<SettingsForm, SettingsPage> page = f => Field<SettingsPage[]>(f, "pages").Single(p => p.Visible);

            // 키보드만으로
            dialog(SettingsTab.General, f =>
            {
                Check("opens on the list at 일반", f.ActiveControl == Field<ListBox>(f, "side") && page(f) == f.General);
                var names = new List<string>();
                for (var i = 0; i < 6; i++) { names.Add(page(f).AccessibleName); Key(Keys.Down); }
                Check("arrow keys walk the six pages", string.Join(",", names) == "일반,글꼴·모양,단축키,잠금,업데이트,정보", string.Join(",", names));
                for (var i = 0; i < 4; i++) Key(Keys.Up);
                Key(Keys.Tab);
                Check("Tab goes into the page", page(f) == f.Look && f.Look.ContainsFocus);
                Key(Keys.Tab); Key(Keys.Down); // 크기: 17 → 19
                Key(Keys.Tab); Key(Keys.Right); // 어둡게
                Check("size and theme by keys", f.Look.PointSize == 14.25f && f.Look.Dark, f.Look.PointSize + " " + f.Look.Dark);
                Check("nothing is applied yet", !JjokPin.Theme.Dark && settings.FontSize == 12.75f);
                Key(Keys.Enter);
                Check("Enter applies and closes", f.DialogResult == DialogResult.OK);
            });
            Check("applied and saved", JjokPin.Theme.Dark && settings.FontSize == 14.25f && new NoteStore(dir).LoadSettings().Theme == Settings.DarkTheme);
            dialog(SettingsTab.Look, f => { Key(Keys.Tab); Key(Keys.Tab); Key(Keys.Down); Key(Keys.Escape); });
            Check("Escape: nothing changed", settings.FontSize == 14.25f);
            foreach (var tab in new[] { SettingsTab.Update, SettingsTab.About }) dialog(tab, f => Check("opens at " + tab, page(f).AccessibleName == (tab == SettingsTab.Update ? "업데이트" : "정보")));

            // 다 들어가는지: 쪽마다 스크롤 없이, 글이 칸을 넘지 않게
            dialog(SettingsTab.General, f =>
            {
                foreach (SettingsTab tab in Enum.GetValues(typeof(SettingsTab)))
                {
                    f.Go(tab);
                    var p = page(f);
                    var over = p.Controls.Cast<Control>().Where(c => c.Right > p.ClientSize.Width || c.Bottom > p.ClientSize.Height).Select(c => c.Text).ToList();
                    Check("fits: " + tab, over.Count == 0, string.Join(" / ", over));
                }
            });

            // 왼쪽 목록: 지나온 칸이 고른 모양으로 남지 않는다
            dialog(SettingsTab.General, f =>
            {
                var side = Field<ListBox>(f, "side");
                f.Go(SettingsTab.Hotkeys);
                // 윈도우는 SelectedIndex 가 아직 앞 칸일 때 그 칸을 ‘고르지 않은 모양’으로 그리라고 할 수 있다
                Check("told to draw the old row as not chosen while SelectedIndex is still there", !Lit(side, 2, DrawItemState.None));
                Check("told to draw the new row as chosen before SelectedIndex moves", Lit(side, 3, DrawItemState.Selected));
                var lit = new List<string>();
                foreach (var walk in new[] { SettingsTab.General, SettingsTab.Look, SettingsTab.Hotkeys, SettingsTab.Lock, SettingsTab.About, SettingsTab.Update })
                {
                    using (var g = side.CreateGraphics()) g.Clear(Color.Magenta); // 앞에서 잘못 그린 것이 남아 있어도
                    f.Go(walk);
                    Pump(100);
                    using (var shot = new Bitmap(side.Width, side.Height))
                    {
                        using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(side.PointToScreen(Point.Empty), Point.Empty, shot.Size);
                        var rows = Enumerable.Range(0, 6).Where(i => Lit(shot, i * side.ItemHeight, side)).ToList();
                        if (rows.Count != 1 || rows[0] != (int)walk || shot.GetPixel(side.Width - 1, side.Height - 1).ToArgb() != side.BackColor.ToArgb()) lit.Add(walk + ":" + string.Join(",", rows));
                    }
                }
                Check("on the screen only the chosen row is lit, whatever was there before", lit.Count == 0, string.Join(" / ", lit));
            });

            // 맑은 고딕은 Wine 의 대신 쓰는 글꼴보다 9% 쯤 넓다(9.75pt 는 13px, 폭이 8% 는다). 설명이 한 줄 더 길어져도 아래 것과 붙지 않는다
            var body = typeof(SettingsPage).GetField("Body", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var normal = (Font)body.GetValue(null);
            foreach (var points in new[] { 9f, 9.75f })
                using (var wide = new Font(normal.FontFamily, points))
                {
                    body.SetValue(null, wide);
                    try
                    {
                        dialog(SettingsTab.General, f =>
                        {
                            foreach (SettingsTab tab in Enum.GetValues(typeof(SettingsTab)))
                            {
                                f.Go(tab);
                                if (tab == SettingsTab.Update) Call(page(f), "Tell", "새 버전", "내려받기는 브라우저에서 합니다.\n쪽핀을 종료하고 JjokPin.exe 를 새 파일로 덮어쓰세요. 메모는 그대로 남습니다. 메모는 그대로 남습니다.", Color.Black);
                                var bad = Touching(page(f));
                                Check("letters of " + points + " pt, nothing touches: " + tab, bad.Count == 0, string.Join(" / ", bad));
                            }
                        });
                    }
                    finally { body.SetValue(null, normal); }
                }

            Prompts();

            // 잠금 방식을 바꾸다 그만두면 창이 남는다
            dialog(SettingsTab.Lock, f =>
            {
                f.Lock.Mode = LockMode.Selected;
                Field<RoundRadio[]>(f.Lock, "minutes")[2].Checked = true;
                Field<RoundCheck>(f.Lock, "hide").Checked = true;
                Field<ComboBox>(f.Look, "size").SelectedIndex = 6;
                Field<TextBox[]>(f.Hotkeys, "boxes")[1].Tag = "Ctrl+Alt+S";
                var file = File.ReadAllText(Path.Combine(dir, "settings.json"));
                var asked = Asked(Cancel, () => Key(Keys.Enter));
                Check("password cancelled: nothing else was applied or saved", File.ReadAllText(Path.Combine(dir, "settings.json")) == file && settings.AutoLockMinutes == 5 && !settings.HideFromCapture && settings.FontSize == 14.25f && settings.Hotkeys[1] == "");
                Check("lock way, password cancelled: window stays, shows the old way", asked == 1 && f.DialogResult == DialogResult.None && f.Lock.Mode == LockMode.Off && !app.Vault.HasPassword, "asked " + asked);
                f.Lock.Mode = LockMode.Selected;
                asked = Asked(First, () => Key(Keys.Enter));
                Check("lock way: password made, window closes", asked == 1 && f.DialogResult == DialogResult.OK && app.Vault.Mode == LockMode.Selected, "asked " + asked);
            });
            Check("lock way: the rest was applied with it", settings.AutoLockMinutes == 15 && settings.HideFromCapture && settings.FontSize == 21f && settings.Hotkeys[1] == "Ctrl+Alt+S");

            // 항상 위에 고정한 메모에 가리지 않고, 다른 프로그램을 열 때는 내려온다
            dialog(SettingsTab.General, f =>
            {
                var up = OnTop(f);
                Call(f.General, "Outside");
                Pump(300);
                Check("above pinned notes, until something else is opened", up && !OnTop(f));
                using (var other = new Form { Text = "other" })
                {
                    other.Show();
                    other.Activate();
                    Pump(200);
                    Check("stays down while the other window is used", GetForegroundWindow() == other.Handle && !OnTop(f));
                    f.Activate();
                    Pump(200);
                    Check("back to it: above pinned notes again", GetForegroundWindow() == f.Handle && OnTop(f));
                }
            });

            // 업데이트
            Check("nothing was asked without the button", server.Asked.Count == 0);
            dialog(SettingsTab.Update, f =>
            {
                var p = page(f);
                var ask = Field<Button>(p, "ask");
                Func<string> says = () => Field<Label>(p, "result").Text + " / " + Field<Label>(p, "detail").Text;
                Func<bool> links = () => Field<Button>(p, "open").Visible && Field<LinkLabel>(p, "changes").Visible;
                Pump(500);
                Check("opening the page asks nothing", server.Asked.Count == 0 && !links());
                Action<string> press = answer =>
                {
                    server.Answer = answer;
                    ask.Focus();
                    Key(Keys.Space);
                    var clock = Stopwatch.StartNew();
                    while (Field<bool>(p, "busy") && clock.ElapsedMilliseconds < 15000) Pump(50);
                    if (!ask.Focused) Check("the keyboard stays on the button", false);
                };
                press(FakeServer.Ok("{\"tag_name\":\"v99.0.1\",\"html_url\":\"https://example.com/evil\",\"body\":\"글\"}"));
                Check("new version: shown with links", says().Contains("99.0.1") && links(), says());
                var sent = server.Asked.Single();
                Check("one plain request, nothing about the user", sent.StartsWith("GET /latest HTTP/1.1") && sent.Contains("User-Agent: JjokPin\r\n") && !sent.Contains(v) && !sent.Contains("Cookie") && !sent.Contains(Environment.UserName + "\r\n") && sent.Split('\n').Length <= 7, sent.Replace("\r\n", " | "));
                var found = Field<Release>(p, "found");
                Check("opens only our own page", found.Page == "https://github.com/l4lib/jjokpin/releases/tag/v99.0.1", found.Page);
                press(FakeServer.Ok("{\"tag_name\":\"v" + v + "\"}"));
                Check("same version: up to date", says().Contains("가장 새 버전") && !links(), says());
                press(FakeServer.Ok("{\"tag_name\":\"v0.9.0\"}"));
                Check("older release: up to date", says().Contains("가장 새 버전") && !links(), says());
                press(FakeServer.Http("403 Forbidden", "{}"));
                Check("too many requests: says so", says().Contains("확인하지 못") && says().Contains("막았습니다") && !links(), says());
                press(FakeServer.Http("407 Proxy Authentication Required", "{}"));
                Check("company proxy: says so, not GitHub", says().Contains("프록시"), says());
                press(FakeServer.Http("404 Not Found", "{}"));
                Check("no release: says so", says().Contains("찾지 못했습니다"), says());
                press(FakeServer.Http("500 Oops", ""));
                Check("server error: says so", says().Contains("500"), says());
                press(FakeServer.Ok("<html>login</html>"));
                Check("not an answer: says so", says().Contains("읽지 못했습니다"), says());
                press(FakeServer.Ok("\0{\"tag_name\":\"v99.0.1\"}"));
                Check("odd bytes: says so, the button works again", says().Contains("읽지 못했습니다") && !Field<bool>(p, "busy"), says());
                press("HTTP/1.1 200 OK\r\nContent-Length: 500\r\n\r\n{\"tag");
                Check("cut in the middle: says so", says().Contains("확인하지 못"), says());
                server.Dispose();
                Pump(200);
                press("");
                Check("no connection: says so", says().Contains("연결하지 못했습니다"), says());
                Key(Keys.Escape);
            });
        }
        Directory.Delete(dir, true);
        JjokPin.Theme.Dark = false;
    }
}
