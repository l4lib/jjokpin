using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using JjokPin.Core;
using Microsoft.Win32;

namespace JjokPin
{
    /// <summary>메모 잠금에서 창과 파일을 잇는 부분: 암호 묻기, 자동 잠금, 방식 바꾸기.</summary>
    sealed partial class TrayApp : ILockView
    {
        const string Wrong = "암호가 맞지 않습니다.";
        const string Forget = "암호를 잊으면 메모를 되찾을 수 없다는 것을 알고 있어요.";
        const string Broken = "파일이 깨져 열 수 없습니다. 백업한 파일이 있으면 되돌려 주세요. 이 파일은 지우지 않고 그대로 둡니다.";

        const string Unread = "파일을 읽지 못했습니다. 다른 프로그램이 쓰고 있을 수 있으니 잠시 뒤에 다시 해 주세요.";

        readonly Vault vault;
        readonly LockSession session;
        readonly Timer autoLock = new Timer { Interval = 5000 };

        public Vault Vault => vault;
        public bool Shut(Note note) => session.Shut(note);
        public Reveal Reveal => session.Reveal;
        public bool HideLocked => settings.HideFromCapture;
        public List<Note> Notes => forms.Select(f => f.Note).ToList();

        void RefreshTrayMenu()
        {
            foreach (ToolStripItem item in tray.ContextMenuStrip.Items) item.Available = item == status || item == quit || item == unlockApp == AppLocked;
            var keys = settings.Hotkeys;
            for (var i = 0; i < keyed.Length; i++)
            {
                ((MenuValue)keyed[i].Tag).Text = keys[i];
                Name(keyed[i]);
            }
            RefreshStatus();
        }

        static void Name(ToolStripMenuItem item)
        {
            var key = item.Tag.ToString();
            item.AccessibleName = item.Text + (key.Length > 0 ? ", " + key : "");
        }

        /// <summary>메모 수나 잠금, 고정이 바뀌었을 때: 트레이 아이콘에 올린 글과 메뉴 맨 윗줄, 모두 고정하는 줄.</summary>
        public void RefreshStatus()
        {
            pinAll.Text = AllPinned ? "모두 고정 해제" : "모두 위에 고정";
            pinAll.Enabled = forms.Count > 0;
            Name(pinAll);
            tray.Text = status.Text = Release.Status(UpdateCheck.Current, forms.Count, forms.Count(f => f.Note.Meta.Hidden), AppLocked);
            ((StatusDot)status.Tag).Locked = AppLocked;
            Menus.Refit(tray.ContextMenuStrip);
        }

        void StartLock()
        {
            RefreshTrayMenu();
            Desktop.HideFailed = () => Balloon("이 윈도우에서는 메모를 화면 캡처에서 가릴 수 없습니다. 푼 메모가 캡처와 화면 공유에 그대로 보입니다. Windows 10 버전 2004 이상에서 됩니다.");
            autoLock.Tick += (s, e) => LockIdle();
            autoLock.Start();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerMode;
            if (vault.KeyFileLost)
                Balloon(vault.LostNotice);
            // 메시지 처리가 시작된 뒤에 묻는다
            if (AppLocked) ui.BeginInvoke((Action)UnlockApp);
            else if (vault.Mode == LockMode.All) ui.BeginInvoke((Action)(() => { if (session.UnlockAll() && forms.Count == 0) NewNote(); }));
        }

        void StopLock()
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerMode;
            autoLock.Dispose();
            SecretClipboard.Clear();
        }

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect)
                if (!ui.IsDisposed) ui.Invoke((Action)LockAway);
        }

        void OnPowerMode(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend && !ui.IsDisposed) ui.Invoke((Action)LockAway);
        }

        /// <summary>푼 메모를 모두 다시 잠근다.</summary>
        public void LockNow()
        {
            SecretClipboard.Clear();
            session.LockNow();
            foreach (var f in forms) f.UpdateTitle();
            RefreshList();
            CloseTitle();
            // 메모 제목이 보이는 창도 닫는다(취소한 것이 된다)
            Application.OpenForms.OfType<KeepForm>().FirstOrDefault()?.Close();
        }

        // 글이 보이는 잠금 메모와, 전체 잠금을 푼 동안의 모든 메모
        bool Unlocked(NoteForm f) => f.Note.Encrypted && !f.Note.Sealed || vault.Mode == LockMode.All && !session.Shut(f.Note);

        /// <summary>메뉴에서 ‘이 메모 다시 잠그기’를 눌렀을 때. 전체 잠금에서는 모두 잠근다. 저장하지 못해 못 잠그면 까닭을 알린다.</summary>
        public void Relock(NoteForm form)
        {
            var all = vault.Mode == LockMode.All;
            var told = saveErrorShown;
            saveErrorShown = true; // 저장하지 못한 까닭은 아래에서 함께 알린다
            if (all) LockNow();
            else { form.SealNote(); RefreshList(); }
            var left = forms.Count(f => (all || f == form) && Unlocked(f));
            if (left == 0) { saveErrorShown = told; CloseNotice(); }
            else Notice("잠그지 못했습니다", "저장하지 못한 메모 " + left + "개는 글을 잃지 않게 열어 두었습니다. 저장할 수 있게 되면 다시 잠가 주세요.\n\n까닭: " + saveError);
        }

        NoticeForm notice;

        void CloseNotice() { if (notice != null && !notice.IsDisposed) notice.Close(); }

        /// <summary>누른 일의 결과를 알린다. 여러 번 눌러도 창은 하나다.</summary>
        void Notice(string title, string text)
        {
            if (AppLocked) return;
            CloseNotice();
            notice = new NoticeForm(title, text) { Icon = AppIcon };
            notice.Show();
        }

        // 고른 메모: 그 메모를 쓰지 않은 시간으로 하나씩. 전체: 컴퓨터를 쓰지 않은 시간으로 한꺼번에
        void LockIdle()
        {
            var limit = TimeSpan.FromMinutes(settings.AutoLockMinutes);
            if (settings.AutoLockApp && Desktop.Idle() >= limit) LockApp();
            if (vault.Mode == LockMode.All)
            {
                if ((session.Ring != null || forms.Any(f => !session.Shut(f.Note))) && Desktop.Idle() >= limit) LockNow();
                return;
            }
            foreach (var f in forms.ToArray())
                if (f.Note.Encrypted && !f.Note.Sealed && f.Idle >= limit) f.SealNote();
            CloseTitle();
        }

        void RefreshList() { if (list != null && !list.IsDisposed && list.Visible) list.Reload(); }

        // ── 암호 묻기 ──

        /// <summary>묻는 창을 새로 띄울 수 없다: 이미 떠 있거나 쪽핀이 잠겼다.</summary>
        bool Prompting(out PromptForm open)
        {
            open = Application.OpenForms.OfType<PromptForm>().FirstOrDefault();
            open?.Activate();
            return open != null || AppLocked;
        }

        bool Prompt(string title, string message, string[] fields, string check, string ok, Func<string[], string> submit)
        {
            PromptForm open;
            if (Prompting(out open)) return false;
            using (var dialog = new PromptForm(title, message, fields, true, check, ok, submit) { Icon = AppIcon })
                return dialog.ShowDialog() == DialogResult.OK;
        }

        public Keyring AskPassword(string title, string message)
        {
            Keyring keys = null;
            var at = 0;
            var ok = Prompt(title, message, new[] { "마스터 암호" }, null, "확인", v => { keys = vault.Unlock(v[0], Notes); at = session.Locks; return keys == null ? Wrong : null; });
            return ok && at == session.Locks ? keys : null; // 확인하는 동안(1초쯤) 윈도우가 잠겼으면 취소한 것으로 본다
        }

        static string CheckNew(string first, string second) => Vault.Refuse(first) ?? (first == second ? null : "두 암호가 서로 다릅니다.");

        public Keyring CreatePassword() => CreatePassword("잠긴 메모를 모두 이 암호 하나로 엽니다.\n이미 적어 둔 비밀번호는 예전 파일이 어딘가 남아 있을 수 있으니,\n잠근 뒤에 새 비밀번호로 바꾸는 것이 안전합니다.", Forget);

        Keyring CreatePassword(string message, string agree)
        {
            Keyring keys = null;
            var ok = Prompt("마스터 암호 정하기", message, new[] { "새 암호", "새 암호 다시" }, agree, "정하기", v =>
                {
                    var reason = CheckNew(v[0], v[1]);
                    if (reason == null) keys = vault.Create(v[0], LockMode.Selected);
                    return reason;
                });
            return ok ? keys : null;
        }

        void ChangePassword(Form owner)
        {
            if (!SaveAll()) { Tell(owner, "저장하지 못한 메모가 있어 암호를 바꾸지 않았습니다."); return; }
            List<string> skipped = null;
            Keyring fresh = null;
            var ok = Prompt("암호 바꾸기", "잠긴 메모를 모두 새 암호로 다시 잠급니다.",
                new[] { "지금 암호", "새 암호", "새 암호 다시" }, Forget, "바꾸기", v =>
                {
                    var reason = CheckNew(v[1], v[2]);
                    if (reason != null) return reason;
                    var keys = vault.Unlock(v[0], Notes);
                    if (keys == null) return "지금 " + Wrong;
                    SaveAll();
                    try { fresh = vault.ChangePassword(keys, v[1], Notes, out skipped); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        if (session.Ring != null) session.Ring = keys;
                        return "끝내지 못했습니다. 다음에 암호를 넣으면 이어서 합니다. " + e.Message;
                    }
                    return null;
                });
            if (!ok) return;
            if (session.Ring != null) session.Ring = fresh;
            Tell(owner, "암호를 바꿨습니다." + (skipped.Count == 0 ? "" : "\n\n다른 암호로 잠겼거나 깨진 파일은 그대로 두었습니다.\n" + Short(skipped)));
        }

        // ── 풀기와 잠그기 ──

        void ILockView.Added(Note note) => Open(note);

        void ILockView.Seal(Note note) => forms.FirstOrDefault(f => f.Note == note)?.SealNote();

        /// <summary>잠긴 메모를 눌렀을 때.</summary>
        /// <param name="stay">목록에서 풀 때: 메모 창을 앞으로 꺼내지 않는다.</param>
        public void UnlockNote(NoteForm form, bool stay = false)
        {
            if (vault.Mode == LockMode.All && session.Ring == null) { session.UnlockAll(); return; }
            var name = form.Note.Meta.Alias;
            Keyring keys = null;
            var ok = Prompt("메모 잠금 풀기", name == null ? "이 메모를 엽니다." : "‘" + name + "’ 메모를 엽니다.", new[] { "마스터 암호" }, null, "풀기", v =>
            {
                keys = vault.Unlock(v[0], Notes);
                var result = session.Open(form.Note, keys, v[0]);
                return result == OpenResult.Ok ? null : result == OpenResult.Damaged ? Broken : result == OpenResult.Unreadable ? Unread : Wrong;
            });
            if (!ok) return;
            if (session.Ring != null && keys != null) session.Ring = keys; // 멈췄던 암호 바꾸기를 이 암호로 마저 했을 수 있다
            var failed = keys == null ? new List<string>() : session.Finish(keys);
            form.ShowContent();
            if (!stay) form.BringUp();
            Report(failed, 0);
        }

        /// <summary>‘이 메모 잠그기’. 암호가 없으면 먼저 정한다.</summary>
        public void LockNote(NoteForm form, Form by)
        {
            var keys = vault.HasPassword ? AskPassword("이 메모 잠그기", "마스터 암호를 넣으면 이 메모를 암호화합니다.") : CreatePassword();
            RefreshTrayMenu();
            if (keys == null) return;
            if (!form.Save()) { Tell(by, "저장하지 못해 잠그지 않았습니다. 메모는 그대로 있습니다.\n\n" + saveError); return; }
            try { vault.Lock(form.Note, keys); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(by, "잠그지 못했습니다. 메모는 그대로 있습니다.\n\n" + e.Message); return; }
            form.ShowContent(); // 다른 편집기로 고친 글이면 창의 글과 다르다
            form.SealNote();
            Report(session.Finish(keys), 0); // 저장하다 남은 임시 파일의 글도 잠근다
        }

        public void UnprotectNote(NoteForm form)
        {
            if (!Sure(form, "이 메모의 잠금을 없앨까요?\n암호 없이 누구나 읽을 수 있는 보통 텍스트 파일로 바뀝니다.")) return;
            if (form.Note.Sealed) { Tell(form, "그사이 자동으로 잠겼습니다. 다시 풀고 해 주세요."); return; }
            if (!form.Save()) { Tell(form, "저장하지 못해 잠금을 없애지 않았습니다. 메모는 그대로 있습니다.\n\n" + saveError); return; }
            try { vault.Unprotect(form.Note); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(form, "잠금을 없애지 못했습니다. 메모는 잠긴 채로 있습니다.\n\n" + e.Message); }
            form.ShowContent();
            RefreshList();
        }

        public void AskAlias(NoteForm form)
        {
            PromptForm open;
            if (Prompting(out open)) return;
            using (var dialog = new PromptForm("별명", "잠긴 메모를 구별하는 이름입니다. 비우면 ‘잠긴 메모’로 보입니다.\n별명은 암호화되지 않으니 비밀을 적지 마세요.", new[] { "별명" }, false, null, "확인", v => null) { Icon = AppIcon, Value = form.Note.Meta.Alias ?? "" })
                if (dialog.ShowDialog() == DialogResult.OK) { form.SetAlias(dialog.Value); RefreshList(); }
        }

        PromptForm titling; // 제목을 바꾸는 창과 그 메모
        Note titled;

        /// <summary>따로 제목을 정한다. 비우면 첫 줄이 제목이다.</summary>
        /// <param name="tell">잠긴 메모면 할 수 없는 까닭을 알린다.</param>
        public void AskTitle(NoteForm form, bool tell = false)
        {
            PromptForm open;
            if (Shut(form.Note) && tell) Notice("제목을 바꿀 수 없습니다", "잠긴 메모입니다. 잠금을 푼 뒤에 바꿀 수 있습니다." + (form.Note.Encrypted ? " 구별할 이름이 필요하면 별명을 쓰세요." : ""));
            if (Shut(form.Note) || Prompting(out open)) return;
            var hide = HideLocked && form.Note.Encrypted;
            using (var dialog = new PromptForm("제목 바꾸기", "비우면 메모의 첫 줄을 제목으로 씁니다." + (form.Note.Encrypted ? "\n제목도 글과 함께 암호화합니다." : ""),
                new[] { "제목" }, false, null, "확인", v => null, NoteMeta.MaxTitle) { Icon = AppIcon, Value = form.Note.Title ?? "" })
            {
                dialog.HandleCreated += (s, e) => Desktop.HideFromCapture(dialog, hide);
                Desktop.HideFromCapture(dialog, hide);
                titling = dialog;
                titled = form.Note;
                try { if (dialog.ShowDialog() == DialogResult.OK && !Shut(form.Note)) { form.SetTitle(dialog.Value); RefreshList(); } }
                finally { titling = null; titled = null; }
            }
        }

        /// <summary>잠긴 메모에 글이 들어왔을 때.</summary>
        public void Refused(NoteForm form) { if (!form.IsDisposed) Tell(form, "잠긴 메모에는 글을 쓸 수 없습니다. 방금 넣은 글은 저장하지 않았습니다.\n잠금을 푼 뒤에 다시 써 주세요."); }

        // 메모가 잠기면 제목이 보이는 창도 닫는다(취소한 것이 된다)
        void CloseTitle() { if (titling != null && Shut(titled)) titling.Close(); }

        // ── 방식 바꾸기 ──

        bool ApplyLock(SettingsForm dialog)
        {
            var page = dialog.Lock;
            var asked = page.Mode;
            if (asked == vault.Mode && page.Minutes == settings.AutoLockMinutes && page.HideFromCapture == settings.HideFromCapture && page.LockApp == settings.AutoLockApp) return true;
            var (minutes, hide) = (settings.AutoLockMinutes, settings.HideFromCapture);
            settings.AutoLockMinutes = page.Minutes;
            if (page.HideFromCapture && !hide) Desktop.CheckHide(dialog);
            settings.HideFromCapture = page.HideFromCapture; // 방식을 바꾸다 뜨는 창도 가린다
            if (asked != vault.Mode)
                try { SetMode(dialog, asked); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(dialog, "끝내지 못했습니다. 메모는 그대로 있습니다. 저장 폴더를 확인하고 다시 해 주세요.\n\n" + e.Message); }
            // 암호만 확인하고 그만뒀으면 그러느라 연 메모를 다시 잠근다
            if (vault.Mode == LockMode.All && session.Ring == null) LockNow();
            var done = vault.Mode == asked;
            if (done) settings.AutoLockApp = page.LockApp && vault.HasPassword; // 암호가 없으면 잠글 수 없다
            else (settings.AutoLockMinutes, settings.HideFromCapture) = (minutes, hide);
            SaveSettings();
            RefreshTrayMenu();
            foreach (var f in forms) f.ShowContent();
            list?.Close(); // 방식에 따라 목록에 보이는 것이 달라지므로 새로 연다
            if (done || AppLocked) return done;
            page.Mode = vault.Mode; // 그만뒀거나 못 바꿨다: 지금 방식을 다시 보인다
            dialog.Go(SettingsTab.Lock);
            return false;
        }

        void SetMode(Form owner, LockMode mode)
        {
            if (SaveAll()) session.SetMode(mode);
            else Tell(owner, "저장하지 못한 메모가 있어 잠금 방식을 바꾸지 않았습니다.");
        }

        bool ILockView.ConfirmPlain(int notes, int trash) => Sure(null, string.Join("\n", new[]
        {
            notes == 0 ? null : "메모 " + notes + "개가 암호 없이 누구나 읽을 수 있는 보통 텍스트 파일로 바뀝니다.",
            trash == 0 ? null : "휴지통의 잠긴 메모 " + trash + "개는 바뀌지 않고, 지금 암호로만 열립니다.",
            "계속할까요?",
        }.Where(line => line != null)));

        Func<int, bool> ILockView.ChooseKeep(List<string> titles)
        {
            if (AppLocked) return null;
            using (var dialog = new KeepForm(titles, settings.HideFromCapture) { Icon = AppIcon })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                var keep = titles.Select((t, i) => dialog.Keeps(i)).ToArray();
                return i => keep[i];
            }
        }

        void ILockView.LockedMeanwhile() => Tell(null, "그사이 메모가 다시 잠겨서 잠금 방식을 바꾸지 않았습니다. 다시 해 주세요.");

        // ── 알림 ──

        static string Short(List<string> lines) => string.Join("\n", lines.Take(5)) + (lines.Count > 5 ? "\n… 외 " + (lines.Count - 5) + "개" : "");

        bool toldOther;

        public void Report(List<string> failed, int stuck)
        {
            foreach (var f in forms) f.ShowContent();
            RefreshList();
            if (failed.Count > 0) Tell(null, "바꾸지 못한 메모가 " + failed.Count + "개 있습니다. 파일은 지우지 않고 그대로 두었습니다.\n\n" + Short(failed));
            if (vault.OtherPassword > 0 && !toldOther)
            {
                toldOther = true;
                Tell(null, "암호를 바꾸다 멈춘 기록(lock.next)이 깨져서, 잠긴 메모 " + vault.OtherPassword + "개(휴지통 포함)가 다른 암호로 잠긴 채 남아 있습니다.\n그 메모를 누르고 바꾸려던 새 암호나 그 전 암호를 넣으면 열립니다.");
            }
            else if (stuck > 0) Tell(null, "열지 못한 메모가 " + stuck + "개 있습니다. 깨졌거나, 다른 암호로 잠겼거나, 다른 프로그램이 쓰고 있는 파일입니다. 그 메모를 누르면 암호를 따로 넣을 수 있습니다.");
        }

        // 설정 창에서 시작한 일이면 알림이 그 뒤에 숨지 않게 한다
        static SettingsForm Settling => Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();

        void Tell(Form owner, string text)
        {
            if (AppLocked) held.Add(text); // 풀었을 때 알린다
            else Desktop.Message(owner ?? Settling, text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        bool Sure(Form owner, string text) => !AppLocked &&
            Desktop.Message(owner ?? Settling, text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
