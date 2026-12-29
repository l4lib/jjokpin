using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using JjokPin.Core;
using Microsoft.Win32;

namespace JjokPin
{
    /// <summary>트레이 아이콘, 전역 단축키, 메모 창 목록을 관리한다.</summary>
    sealed partial class TrayApp : ApplicationContext
    {
        readonly NoteStore store;
        readonly Settings settings;
        readonly List<NoteForm> forms = new List<NoteForm>();
        readonly NotifyIcon tray;
        readonly HotkeyWindow hotkey;
        readonly Control ui = new Control();
        readonly RegisteredWaitHandle showWait;
        bool saveErrorShown;

        public Icon AppIcon { get; }
        public string FontFamily => settings.FontFamily;
        /// <summary>새 메모의 글자 크기. 메모 위쪽 바에 100% 로 보인다.</summary>
        public float NormalFont => settings.FontSize;
        ListForm list;
        readonly ToolStripMenuItem lockNow;

        public TrayApp(NoteStore store, EventWaitHandle showSignal)
        {
            this.store = store;
            settings = store.LoadSettings();
            vault = new Vault(store);
            session = new LockSession(vault, this);
            Theme.Dark = settings.Theme == Settings.DarkTheme;
            ToolStripManager.Renderer = new ThemeRenderer();
            using (var s = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico"))
                AppIcon = new Icon(s, SystemInformation.IconSize); // 화면 배율에 맞는 크기
            ui.CreateControl();
            var forceHandle = ui.Handle;

            var menu = new ContextMenuStrip();
            var dark = Menus.Item("어두운 테마", (s, e) => SetTheme(!Theme.Dark));
            lockNow = Menus.Item("지금 잠그기", (s, e) => LockNow());
            menu.Items.AddRange(new ToolStripItem[]
            {
                Menus.Heading("쪽핀"), new ToolStripSeparator(),
                Menus.Item("새 메모", (s, e) => NewNote()),
                Menus.Item("모두 보이기", (s, e) => ShowAll()),
                Menus.Item("모두 숨기기", (s, e) => HideAll()),
                Menus.Item("노트 목록…", (s, e) => OpenList()),
                lockNow,
                new ToolStripSeparator(),
                Menus.Item("설정…", (s, e) => OpenSettings()),
                Menus.Item("글꼴…", (s, e) => OpenFonts()),
                dark,
                Menus.Item("데이터 폴더 열기", (s, e) => System.Diagnostics.Process.Start(store.Root)),
                Menus.Item("종료", (s, e) => Quit()),
            });
            float scale;
            using (var g = ui.CreateGraphics()) scale = g.DpiX / 96f;
            Menus.Style(menu, (int)(276 * scale), (int)(25 * scale), images: false, new MenuLayout { Text = 22, Heading = 22, Mark = 240 });
            menu.Opening += (s, e) =>
            {
                dark.ShortcutKeyDisplayString = Theme.Dark ? "✓" : null;
                dark.AccessibleName = Theme.Dark ? "어두운 테마 (켜짐)" : "어두운 테마";
            };

            tray = new NotifyIcon { Icon = new Icon(AppIcon, SystemInformation.SmallIconSize), Text = "쪽핀", ContextMenuStrip = menu, Visible = true };
            tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowAll(); };

            hotkey = new HotkeyWindow(NewNote);
            if (!RegisterHotkey(settings.Hotkey))
                Balloon("단축키 " + settings.Hotkey + " 를 쓸 수 없습니다. 다른 프로그램이 쓰고 있을 수 있습니다. 설정에서 바꿔 주세요.");

            var rescued = vault.Mode == LockMode.All ? 0 : store.Rescue();
            foreach (var note in store.LoadAll()) Open(note);
            if (rescued > 0) Balloon("지난번에 저장하다 멈춘 글 " + rescued + "개를 메모로 되살렸습니다. 원래 메모는 그대로 있습니다.");
            if (forms.Count == 0 && vault.Mode != LockMode.All) NewNote();

            showWait = ThreadPool.RegisterWaitForSingleObject(showSignal,
                (o, timedOut) => { if (!ui.IsDisposed) ui.BeginInvoke((Action)ShowAll); }, null, Timeout.Infinite, false);
            SystemEvents.SessionEnding += OnSessionEnding;
            StartLock();
        }

        NoteForm Open(Note note)
        {
            note.Meta.Normalize(Palette.ColorNames.Length);
            var form = new NoteForm(this, note);
            forms.Add(form);
            if (!note.Meta.Hidden) form.Show();
            return form;
        }

        public void NewNote()
        {
            if (vault.Mode == LockMode.All && !session.UnlockAll()) return; // 전체 잠금에서는 새 메모도 처음부터 암호화한다
            // 디스크가 꽉 차 저장하지 못해도 창은 띄운다. 글은 다른 메모처럼 창에 들고 있다가 저장할 수 있을 때 저장한다
            var note = store.New(DateTime.Now, vault.Mode == LockMode.All ? session.Ring.Current : null);

            // 겹쳐 보이지 않게 조금씩 비켜서 띄운다
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            var step = 28 * (forms.Count % 8);
            // 기본 크기는 배율 100% 기준이므로 새 메모에만 화면 배율을 곱한다
            using (var g = ui.CreateGraphics())
            {
                note.Meta.Width = (int)(note.Meta.Width * g.DpiX / 96f);
                note.Meta.Height = (int)(note.Meta.Height * g.DpiY / 96f);
                note.Meta.Dpi = (int)Math.Round(g.DpiX);
            }
            note.Meta.X = area.X + (area.Width - note.Meta.Width) / 2 + step;
            note.Meta.Y = area.Y + area.Height / 4 + step;
            note.Meta.Color = forms.Count % Palette.ColorNames.Length;
            note.Meta.FontSize = settings.FontSize;
            var form = Open(note);
            form.BringUp();
            form.Save();
        }

        public bool Save(Note note)
        {
            try { session.Save(store, note); saveErrorShown = false; return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SaveFailed(e); return false; }
        }

        void SaveFailed(Exception e)
        {
            // 저장이 계속 실패해도 알림은 한 번만
            if (saveErrorShown) return;
            saveErrorShown = true;
            Balloon("저장하지 못했습니다: " + e.Message);
        }

        public void Delete(NoteForm form)
        {
            try { store.MoveToTrash(form.Note); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SaveFailed(e); return; }
            forms.Remove(form);
            form.Discard();
        }

        void ShowAll()
        {
            if (forms.Count == 0) { NewNote(); return; }
            foreach (var f in forms) f.BringUp();
        }

        void HideAll()
        {
            foreach (var f in forms.ToArray()) f.HideNote();
        }

        void OpenList()
        {
            if (list == null || list.IsDisposed) list = new ListForm(() => forms, () => session.Reveal, settings.HideFromCapture) { Icon = AppIcon };
            list.Show();
            list.Activate();
        }

        void OpenFonts()
        {
            var open = Application.OpenForms.OfType<FontForm>().FirstOrDefault();
            if (open != null) { open.Activate(); return; }
            using (var dialog = new FontForm(settings.FontFamily, settings.FontSize) { Icon = AppIcon })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                settings.FontFamily = dialog.Family;
                settings.FontSize = dialog.PointSize;
                SaveSettings();
                foreach (var f in forms) f.ApplyLook();
            }
        }

        void SetTheme(bool dark)
        {
            if (Theme.Dark == dark) return;
            Theme.Dark = dark;
            settings.Theme = dark ? Settings.DarkTheme : Settings.LightTheme;
            SaveSettings();
            list?.Close();
            foreach (var f in forms) f.ApplyLook();
        }

        void SaveSettings()
        {
            try { store.SaveSettings(settings); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SaveFailed(e); }
        }

        bool RegisterHotkey(string text)
        {
            HotkeyCombo combo;
            return HotkeyCombo.TryParse(text, out combo) && hotkey.Register(combo);
        }

        void OpenSettings()
        {
            var open = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
            if (open != null) { open.Activate(); return; }
            hotkey.Unregister();
            using (var dialog = new SettingsForm(settings.Hotkey, StartupShortcut.Exists(), LockState, OpenLock) { Icon = AppIcon })
            {
                var wasAtStartup = dialog.RunAtStartup;
                var ok = dialog.ShowDialog() == DialogResult.OK;
                if (ok)
                {
                    settings.Hotkey = dialog.Hotkey;
                    SaveSettings();
                    // 값을 바꿨을 때만 손댄다(다른 폴더의 쪽핀이 만든 바로가기를 덮지 않게)
                    try { if (dialog.RunAtStartup != wasAtStartup) StartupShortcut.Set(dialog.RunAtStartup); }
                    catch (Exception e) { MessageBox.Show("시작 시 실행 설정을 바꾸지 못했습니다.\n\n" + e.Message, "쪽핀"); }
                }
                if (!RegisterHotkey(settings.Hotkey))
                    Balloon("단축키 " + settings.Hotkey + " 를 쓸 수 없습니다. 다른 조합을 골라 주세요.");
            }
        }

        void Balloon(string text) => tray.ShowBalloonTip(5000, "쪽핀", text, ToolTipIcon.Warning);

        /// <summary>모두 저장한다. 하나라도 실패하면 false.</summary>
        bool SaveAll()
        {
            var ok = true;
            foreach (var f in forms.ToArray()) ok &= f.Save();
            return ok;
        }

        void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (!ui.IsDisposed) ui.Invoke((Action)(() => SaveAll()));
        }

        void Quit()
        {
            if (!SaveAll() && MessageBox.Show("저장하지 못한 메모가 있습니다. 지금 끝내면 그 내용이 사라집니다.\n그래도 종료할까요?",
                    "쪽핀", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.SessionEnding -= OnSessionEnding;
                StopLock();
                showWait?.Unregister(null);
                hotkey.Dispose();
                tray.Visible = false;
                tray.Dispose();
                foreach (var f in forms.ToArray()) f.Discard();
                ui.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
