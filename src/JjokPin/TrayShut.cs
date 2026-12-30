using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>쪽핀 잠금: 창을 모두 감추고, 마스터 암호를 넣을 때까지 아무것도 보이지 않는다. 화면만 가린다. 파일을 암호화하는 것은 메모 잠금이다.</summary>
    sealed partial class TrayApp
    {
        const string OnlyScreen = "쪽핀 잠금은 화면을 가리는 기능입니다.\n암호화하지 않은 메모 파일은 폴더에서 그대로 열립니다.\n파일까지 지키려면 잠금 설정에서 ‘전체 잠그기’를 쓰세요.";

        readonly List<string> held = new List<string>(); // 잠긴 동안 생긴, 풀었을 때 알릴 말
        PromptForm gate;
        bool telling; // 처음 알림이 떠 있다. 그동안 단축키를 또 눌러도 하나만 띄운다

        /// <summary>마지막으로 쓴 메모. 쪽핀을 풀면 이 메모가 앞에 온다.</summary>
        public NoteForm Front;
        List<Form> stack = new List<Form>(); // 잠그기 직전에 앞에 있던 메모부터. 하나씩 감추는 동안 윈도우가 다음 메모를 켜서 순서가 뒤집힌다

        public bool AppLocked => settings.AppLocked;

        /// <summary>잠겨 있으면 하려던 일 대신 암호를 묻는다.</summary>
        bool Gate()
        {
            if (!AppLocked) return false;
            UnlockApp();
            return true;
        }

        void Say(string text) { if (AppLocked) held.Add(text); else Balloon(text); }

        /// <summary>메뉴나 단축키로 잠글 때. 암호가 없으면 먼저 정하고, 처음에는 무엇을 막지 못하는지 알린다.</summary>
        void LockAppByHand()
        {
            if (telling || Gate()) return;
            if (!vault.HasPassword)
            {
                if (CreatePassword("쪽핀을 다시 열 때 쓸 암호입니다. 메모를 잠글 때도 이 암호를 씁니다.\n" + OnlyScreen, "암호를 잊으면 쪽핀을 풀 수 없다는 것을 알고 있어요.") == null) return;
            }
            else if (!settings.AppLockTold && vault.Mode != LockMode.All)
            {
                telling = true;
                try { if (Desktop.Message(Settling, OnlyScreen + "\n\n쪽핀을 잠글까요?", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return; }
                finally { telling = false; }
            }
            settings.AppLockTold = true;
            LockApp();
        }

        /// <summary>윈도우를 잠그거나 절전에 들어갈 때.</summary>
        void LockAway()
        {
            if (settings.AutoLockApp) LockApp();
            LockNow();
        }

        void LockApp()
        {
            if (AppLocked || !vault.HasPassword) return;
            settings.AppLocked = true;
            stack = Desktop.FrontToBack(forms);
            foreach (var f in forms) f.Cover();
            tray.ContextMenuStrip.Close();
            CloseWindows();
            var told = saveErrorShown;
            saveErrorShown = true; // 저장하지 못한 까닭은 아래에서 한 번만 알린다
            var saved = SaveAll();
            LockNow();
            if (saved) saveErrorShown = told;
            else Balloon("저장하지 못한 글이 있습니다. 글은 쪽핀이 들고 있으니 끄지 말고, 쪽핀을 풀어 확인해 주세요.");
            RefreshTrayMenu();
            try { store.SaveSettings(settings); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Balloon("쪽핀을 잠갔지만 설정 파일에 적지 못했습니다. 지금 끄면 다음에는 풀린 채 켜집니다."); }
        }

        // 묻던 창, 알림, 설정, 목록을 안쪽 것부터 취소로 닫는다
        static void CloseWindows()
        {
            Desktop.CloseMessages();
            foreach (var form in Application.OpenForms.Cast<Form>().Where(f => !(f is NoteForm)).Reverse().ToList())
            {
                Desktop.HideAtOnce(form);
                form.Close();
            }
        }

        // 암호를 확인할 수 없는데 잠가 두면 다시 열 방법이 없다
        void FreeApp()
        {
            settings.AppLocked = false;
            SaveSettings();
            Balloon(settings.Unread ? "설정 파일을 읽지 못해 처음 설정으로 시작했습니다. 메모는 그대로 있습니다." : "암호를 확인하는 파일(lock.key)이 없어 쪽핀 잠금을 풀었습니다.");
        }

        void UnlockApp()
        {
            if (!AppLocked) return;
            if (gate != null) { gate.Activate(); return; }
            Keyring keys = null;
            var at = 0;
            using (gate = new PromptForm("쪽핀 풀기", "쪽핀이 잠겨 있습니다.", new[] { "마스터 암호" }, true, null, "풀기", v => { keys = vault.Unlock(v[0], Notes); at = session.Locks; return keys == null ? Wrong : null; }) { Icon = AppIcon })
                try { if (gate.ShowDialog() != DialogResult.OK) return; }
                finally { gate = null; }
            if (at != session.Locks) return; // 확인하는 동안 윈도우가 잠겼다
            settings.AppLocked = false;
            SaveSettings();
            RefreshTrayMenu();
            if (vault.Mode == LockMode.All) session.UnlockAll(keys);
            var front = Front;
            var order = stack.Concat(forms).Distinct().ToList();
            foreach (var f in forms.ToArray()) f.Uncover();
            if (AppLocked) return; // 알림을 보는 사이에 다시 잠겼다
            order.RemoveAll(f => f.IsDisposed || !f.Visible);
            if (!order.Contains(front)) front = order.FirstOrDefault() as NoteForm; // 잠긴 채 켜졌거나 마지막 메모를 숨겨 두었다
            front?.Activate();
            // 감췄다 보인 메모는 다른 프로그램 뒤에 남는다. 뒤에 있던 것부터 하나씩 앞으로 꺼내 잠그기 전 순서로 쌓고, 마지막에 쓴 메모를 맨 앞에 둔다. 고정한 것은 고정한 것끼리 쌓인다
            foreach (var f in order.OrderBy(f => f != front).Reverse()) Desktop.Stack(new[] { f });
            if (forms.Count == 0) NewNote();
            saveErrorShown = true;
            var left = forms.Count(f => !f.Save());
            saveErrorShown = left > 0;
            if (left > 0) Notice("저장하지 못했습니다", "저장하지 못한 메모가 " + left + "개 있습니다. 글은 메모 창에 그대로 있습니다. 저장할 수 있게 되면 저절로 저장합니다.\n\n까닭: " + saveError);
            var lines = held.Distinct().ToList();
            held.Clear();
            if (lines.Count > 0) Tell(null, string.Join("\n\n", lines));
        }
    }
}
