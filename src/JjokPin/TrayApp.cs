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
        readonly HotkeyWindow hotkeys;
        readonly Control ui = new Control();
        readonly RegisteredWaitHandle showWait;
        bool saveErrorShown;
        string saveError; // 마지막으로 저장하지 못한 이유

        public Icon AppIcon { get; }
        public string FontFamily => settings.FontFamily;
        /// <summary>새 메모의 글자 크기. 메모 위쪽 바에 100% 로 보인다.</summary>
        public float NormalFont => settings.FontSize;
        ListForm list;
        readonly ToolStripMenuItem unlockApp, quit, pinAll;
        readonly ToolStripLabel status = Menus.Heading("쪽핀");
        readonly ToolStripMenuItem[] keyed; // Settings.HotkeyNames 와 같은 순서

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
            var dark = Menus.Item("어두운 테마", (s, e) => { if (Settling != null) OpenSettings(SettingsTab.Look); else SetTheme(!Theme.Dark); });
            unlockApp = Menus.Item("쪽핀 풀기…", (s, e) => UnlockApp());
            quit = Menus.Item("종료", (s, e) => Quit());
            status.Tag = new StatusDot();
            keyed = new[]
            {
                Menus.Item("새 메모", (s, e) => NewNote()),
                Menus.Item("모두 보이기", (s, e) => ShowAll()),
                Menus.Item("모두 숨기기", (s, e) => HideAll()),
                pinAll = Menus.Item("모두 위에 고정", (s, e) => PinAll()),
                Menus.Item("노트 목록…", (s, e) => OpenList()),
                Menus.Item("쪽핀 잠그기", (s, e) => LockAppByHand()),
            };
            foreach (var item in keyed) item.Tag = new MenuValue();
            var options = Menus.Item("설정…", (s, e) => OpenSettings(SettingsTab.General));
            menu.Items.AddRange(new ToolStripItem[] { status, new ToolStripSeparator() });
            menu.Items.AddRange(keyed);
            menu.Items.AddRange(new ToolStripItem[]
            {
                new ToolStripSeparator(),
                options, dark,
                Menus.Item("데이터 폴더 열기", (s, e) => OpenFolder()),
                new ToolStripSeparator(),
                Menus.Item("업데이트 확인…", (s, e) => OpenSettings(SettingsTab.Update)),
                Menus.Item("쪽핀 정보", (s, e) => OpenSettings(SettingsTab.About)),
                new ToolStripSeparator(),
                unlockApp, quit,
            });
            Menus.Style(menu, Menus.S(276), Menus.S(27), images: true, new MenuLayout { Text = 42, Heading = 42, Image = 16, Mark = 250, Value = -20, Highlight = 6, Line = 12 });
            var signs = new Dictionary<ToolStripItem, MenuSign> { { keyed[0], MenuSign.New }, { keyed[4], MenuSign.List }, { keyed[5], MenuSign.Lock }, { unlockApp, MenuSign.Lock }, { options, MenuSign.Settings } };
            menu.Opening += (s, e) =>
            {
                dark.ShortcutKeyDisplayString = Theme.Dark ? "✓" : null;
                dark.AccessibleName = Theme.Dark ? "어두운 테마 (켜짐)" : "어두운 테마";
                foreach (var sign in signs) // 테마 색으로 다시 그린다
                {
                    var old = sign.Key.Image;
                    sign.Key.Image = Theme.Sign(sign.Value);
                    old?.Dispose();
                }
            };

            tray = new NotifyIcon { Icon = new Icon(AppIcon, SystemInformation.SmallIconSize), Text = "쪽핀", ContextMenuStrip = menu, Visible = true };
            tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowAll(); };

            hotkeys = new HotkeyWindow(NewNote, ShowAll, HideAll, PinAll, OpenList, LockAppByHand); // Settings.HotkeyNames 와 같은 순서
            RegisterHotkeys();

            if (AppLocked && !vault.HasPassword) FreeApp(); // 확인할 암호가 없다
            var rescued = vault.Mode == LockMode.All ? 0 : store.Rescue();
            var unread = new List<string>();
            foreach (var note in store.LoadAll(unread)) Open(note);
            if (rescued > 0) Say("지난번에 저장하다 멈춘 글 " + rescued + "개를 메모로 되살렸습니다. 원래 메모는 그대로 있습니다.");
            if (unread.Count > 0)
            {
                var text = "다른 프로그램이 쓰고 있는 등의 까닭으로 메모 " + unread.Count + "개를 읽지 못했습니다. 파일은 그대로 있습니다. 그 프로그램을 닫고 쪽핀을 다시 켜면 보입니다.\n\n" + Short(unread);
                if (AppLocked) held.Add(text); else Notice("읽지 못한 메모가 있습니다", text);
            }
            else if (forms.Count == 0 && vault.Mode != LockMode.All && !AppLocked) NewNote();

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
            RefreshStatus();
            if (!note.Meta.Hidden) form.Show();
            return form;
        }

        public void NewNote()
        {
            if (Gate()) return;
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
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { saveError = e.Message; SaveFailed(e); return false; }
        }

        void SaveFailed(Exception e)
        {
            // 저장이 계속 실패해도 알림은 한 번만
            if (saveErrorShown) return;
            saveErrorShown = true;
            Balloon("저장하지 못했습니다: " + e.Message);
        }

        public void Delete(NoteForm form, Form by)
        {
            try { store.MoveToTrash(form.Note); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(by, "삭제하지 못했습니다. 메모는 그대로 있습니다.\n\n" + e.Message); return; }
            forms.Remove(form);
            RefreshStatus();
            form.Discard();
        }

        void ShowAll()
        {
            if (Gate()) return;
            if (forms.Count == 0) { NewNote(); return; }
            foreach (var f in forms) f.BringUp();
        }

        void HideAll()
        {
            if (Gate()) return;
            foreach (var f in forms.ToArray()) f.HideNote();
        }

        bool AllPinned => forms.Count > 0 && forms.All(f => f.Note.Meta.TopMost);

        /// <summary>모두 위에 고정한다. 이미 모두 고정돼 있으면 모두 푼다. 숨긴 메모는 숨긴 채, 잠긴 메모는 잠긴 채 둔다.</summary>
        void PinAll()
        {
            if (Gate()) return;
            var on = !AllPinned;
            var used = on ? IntPtr.Zero : Desktop.OtherInUse();
            var order = Desktop.FrontToBack(Application.OpenForms.Cast<Form>().Where(f => !(f is NoteForm)).Concat(forms));
            foreach (var f in forms) f.SetTopMost(on, true);
            // 고정을 바꾼 창은 맨 앞으로 나오므로 겹친 순서를 되돌린다. 설정이나 암호 창이 떠 있으면 메모를 누를 수 없으니 그 창이 앞이다
            // 노트 목록은 고정한 메모보다 늘 뒤에 있으므로 건드리지 않는다(다른 프로그램 앞으로 나오지 않게)
            // 다른 프로그램을 쓰다가 단축키로 풀었으면 메모는 그 창 뒤로 간다. 앞에 두면 이미 쓰고 있는 창은 눌러도 앞으로 나오지 않아 고정이 안 풀린 것처럼 보인다
            Desktop.Stack(order.Where(f => Desktop.OnTop(f) == on && !(f is ListForm)).OrderBy(f => on && f is NoteForm), used);
            RefreshStatus();
        }

        void OpenList()
        {
            if (Gate()) return;
            if (list == null || list.IsDisposed) list = new ListForm(this, () => forms, () => session.Reveal, settings.HideFromCapture) { Icon = AppIcon };
            list.Show();
            list.Activate();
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

        string settingsError; // 설정을 저장하지 못한 이유. 저장했으면 null

        void SaveSettings()
        {
            try { store.SaveSettings(settings); settingsError = null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                settingsError = e.Message;
                if (Settling == null) SaveFailed(e); // 설정 창에서는 Apply 가 알린다
            }
        }

        /// <summary>정해 둔 단축키를 모두 등록한다. 쓸 수 없는 것은 한 번에 알린다.</summary>
        void RegisterHotkeys()
        {
            hotkeys.Unregister();
            var keys = settings.Hotkeys;
            HotkeyCombo combo;
            var bad = keys.Where((k, i) => k.Length > 0 && !(HotkeyCombo.TryParse(k, out combo) && hotkeys.Register(i, combo))).ToList();
            if (bad.Count > 0) Balloon("단축키 " + string.Join(", ", bad) + " 를 쓸 수 없습니다. 다른 프로그램이 쓰고 있을 수 있습니다. 설정에서 바꿔 주세요.");
        }

        void OpenFolder() => System.Diagnostics.Process.Start(store.Root);

        void OpenSettings(SettingsTab tab)
        {
            if (Gate()) return;
            if (Settling != null) { Settling.Go(tab); Settling.Activate(); return; }
            hotkeys.Unregister(); // 단축키 칸에서 지금 쓰는 조합도 누를 수 있게
            try
            {
                startsWithWindows = StartupShortcut.Exists();
                using (var dialog = new SettingsForm(tab, hotkeys.Free, Apply,
                           new GeneralPage(startsWithWindows, store.Root, OpenFolder),
                           new LookPage(settings.FontFamily, settings.FontSize, Theme.Dark),
                           new HotkeysPage(settings.Hotkeys),
                           new LockPage(vault.Mode, settings.AutoLockMinutes, settings.HideFromCapture, settings.AutoLockApp, () => ChangePassword(Settling)),
                           new UpdatePage(), new AboutPage(AppIcon)) { Icon = AppIcon })
                    dialog.ShowDialog();
            }
            finally { RegisterHotkeys(); RefreshTrayMenu(); }
        }

        bool startsWithWindows;

        /// <summary>설정 창에서 확인을 눌렀을 때. 잠금 방식을 바꾸지 못했으면 아무것도 바꾸지 않고 창을 그대로 둔다. 저장하지 못했을 때도 창을 닫지 않는다.</summary>
        bool Apply(SettingsForm dialog)
        {
            if (!ApplyLock(dialog)) return false; // 암호를 묻다 그만둘 수 있으므로 먼저
            // 값을 바꿨을 때만 손댄다(다른 폴더의 쪽핀이 만든 바로가기를 덮지 않게)
            if (dialog.General.RunAtStartup != startsWithWindows)
                try { StartupShortcut.Set(dialog.General.RunAtStartup); startsWithWindows = dialog.General.RunAtStartup; }
                catch (Exception e) { MessageBox.Show(dialog, "시작 시 실행 설정을 바꾸지 못했습니다.\n\n" + e.Message, "쪽핀"); }
            settings.Hotkeys = dialog.Hotkeys.Hotkeys;
            var look = dialog.Look;
            var newLook = look.Family != settings.FontFamily || look.PointSize != settings.FontSize;
            settings.FontFamily = look.Family;
            settings.FontSize = look.PointSize;
            SaveSettings();
            if (newLook) foreach (var f in forms) f.ApplyLook();
            SetTheme(look.Dark);
            if (settingsError == null) return true;
            Tell(dialog, "설정을 저장하지 못했습니다. 바꾼 것은 지금은 적용되지만, 쪽핀을 다시 켜면 예전 설정으로 돌아갑니다. 저장할 수 있게 한 뒤 확인을 다시 눌러 주세요.\n\n" + settingsError);
            return false;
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
            if (!SaveAll() && Desktop.Message(null, "저장하지 못한 메모가 있습니다. 지금 끝내면 그 내용이 사라집니다.\n그래도 종료할까요?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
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
                hotkeys.Dispose();
                tray.Visible = false;
                tray.Dispose();
                foreach (var f in forms.ToArray()) f.Discard();
                ui.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
