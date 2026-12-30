using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>설정 여섯 화면, 노트 목록, 암호와 별명을 묻는 창을 화면에 보이는 그대로 찍는다. 글은 모두 지어낸 것이다.</summary>
static partial class WindowCheck
{
    static void Shots(string to)
    {
        Directory.CreateDirectory(to);
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-shots-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        var texts = new[] { "오늘의 할 일\n기획안 한 번 더 읽기", "장보기\n우유, 사과, 빵", "여행 준비\n숙소 예약 확인" };
        for (var i = 0; i < texts.Length; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), texts[i]);
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"Color\":" + i + (i == 2 ? ",\"Hidden\":true}" : "}"));
        }
        using (var probe = new Font("Malgun Gothic", 9f))
        {
            Console.WriteLine("windows " + Environment.OSVersion.Version + ", dpi " + (int)(Menus.Scale * 96) + " (" + (int)(Menus.Scale * 100) + "%), screen " + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height);
            Console.WriteLine("language " + CultureInfo.CurrentUICulture.Name + ", region " + CultureInfo.CurrentCulture.Name + ", installed " + CultureInfo.InstalledUICulture.Name);
            Console.WriteLine("Malgun Gothic " + (probe.Name == "Malgun Gothic" ? "yes" : "NO, uses " + probe.Name) + ", width of a known sentence " + TextRenderer.MeasureText("이만큼 쓰지 않거나 윈도우를 잠글 때, 절전에 들어갈 때 다시 잠급니다.", probe, Size.Empty, TextFormatFlags.NoPadding).Width + " (381 on a Korean Windows at 100%)");
        }
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(500);
            using (var once = new System.Windows.Forms.Timer { Interval = 300 })
            {
                once.Tick += (s, e) =>
                {
                    var form = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
                    if (form == null) return;
                    once.Stop();
                    try
                    {
                        var side = Field<ListBox>(form, "side");
                        var tabs = (SettingsTab[])Enum.GetValues(typeof(SettingsTab));
                        side.Focus();
                        foreach (var tab in tabs)
                        {
                            if (tab != tabs[0]) Key(Keys.Down);
                            OnlyLit(side, (int)tab, "arrow key");
                        }
                        Shot(form, Path.Combine(to, "after-arrow-keys.png"));
                        form.Go(tabs[0]);
                        side.Invalidate(); // 앞에서 남은 것을 지우고 마우스로 다시
                        Pump(200);
                        // 차례로 누르며 찍는다. 앞 칸이 켜진 채 남으면 그림에도 보인다
                        foreach (var tab in tabs)
                        {
                            ClickRow(side, (int)tab);
                            OnlyLit(side, (int)tab, "mouse");
                            var close = Touching(Field<SettingsPage[]>(form, "pages")[(int)tab]);
                            Check("nothing touches: " + tab, close.Count == 0, string.Join(" / ", close));
                            Shot(form, Path.Combine(to, "settings-" + ((int)tab + 1) + "-" + tab + ".png"));
                        }
                    }
                    finally { form.DialogResult = DialogResult.Cancel; }
                };
                once.Start();
                Call(app, "OpenSettings", SettingsTab.General);
            }
            Call(app, "OpenList");
            Pump(500);
            Shot(Application.OpenForms.OfType<ListForm>().Single(), Path.Combine(to, "list.png"));
            // 암호와 별명을 묻는 창. 답하지 않고 닫는다
            var note = Field<List<NoteForm>>(app, "forms").First();
            Question("ask-first-lock", to, () => Call(app, "LockAppByHand"));
            Question("ask-first-password", to, () => app.CreatePassword());
            Question("ask-alias", to, () => app.AskAlias(note));
        }
        Directory.Delete(dir, true);
    }

    static void Question(string name, string to, Action open)
    {
        var asked = Asked(prompt =>
        {
            var label = prompt.Controls.OfType<Label>().OrderBy(l => l.Top).First();
            var needs = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            var widest = label.Text.Split('\n').Max(l => TextRenderer.MeasureText(l, label.Font).Width);
            Check(name + ": all of the question is there", label.Height >= needs, "has " + label.Height + ", needs " + needs + ", widest line " + widest + " of " + label.Width);
            Shot(prompt, Path.Combine(to, name + ".png"));
            Cancel(prompt);
        }, open);
        Check(name + ": opened once", asked == 1, "asked " + asked);
    }

    // 화면에서 읽는다
    static void OnlyLit(ListBox side, int row, string how)
    {
        using (var shot = new Bitmap(side.Width, side.Height))
        {
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(side.PointToScreen(Point.Empty), Point.Empty, shot.Size);
            var lit = Enumerable.Range(0, side.Items.Count).Where(i => Lit(shot, i * side.ItemHeight, side)).ToList();
            Check(how + ", row " + row + ": only that row is lit", lit.Count == 1 && lit[0] == row, "lit " + string.Join(",", lit));
        }
    }

    static void ClickRow(ListBox side, int row)
    {
        Cursor.Position = side.PointToScreen(new Point(side.Width / 2, row * side.ItemHeight + side.ItemHeight / 2));
        Pump(50);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        Pump(50);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        Pump(300);
        Check("clicked row " + row, side.SelectedIndex == row, "selected " + side.SelectedIndex);
    }

    static void Shot(Form form, string file)
    {
        using (var shot = new Bitmap(form.Width, form.Height))
        {
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(form.Location, Point.Empty, form.Size);
            shot.Save(file);
        }
        Console.WriteLine("saved " + Path.GetFileName(file));
    }
}
