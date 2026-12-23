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
    sealed partial class TrayApp
    {
        const string Wrong = "암호가 맞지 않습니다.";
        const string Forget = "암호를 잊으면 메모를 되찾을 수 없다는 것을 알고 있어요.";
        const string Broken = "파일이 깨져 열 수 없습니다. 백업한 파일이 있으면 되돌려 주세요. 이 파일은 지우지 않고 그대로 둡니다.";

        readonly Vault vault;
        /// <summary>전체 잠금을 푼 동안에만 있다. 고른 메모 방식에서는 마스터 키를 들고 있지 않는다.</summary>
        Keyring ring;
        readonly Timer autoLock = new Timer { Interval = 5000 };

        public Vault Vault => vault;
        public bool HideLocked => settings.HideFromCapture;
        List<Note> Notes => forms.Select(f => f.Note).ToList();

        void RefreshTrayMenu()
        {
            lockNow.Available = vault.HasPassword;
            Menus.Refit(tray.ContextMenuStrip);
        }

        void StartLock()
        {
            RefreshTrayMenu();
            autoLock.Tick += (s, e) => LockIdle();
            autoLock.Start();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerMode;
            if (vault.KeyFileLost)
                Balloon("잠금 정보 파일(lock.key)이 없거나 깨졌습니다. 암호를 한 번 넣으면 다시 만듭니다. 그 뒤 설정에서 잠금 방식을 확인해 주세요.");
            // 메시지 처리가 시작된 뒤에 묻는다
            if (vault.Mode == LockMode.All) ui.BeginInvoke((Action)(() => { if (UnlockAll() && forms.Count == 0) NewNote(); }));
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
                if (!ui.IsDisposed) ui.Invoke((Action)LockNow);
        }

        void OnPowerMode(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend && !ui.IsDisposed) ui.Invoke((Action)LockNow);
        }

        /// <summary>푼 메모를 모두 다시 잠근다. 저장하지 못한 메모는 글을 잃지 않게 풀어 둔 채 다음에 다시 잠근다.</summary>
        public void LockNow()
        {
            SecretClipboard.Clear();
            foreach (var f in forms.ToArray()) f.SealNote();
            ring = null;
            RefreshList();
        }

        // 고른 메모: 그 메모를 쓰지 않은 시간으로 하나씩. 전체: 컴퓨터를 쓰지 않은 시간으로 한꺼번에
        void LockIdle()
        {
            var limit = TimeSpan.FromMinutes(settings.AutoLockMinutes);
            if (vault.Mode == LockMode.All)
            {
                if ((ring != null || forms.Any(f => f.Note.Encrypted && !f.Note.Sealed)) && Desktop.Idle() >= limit) LockNow();
                return;
            }
            foreach (var f in forms.ToArray())
                if (f.Note.Encrypted && !f.Note.Sealed && f.Idle >= limit) f.SealNote();
        }

        void RefreshList() { if (list != null && !list.IsDisposed && list.Visible) list.Reload(); }

        // ── 암호 묻기 ──

        static bool Prompting(out PromptForm open)
        {
            open = Application.OpenForms.OfType<PromptForm>().FirstOrDefault();
            open?.Activate();
            return open != null;
        }

        bool Prompt(string title, string message, string[] fields, string check, string ok, Func<string[], string> submit)
        {
            PromptForm open;
            if (Prompting(out open)) return false;
            using (var dialog = new PromptForm(title, message, fields, true, check, ok, submit) { Icon = AppIcon })
                return dialog.ShowDialog() == DialogResult.OK;
        }

        Keyring AskPassword(string title, string message)
        {
            Keyring keys = null;
            return Prompt(title, message, new[] { "마스터 암호" }, null, "확인", v => (keys = vault.Unlock(v[0], Notes)) == null ? Wrong : null) ? keys : null;
        }

        static string CheckNew(string first, string second) => Vault.Weakness(first) ?? (first == second ? null : "두 암호가 서로 다릅니다.");

        Keyring CreatePassword()
        {
            Keyring keys = null;
            var ok = Prompt("마스터 암호 정하기",
                "잠긴 메모를 모두 이 암호 하나로 엽니다.\n8자 이상, 숫자만으로는 정할 수 없습니다.\n이미 적어 둔 비밀번호는 예전 파일이 어딘가 남아 있을 수 있으니,\n잠근 뒤에 새 비밀번호로 바꾸는 것이 안전합니다.",
                new[] { "새 암호", "새 암호 다시" }, Forget, "정하기", v =>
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
                        if (ring != null) ring = keys;
                        return "끝내지 못했습니다. 다음에 암호를 넣으면 이어서 합니다. " + e.Message;
                    }
                    return null;
                });
            if (!ok) return;
            if (ring != null) ring = fresh;
            Tell(owner, "암호를 바꿨습니다." + (skipped.Count == 0 ? "" : "\n\n다른 암호로 잠겼거나 깨진 파일은 그대로 두었습니다.\n" + Short(skipped)));
        }

        // ── 풀기와 잠그기 ──

        /// <summary>전체 잠금을 푼다. 멈췄던 일이 있으면 마저 한다. 취소하면 false.</summary>
        bool UnlockAll()
        {
            if (ring != null) return true;
            var keys = AskPassword("쪽핀 잠금 풀기", "모든 메모의 잠금을 풉니다.");
            if (keys == null) return false;
            ring = keys;
            Finish(keys);
            var stuck = 0;
            foreach (var f in forms.ToArray())
            {
                if (Open(f, keys, null) != OpenResult.Ok) stuck++;
                f.ShowContent();
            }
            RefreshList();
            if (stuck > 0) Tell(null, "열지 못한 메모가 " + stuck + "개 있습니다. 깨졌거나 다른 암호로 잠긴 파일입니다. 그 메모를 누르면 암호를 따로 넣을 수 있습니다.");
            return true;
        }

        OpenResult Open(NoteForm form, Keyring keys, string password)
        {
            try { return vault.Open(form.Note, keys, password); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return OpenResult.Damaged; }
        }

        void Finish(Keyring keys)
        {
            var notes = Notes;
            var had = notes.Count;
            var failed = vault.Finish(keys, notes);
            foreach (var added in notes.Skip(had)) Open(added);
            foreach (var f in forms) f.ShowContent();
            Report(failed);
        }

        /// <summary>잠긴 메모를 눌렀을 때.</summary>
        public void UnlockNote(NoteForm form)
        {
            if (vault.Mode == LockMode.All && ring == null) { UnlockAll(); return; }
            var name = form.Note.Meta.Alias;
            Keyring keys = null;
            var ok = Prompt("메모 잠금 풀기", name == null ? "이 메모를 엽니다." : "‘" + name + "’ 메모를 엽니다.", new[] { "마스터 암호" }, null, "풀기", v =>
            {
                keys = vault.Unlock(v[0], Notes);
                var result = Open(form, keys, v[0]);
                return result == OpenResult.Ok ? null : result == OpenResult.Damaged ? Broken : Wrong;
            });
            if (!ok) return;
            if (keys != null) Finish(keys);
            form.ShowContent();
            form.BringUp();
            RefreshList();
        }

        /// <summary>‘이 메모 잠그기’. 암호가 없으면 먼저 정한다.</summary>
        public void LockNote(NoteForm form)
        {
            var keys = vault.HasPassword ? AskPassword("이 메모 잠그기", "마스터 암호를 넣으면 이 메모를 암호화합니다.") : CreatePassword();
            RefreshTrayMenu();
            if (keys == null || !form.Save()) return;
            try { vault.Lock(form.Note, keys); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(form, "잠그지 못했습니다. 메모는 그대로 있습니다.\n\n" + e.Message); return; }
            form.SealNote();
            form.ShowContent();
            RefreshList();
        }

        public void UnprotectNote(NoteForm form)
        {
            if (!Sure(form, "이 메모의 잠금을 없앨까요?\n암호 없이 누구나 읽을 수 있는 보통 텍스트 파일로 바뀝니다.")) return;
            if (form.Note.Sealed) { Tell(form, "그사이 자동으로 잠겼습니다. 다시 풀고 해 주세요."); return; }
            if (!form.Save()) return;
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

        // ── 방식 바꾸기 ──

        string LockState => new[] { "사용 안 함", "고른 메모만", "전체" }[(int)vault.Mode];

        string OpenLock(Form owner)
        {
            using (var dialog = new LockForm(vault.Mode, settings.AutoLockMinutes, settings.HideFromCapture, ChangePassword) { Icon = AppIcon, ShowInTaskbar = false })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return LockState;
                settings.AutoLockMinutes = dialog.Minutes;
                settings.HideFromCapture = dialog.HideFromCapture;
                SaveSettings();
                if (dialog.Mode != vault.Mode)
                    try { SetMode(owner, dialog.Mode); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Tell(owner, "끝내지 못했습니다. 메모는 그대로 있습니다. 저장 폴더를 확인하고 다시 해 주세요.\n\n" + e.Message); }
                // 암호만 확인하고 그만뒀으면 그러느라 연 메모를 다시 잠근다
                if (vault.Mode == LockMode.All && ring == null) LockNow();
                RefreshTrayMenu();
                foreach (var f in forms) f.ShowContent();
                list?.Close(); // 방식에 따라 목록에 보이는 것이 달라지므로 새로 연다
            }
            return LockState;
        }

        void SetMode(Form owner, LockMode mode)
        {
            if (!SaveAll()) { Tell(owner, "저장하지 못한 메모가 있어 잠금 방식을 바꾸지 않았습니다."); return; }
            var keys = vault.HasPassword ? AskPassword("잠금 방식 바꾸기", "바꾸려면 마스터 암호를 넣어 주세요.") : CreatePassword();
            if (keys == null) return;
            if (mode == LockMode.Selected && vault.Mode == LockMode.Selected) return; // 방금 암호를 정했다. 잠글 메모는 메뉴에서 고른다
            Finish(keys);
            if (mode == LockMode.All)
            {
                var notes = Notes;
                var had = notes.Count;
                var failed = vault.LockEverything(keys, notes);
                foreach (var added in notes.Skip(had)) Open(added);
                ring = keys;
                foreach (var f in forms) Open(f, keys, null);
                Report(failed);
                return;
            }

            // 목록에서 무엇인지 알아볼 수 있게 먼저 연다
            foreach (var f in forms) Open(f, keys, null);
            var locked = forms.Where(f => f.Note.Encrypted).ToList();
            var free = new List<Note>();
            if (mode == LockMode.Off) free = locked.Select(f => f.Note).ToList();
            else if (locked.Count > 0)
                using (var dialog = new KeepForm(locked.Select(f => NoteList.Title(f.Note, true))) { Icon = AppIcon })
                {
                    if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                    free = locked.Where((f, i) => !dialog.Keeps(i)).Select(f => f.Note).ToList();
                }
            if (free.Count > 0 && !Sure(owner, "메모 " + free.Count + "개가 암호 없이 누구나 읽을 수 있는 보통 텍스트 파일로 바뀝니다.\n계속할까요?")) return;
            Report(mode == LockMode.Off ? vault.TurnOff(keys, free) : vault.LockSelected(keys, free));
            ring = null;
            foreach (var f in forms) f.SealNote();
        }

        // ── 알림 ──

        static string Short(List<string> lines) => string.Join("\n", lines.Take(5)) + (lines.Count > 5 ? "\n… 외 " + (lines.Count - 5) + "개" : "");

        static void Report(List<string> failed)
        {
            if (failed.Count > 0) Tell(null, "바꾸지 못한 메모가 " + failed.Count + "개 있습니다. 파일은 지우지 않고 그대로 두었습니다.\n\n" + Short(failed));
        }

        static void Tell(Form owner, string text) => MessageBox.Show(owner, text, "쪽핀", MessageBoxButtons.OK, MessageBoxIcon.Information);

        static bool Sure(Form owner, string text) =>
            MessageBox.Show(owner, text, "쪽핀", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
