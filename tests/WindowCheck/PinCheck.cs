using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>모두 위에 고정, 모두 고정 해제. 0~2 는 보이는 메모, 3 은 켤 때부터 숨긴 메모, 1 은 잠근 메모.</summary>
static partial class WindowCheck
{
    static void Pins()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-pin-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 4; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"X\":" + (40 + i * 60) + ",\"Y\":" + (40 + i * 40) + ",\"Width\":300,\"Height\":260,\"Hidden\":" + (i == 3 ? "true" : "false") + "}");
        }
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"HotkeyPinAll\":\"Ctrl+Alt+P\"}");
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            using (var app = new TrayApp(store, signal))
            {
                Pump(500);
                var n = Forms(app).OrderBy(f => f.Note.Id).ToArray();
                var item = Field<ToolStripMenuItem>(app, "pinAll");
                Action press = () => { item.PerformClick(); Pump(200); };
                Action hotkey = () => { Keys2(Keys.ControlKey, Keys.Menu, Keys.P); Pump(300); };
                Func<Form, bool> up = f => OnTop(f) && f.TopMost;

                Asked(First, () => app.LockNote(n[1], n[1]));
                Check("ready: one sealed, one never shown", n[1].Note.Sealed && !n[3].IsHandleCreated && !n[3].Visible);
                Check("none pinned: says pin all", item.Text == "모두 위에 고정" && item.Enabled && item.AccessibleName == "모두 위에 고정, Ctrl+Alt+P", item.AccessibleName);
                n[0].SetTopMost(true);
                Check("some pinned: still says pin all", item.Text == "모두 위에 고정", item.Text);

                n[0].BringUp(); n[2].BringUp(); n[1].BringUp();
                var between = Above(n[1], n[2]); // 0 은 고정해서 맨 앞이다
                var handleOfHidden = n[3].IsHandleCreated;
                press();
                Check("all pinned", n.All(f => f.Note.Meta.TopMost) && n.Take(3).All(up) && item.Text == "모두 고정 해제", item.Text);
                Check("hidden stays hidden, sealed stays sealed", !n[3].Visible && n[3].Note.Meta.Hidden && n[3].IsHandleCreated == handleOfHidden && n[1].Note.Sealed);
                Check("the notes keep their order", Above(n[0], n[1]) && Above(n[0], n[2]) && Above(n[1], n[2]) == between);
                Check("the pin button of each note agrees", n.All(f => Field<Control>(f, "pin").AccessibleName == "항상 위 고정 해제"));
                n[3].BringUp();
                Check("the hidden one is pinned when shown", up(n[3]));
                n[3].HideNote();
                Pump(1300);
                Check("it is on the disk", Directory.GetFiles(Path.Combine(dir, "notes"), "*.json").All(f => File.ReadAllText(f).Contains("\"TopMost\":true")));

                // 다른 창에서 글을 쓰는 동안 단축키로
                using (var other = new Form { Text = "other", Left = 700, Top = 400 })
                {
                    var typing = new TextBox();
                    other.Controls.Add(typing);
                    other.Show();
                    other.Activate();
                    typing.Focus();
                    Pump(200);
                    hotkey();
                    Check("hotkey: all unpinned, also the hidden one", n.All(f => !f.Note.Meta.TopMost && !f.TopMost) && n.Take(3).All(f => !OnTop(f)) && !n[3].Visible && item.Text == "모두 위에 고정", item.Text);
                    Type("a");
                    Check("the keyboard stayed in the other window", GetForegroundWindow() == other.Handle && typing.Text == "a", typing.Text);
                    hotkey();
                    Type("b");
                    Check("pinning: stayed as well", n.All(f => f.Note.Meta.TopMost) && GetForegroundWindow() == other.Handle && typing.Text == "ab", typing.Text);
                    Check("still in order", Above(n[0], n[1]) && Above(n[0], n[2]) && Above(n[1], n[2]) == between);
                }
                n[2].SetTopMost(false);
                Check("one unpinned by hand: says pin all again", item.Text == "모두 위에 고정");

                // 설정 창이 떠 있을 때
                using (var once = new System.Windows.Forms.Timer { Interval = 400 })
                {
                    once.Tick += (s, e) =>
                    {
                        once.Stop();
                        var form = Application.OpenForms.OfType<SettingsForm>().Single();
                        press();
                        Check("settings open: the notes do not cover it", n.Take(3).All(f => up(f) && Above(form, f)));
                        press();
                        Check("  nor when unpinned", n.Take(3).All(f => !OnTop(f) && Above(form, f)));
                        press();
                        form.DialogResult = DialogResult.Cancel;
                    };
                    once.Start();
                    Call(app, "OpenSettings", SettingsTab.General);
                }
                app.NewNote();
                Check("a new note is not pinned", !Forms(app).Last().Note.Meta.TopMost && item.Text == "모두 위에 고정");
                app.Delete(Forms(app).Last(), null);
                Check("deleted: all pinned again", item.Text == "모두 고정 해제");
                foreach (var f in n) f.Save();
            }
            using (var app = new TrayApp(new NoteStore(dir), signal))
            {
                Pump(500);
                var item = Field<ToolStripMenuItem>(app, "pinAll");
                Check("started again: still pinned, hidden and sealed", Forms(app).All(f => f.Note.Meta.TopMost) && Forms(app).Count(f => f.Visible && OnTop(f)) == 3 && Forms(app).Count(f => f.Note.Sealed) == 1 && item.Text == "모두 고정 해제");
                foreach (var f in Forms(app).ToArray()) app.Delete(f, null);
                Check("no notes: greyed", !item.Enabled && item.Text == "모두 위에 고정");
                Keys2(Keys.ControlKey, Keys.Menu, Keys.P);
                Pump(200);
                Check("no notes, hotkey: nothing", Forms(app).Count == 0);
                app.NewNote();
                Check("a note again: can be used", item.Enabled);
            }
        }
        Directory.Delete(dir, true);
    }
}
