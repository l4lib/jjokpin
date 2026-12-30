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
