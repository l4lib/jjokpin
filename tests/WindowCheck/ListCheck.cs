using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>노트 목록의 오른쪽 클릭 메뉴, 사람이 누른 ‘지금 잠그기’의 알림, 단축키 창. 글과 암호는 모두 지어낸 것이다.</summary>
static partial class WindowCheck
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint how);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, int modifiers, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    static NoticeForm Told => Application.OpenForms.OfType<NoticeForm>().SingleOrDefault();

    static void Keys2(params Keys[] keys)
    {
        foreach (var k in keys) { keybd_event((byte)k, 0, 0, IntPtr.Zero); Pump(20); }
        foreach (var k in keys.Reverse()) { keybd_event((byte)k, 0, 2, IntPtr.Zero); Pump(20); }
        Pump(200);
    }

    static NoteForm FormOf(object row) => (NoteForm)row.GetType().GetField("Form").GetValue(row);

    // a 가 b 보다 앞에 있는지
    static bool Above(Form a, Form b) { for (var w = GetWindow(a.Handle, 2); w != IntPtr.Zero; w = GetWindow(w, 2)) if (w == b.Handle) return true; return false; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetDlgItemText(IntPtr hWnd, int id, System.Text.StringBuilder text, int max);
    static string question = ""; // 마지막으로 물은 글

    // 삭제할지 묻는 창에 답한다. 물은 횟수를 준다
    static int Confirm(bool yes, Action act)
    {
        var count = 0;
        using (var watch = new System.Windows.Forms.Timer { Interval = 150 })
        {
            watch.Tick += (s, e) =>
            {
                var box = FindWindow("#32770", "쪽핀");
                if (box == IntPtr.Zero) return;
                count++;
                var text = new System.Text.StringBuilder(500);
                GetDlgItemText(box, 0xFFFF, text, 500);
                if (count == 1) question = text.ToString();
                SendMessage(box, 0x111, (IntPtr)(yes ? 6 : 7), IntPtr.Zero); // WM_COMMAND, 예/아니요
            };
            watch.Start();
            act();
            Pump(700);
        }
        return count;
    }

    static void Lists(bool rowsToo, bool noticesToo)
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-list-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 12; i++)
        {
            var path = Path.Combine(dir, "notes", "n" + i.ToString("00") + ".md");
            File.WriteAllText(path, "secret" + i + "\r\nbody" + i);
            File.SetLastWriteTime(path, DateTime.Now.AddHours(-i - 1));
            File.WriteAllText(Path.ChangeExtension(path, ".json"), "{\"Color\":0,\"X\":" + (10 + i * 5) + ",\"Y\":10,\"Width\":300,\"Height\":260,\"Hidden\":" + (i == 11 ? "true" : "false") + "}");
        }
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(600);
            Func<int, NoteForm> note = i => Forms(app).SingleOrDefault(f => f.Note.Id == "n" + i.ToString("00"));
            if (rowsToo) Rows(app, store, dir, note);
            if (noticesToo)
            {
                note(5).Location = new Point(900, 20); // 창 관리자가 없는 화면에서는 겹친 창이 앞으로 오지 않는다
                Pump(200);
                Asked(First, () => Menu(note(5), "이 메모 잠그기"));
                Notices(app, store, note);
                Hotkeys(app);
            }
        }
        Directory.Delete(dir, true);
    }

    static void Rows(TrayApp app, NoteStore store, string dir, Func<int, NoteForm> note)
    {
        Call(app, "OpenList");
        Pump(400);
        var list = Field<ListForm>(app, "list");
        var rows = Field<ListBox>(list, "list");
        Func<NoteForm> chosen = () => FormOf(rows.SelectedItem);
        Func<int, int> rowOf = i => Enumerable.Range(0, rows.Items.Count).Single(r => FormOf(rows.Items[r]) == note(i));
        Func<int, Point> at = i => { var r = rows.GetItemRectangle(rowOf(i)); return rows.PointToScreen(new Point(r.X + 200, r.Y + 30)); };
        Func<int, string> reads = i => rows.Items[rowOf(i)].ToString();
        Func<ContextMenuStrip> menu = () => Field<ContextMenuStrip>(list, "menu");
        Func<string> items = () => string.Join(",", menu().Items.Cast<ToolStripItem>().Where(m => m.Available && !(m is ToolStripSeparator)).Select(m => m.Text));
        Action<string, string> pick = (name, sub) =>
        {
            ToolStrip from = menu();
            foreach (var text in new[] { name, sub }.Where(t => t != null))
            {
                var item = from.Items.Cast<ToolStripItem>().Single(m => m.Available && m.Text.StartsWith(text));
                Click(from.PointToScreen(new Point(item.Bounds.X + item.Bounds.Width / 3, item.Bounds.Y + item.Bounds.Height / 2)));
                from = (item as ToolStripMenuItem)?.DropDown;
            }
        };
        Action<int, string, string> choose = (i, name, sub) => { Click(at(i), true); pick(name, sub); Pump(300); };
        // 일을 한 뒤에도 목록이 맨 앞이고, 고른 줄과 목록의 자리가 그대로다
        Action<string, int, int> stays = (name, i, top) => Check(name + ": the list stays in front, same row, same place",
            GetForegroundWindow() == list.Handle && chosen() == note(i) && rows.TopIndex == top && Forms(app).Where(f => f.Visible).All(f => Above(list, f)),
            "front " + (GetForegroundWindow() == list.Handle) + ", row " + chosen().Note.Id + ", top " + rows.TopIndex);

        rows.TopIndex = 3;
        Click(at(5), true);
        Check("right click: the row is chosen, no note comes up", chosen() == note(5) && menu().Visible && GetForegroundWindow() != note(5).Handle);
        Check("menu of an ordinary note", items() == "제목 바꾸기…,색,이 메모 잠그기…,숨기기,삭제", items());
        Key(Keys.Escape);
        choose(5, "색", "분홍");
        Check("colour changed from the list", note(5).Note.Meta.Color != 0 && reads(5).Contains("분홍"), reads(5));
        stays("colour", 5, 3);
        var asked = Asked(p => { Type("named"); Key(Keys.Enter); }, () => choose(5, "제목 바꾸기", null));
        Check("title changed from the list", asked == 1 && note(5).Note.Title == "named" && reads(5).StartsWith("named"), reads(5));
        stays("title", 5, 3);
        asked = Asked(p => { Type("again"); Key(Keys.Enter); }, () => Key(Keys.F2));
        Check("F2 changes the title", asked == 1 && note(5).Note.Title == "again", note(5).Note.Title);
        stays("F2", 5, 3);

        // 키보드: 메뉴 키, Shift+F10
        Key(Keys.Apps);
        Check("menu key opens the menu on the chosen row", menu().Visible && menu().Items[0].Selected && chosen() == note(5));
        Key(Keys.Escape);
        Keys2(Keys.ShiftKey, Keys.F10);
        Check("Shift+F10 opens the menu", menu().Visible && menu().Items[0].Selected);
        Key(Keys.Escape);

        // 잠그기: 제목이 목록에서 사라진다
        asked = Asked(First, () => choose(5, "이 메모 잠그기", null));
        Check("locked from the list", asked == 1 && note(5).Note.Sealed && reads(5).StartsWith("잠긴 메모") && !reads(5).Contains("again"), reads(5));
        stays("lock", 5, 3);
        Click(at(5), true);
        Check("menu of a locked note", items() == "별명…,색,잠금 풀기…,숨기기,삭제", items());
        Key(Keys.Escape);
        asked = Asked(Cancel, () => Key(Keys.F2));
        Check("F2 on a locked note: no title window, says why", asked == 0 && Told != null);
        Key(Keys.Enter);
        Check("notice closes with Enter", Told == null);
        Asked(p => { Type("nick"); Key(Keys.Enter); }, () => choose(5, "별명", null));
        Check("nickname from the list", reads(5).StartsWith("nick"), reads(5));
        stays("nickname", 5, 3);
        asked = Asked(Enter, () => choose(5, "잠금 풀기", null));
        Check("opened from the list: open, but the list still hides the title", asked == 1 && !note(5).Note.Sealed && reads(5).StartsWith("nick") && NoteList.Preview(note(5).Note, app.Reveal).Contains("풀어"), reads(5));
        stays("unlock", 5, 3);
        Click(at(5), true);
        Check("menu of an open locked note", items() == "제목 바꾸기…,별명…,색,지금 잠그기,숨기기,삭제", items());
        pick("지금 잠그기", null);
        Pump(300);
        Check("lock now from the list: locked, no notice needed", note(5).Note.Sealed && Told == null);
        stays("lock now", 5, 3);

        // 잠금 메모: 물을 때 글이나 제목이 나오지 않는다. 별명만 나온다
        Confirm(false, () => Key(Keys.Delete));
        Check("locked, with a nickname: only the nickname", question.StartsWith("‘nick’ 메모를"), question);
        Asked(Enter, () => choose(5, "잠금 풀기", null));
        Confirm(false, () => Key(Keys.Delete));
        Check("open lock note: still only the nickname", !note(5).Note.Sealed && question.StartsWith("‘nick’ 메모를"), question);
        note(5).SetAlias("");
        Confirm(false, () => choose(5, "삭제", null));
        Check("open lock note without a nickname, from the menu", question.StartsWith("‘잠긴 메모’ 메모를"), question);
        note(5).SetAlias("nick");
        // 메뉴를 연 사이에 저절로 잠긴다
        Click(at(5), true);
        app.LockNow();
        asked = Asked(Cancel, () => { pick("제목 바꾸기", null); Pump(300); });
        Check("locked while the menu was open: change title says why", note(5).Note.Sealed && asked == 0 && Told?.Text.Contains("제목을 바꿀 수 없") == true, Told?.Text);
        Told?.Close();
        Pump(200);

        // 숨기기와 다시 보이기
        choose(4, "숨기기", null);
        Check("hidden from the list", !note(4).Visible && note(4).Note.Meta.Hidden && reads(4).Contains("숨김"));
        stays("hide", 4, 3);
        choose(4, "다시 보이기", null);
        Check("shown from the list", note(4).Visible && IsWindowVisible(note(4).Handle) && !note(4).Note.Meta.Hidden);
        stays("show again", 4, 3);
        rows.TopIndex = 5;
        rows.SelectedIndex = rowOf(11);
        var place = rows.TopIndex;
        choose(11, "다시 보이기", null); // 켤 때부터 숨어 있어 창이 한 번도 뜬 적이 없는 메모
        Check("a note that never had a window is shown", note(11).Visible);
        stays("first show", 11, place);
        note(11).SetTopMost(true);
        choose(11, "숨기기", null);
        choose(11, "다시 보이기", null);
        Check("pinned note shown again: the list keeps the keyboard", GetForegroundWindow() == list.Handle && note(11).Visible);
        note(11).SetTopMost(false);

        // 삭제: 묻고, 아니요면 그대로, 예면 그 자리의 줄을 고른다. 검색 칸의 Delete 는 글자를 지운다
        rows.TopIndex = 4;
        rows.SelectedIndex = rowOf(6);
        rows.Focus();
        Check("Delete asks, No keeps the note", Confirm(false, () => Key(Keys.Delete)) == 1 && note(6) != null);
        Check("the question names the note and says where it goes", question == "‘secret6’ 메모를 삭제할까요?\n지운 메모는 trash 폴더에 남아요.", question);
        stays("not deleted", 6, 4);
        // 숨기면 선택이 옆 메모로 옮겨 간다: 이름으로 알아챌 수 있다
        Field<CheckBox>(list, "hidden").Checked = false;
        rows.TopIndex = 6;
        choose(8, "숨기기", null);
        var next = chosen();
        Confirm(false, () => Key(Keys.Delete));
        Check("after hiding, the question names the row that is chosen now", next != note(8) && question.StartsWith("‘" + next.Note.Text.Split('\r')[0] + "’"), question);
        Field<CheckBox>(list, "hidden").Checked = true;
        rows.TopIndex = 6;
        choose(8, "다시 보이기", null);
        rows.TopIndex = 4;
        rows.SelectedIndex = rowOf(6);
        rows.Focus();
        var index = rowOf(6);
        Check("Delete asks, Yes deletes", Confirm(true, () => Key(Keys.Delete)) == 1 && note(6) == null && Directory.GetFiles(Path.Combine(dir, "trash"), "n06*").Length > 0);
        Check("after deleting: next row is chosen, same place", rows.SelectedIndex == index && rows.TopIndex == 4 && GetForegroundWindow() == list.Handle, rows.SelectedIndex + ", top " + rows.TopIndex);
        store.BeforeDisk = s => { if (s.StartsWith("move")) throw new IOException("in use"); };
        Check("cannot delete: asked, then told, note stays", Confirm(true, () => Key(Keys.Delete)) == 2 && Forms(app).Count == 11);
        store.BeforeDisk = null;
        var search = Field<TextBox>(list, "search");
        search.Focus();
        search.Text = "secret7";
        search.Select(0, 0);
        Check("Delete in the search box deletes a letter, not a note", Confirm(true, () => Key(Keys.Delete)) == 0 && search.Text == "ecret7" && note(7) != null, search.Text);
        search.Text = "";
        Pump(100);
        rows.TopIndex = rowOf(7) - 1;
        Click(at(7));
        Check("left click still brings the note up", GetForegroundWindow() == note(7).Handle);
        list.Close();
    }

    // 사람이 누른 ‘지금 잠그기’는 언제나 결과가 보인다. 여기서 n05 는 잠겨 있다
    static void Notices(TrayApp app, NoteStore store, Func<int, NoteForm> note)
    {
        Action tray = () => { Field<ToolStripMenuItem>(app, "lockNow").PerformClick(); Pump(300); };
        Func<string> title = () => Told?.Text ?? "";
        Action<int> open = i => Asked(Enter, () => { note(i).BringUp(); Pump(100); Click(Middle(Field<Control>(note(i), "locked"))); });
        tray();
        Check("all locked already: says so", title().Contains("이미"), title());
        tray();
        Check("pressed twice: one notice", Application.OpenForms.OfType<NoticeForm>().Count() == 1);
        open(5);
        tray();
        Check("one open: locked, seen on screen, no notice", note(5).Note.Sealed && Told == null, title());
        open(5);
        app.Vault.Open(note(5).Note, null);
        note(5).Hide(); // 창만 감춘다: 목록에서 푼 숨긴 메모와 같다
        tray();
        Check("only a hidden one was open: says it locked", note(5).Note.Sealed && title().Contains("잠갔습니다"), title());
        Told.Close();
        open(5);
        store.BeforeDisk = s => { throw new IOException("disk is full"); };
        Field<NoteEditor>(note(5), "box").AppendText(" more");
        note(5).Save(); // 저장 실패 알림은 이미 한 번 떴다
        tray();
        Check("cannot save: stays open and says why", !note(5).Note.Sealed && title().Contains("못했") && Told.AccessibleDescription.Contains("disk is full"), title());
        Told.Close();
        Menu(note(5), "지금 잠그기");
        Pump(300);
        Check("cannot save, from the note menu: says why", !note(5).Note.Sealed && title().Contains("못했"), title());
        Told.Close();
        // 저절로 잠글 때는 알리지 않는다
        app.LockNow();
        var settings = Field<Settings>(app, "settings");
        settings.AutoLockMinutes = 0; Call(app, "LockIdle"); settings.AutoLockMinutes = 600;
        Check("by itself: no notice", Told == null);
        store.BeforeDisk = null;
        app.LockNow();
        Check("saved again: locked, no notice", note(5).Note.Sealed && Told == null);
        open(5);
        Check("nothing was lost", Field<NoteEditor>(note(5), "box").Text.EndsWith(" more"));
        Confirm(true, () => Menu(note(5), "잠금 없애기"));
        tray();
        Check("nothing to lock: says why and how", !note(5).Note.Encrypted && title().Contains("없습니다") && Told.AccessibleDescription.Contains("이 메모 잠그기"), title());
        Told.Close();
        // 전체 잠금
        Asked(Enter, () => note(5).BeginInvoke((Action)(() => Call(app, "SetMode", note(5), LockMode.All))));
        tray();
        Check("all: locked, no notice", Forms(app).All(f => f.Note.Sealed) && Told == null, title());
        tray();
        Check("all, again: already locked", title().Contains("이미"), title());
        Told.Close();
        Call(app, "OnSessionSwitch", null, new Microsoft.Win32.SessionSwitchEventArgs(Microsoft.Win32.SessionSwitchReason.SessionLock));
        Pump(200);
        Check("windows lock: no notice", Told == null);
    }

    static void Hotkeys(TrayApp app)
    {
        var settings = Field<Settings>(app, "settings");
        var keys = Field<HotkeyWindow>(app, "hotkeys");
        Func<bool[]> live = () => settings.Hotkeys.Select(h => { HotkeyCombo c; return HotkeyCombo.TryParse(h, out c) && !keys.Free(c); }).ToArray();
        Check("start: only the new note key", string.Join(",", settings.Hotkeys) == "Ctrl+Alt+N,,,," && live()[0]);
        Action<Action<HotkeyForm, TextBox[], Label>> dialog = act =>
        {
            keys.Unregister(); // 설정 창이 떠 있는 동안과 같다
            using (var once = new System.Windows.Forms.Timer { Interval = 300 })
            {
                once.Tick += (s, e) =>
                {
                    var form = Application.OpenForms.OfType<HotkeyForm>().FirstOrDefault();
                    if (form == null) return;
                    once.Stop();
                    act(form, Field<TextBox[]>(form, "boxes"), Field<Label>(form, "error"));
                };
                once.Start();
                Call(app, "OpenHotkeys", (Form)null);
            }
            Call(app, "RegisterHotkeys");
        };
        dialog((form, box, error) =>
        {
            Click(Middle(box[4]));
            Keys2(Keys.ControlKey, Keys.Menu, Keys.K);
            Check("key typed", box[4].Text == "Ctrl + Alt + K", box[4].Text);
            Keys2(Keys.ControlKey, Keys.K);
            Check("Ctrl alone with a letter: refused with a reason", box[4].Text == "Ctrl + Alt + K" && error.Text.Length > 0, error.Text);
            Click(Middle(box[3]));
            Keys2(Keys.ControlKey, Keys.Menu, Keys.K);
            Key(Keys.Enter);
            Check("same key twice: told, stays open", form.Visible && error.Text.Contains("노트 목록") && error.Text.Contains("지금 잠그기"), error.Text);
            RegisterHotKey(IntPtr.Zero, 77, HotkeyCombo.Ctrl | HotkeyCombo.Alt, 'L'); // 다른 프로그램이 쓰는 것처럼
            Click(Middle(box[3]));
            Keys2(Keys.ControlKey, Keys.Menu, Keys.L);
            Check("used by another program: the key never comes, says so", box[3].Text == "Ctrl + Alt + K" && error.Text.Contains("받지 못했"), error.Text);
            UnregisterHotKey(IntPtr.Zero, 77);
            Keys2(Keys.ControlKey, Keys.Menu, Keys.L);
            RegisterHotKey(IntPtr.Zero, 77, HotkeyCombo.Ctrl | HotkeyCombo.Alt, 'L'); // 누른 뒤 확인 전에 가져갔다
            Key(Keys.Enter);
            Check("taken before saving: told, stays open", form.Visible && error.Text.Contains("Ctrl+Alt+L"), error.Text);
            UnregisterHotKey(IntPtr.Zero, 77);
            Click(Middle(box[0]));
            Key(Keys.Delete);
            Check("Delete clears", box[0].Text == "없음", box[0].Text);
            Key(Keys.Enter);
        });
        Check("saved: cleared, list and lock", string.Join(",", settings.Hotkeys) == ",,,Ctrl+Alt+L,Ctrl+Alt+K", string.Join(",", settings.Hotkeys));
        Check("both are live", live().SequenceEqual(new[] { false, false, false, true, true }));
        Keys2(Keys.ControlKey, Keys.Menu, Keys.K);
        Pump(300);
        Check("lock hotkey: notice", Told != null);
        Told?.Close();
        Keys2(Keys.ControlKey, Keys.Menu, Keys.L);
        Pump(300);
        Check("list hotkey: the list opens", Field<ListForm>(app, "list")?.Visible == true);
        dialog((form, box, error) => { Click(Middle(box[1])); Keys2(Keys.ControlKey, Keys.Menu, Keys.J); Key(Keys.Escape); });
        Check("cancelled: nothing changed", string.Join(",", settings.Hotkeys) == ",,,Ctrl+Alt+L,Ctrl+Alt+K");
    }
}
