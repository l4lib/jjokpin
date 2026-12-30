using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JjokPin.Core
{
    /// <summary>LockSession 이 화면에 시키는 일. 묻거나 알리는 동안에도 윈도우 잠금이나 자동 잠금으로 LockNow 가 불릴 수 있다.</summary>
    public interface ILockView
    {
        List<Note> Notes { get; }
        /// <summary>정리하다 새로 생긴 메모의 창을 만든다.</summary>
        void Added(Note note);
        /// <summary>저장한 뒤 글을 지우고 잠근다. 저장하지 못하면 열어 둔다.</summary>
        void Seal(Note note);
        /// <summary>취소하면 null.</summary>
        Keyring AskPassword(string title, string message);
        /// <summary>처음 암호를 정한다. 취소하면 null.</summary>
        Keyring CreatePassword();
        /// <param name="notes">보통 파일로 바뀔 메모 수.</param>
        /// <param name="trash">휴지통에 잠긴 채 남아 지금 암호로만 열리게 될 메모 수.</param>
        bool ConfirmPlain(int notes, int trash);
        /// <summary>잠근 채로 둘 메모를 고른다. 취소하면 null.</summary>
        Func<int, bool> ChooseKeep(List<string> titles);
        /// <summary>창을 메모 상태에 맞춘 뒤, 실패한 것이 있으면 알린다.</summary>
        void Report(List<string> failed, int stuck);
        /// <summary>묻는 사이에 다시 잠겨서 그만뒀다고 알린다.</summary>
        void LockedMeanwhile();
    }

    /// <summary>전체 풀기, 모두 잠그기, 방식 바꾸기의 순서. 창이 없어도 시험할 수 있게 화면과 나눴다.</summary>
    public sealed class LockSession
    {
        readonly Vault vault;
        readonly ILockView view;
        int locks; // LockNow 가 불린 횟수. 창을 띄우기 전과 다르면 그사이 잠긴 것이다
        /// <summary>암호를 확인한 때와 다르면, 암호 창이 닫히는 사이에 잠긴 것이다. 받은 암호를 쓰지 않는다.</summary>
        public int Locks => locks;

        /// <summary>전체 잠금을 푼 동안에만 있다. 고른 메모 방식에서는 마스터 키를 들고 있지 않는다.</summary>
        public Keyring Ring;

        /// <summary>전체 잠금을 풀기 전에는 아직 암호화하지 못한 메모의 글도 가린다.</summary>
        public Reveal Reveal => vault.Mode != LockMode.All ? Reveal.Plain : Ring != null ? Reveal.All : Reveal.None;

        /// <summary>
        /// 창에 글을 보이지 않고 저장도 하지 않을 메모: 잠긴 메모와, 전체 잠금을 풀기 전의 아직 암호화하지 못한 메모.
        /// 저장하지 못한 글이 있으면 잃지 않게 열어 둔다.
        /// </summary>
        public bool Shut(Note note) => note.Sealed || !note.Encrypted && Reveal == Reveal.None && note.Text == note.SavedText;

        /// <summary>메모를 저장한다. 가려진 메모는 모양만 저장하고 글 파일은 건드리지 않는다.</summary>
        public void Save(NoteStore store, Note note) => store.Save(note, !Shut(note));

        public LockSession(Vault vault, ILockView view) { this.vault = vault; this.view = view; }

        /// <summary>푼 메모를 모두 다시 잠근다. 저장하지 못한 메모는 글을 잃지 않게 풀어 둔 채 다음에 다시 잠근다.</summary>
        public void LockNow()
        {
            locks++;
            Ring = null;
            foreach (var note in view.Notes) view.Seal(note);
        }

        public OpenResult Open(Note note, Keyring keys, string password = null)
        {
            try { return vault.Open(note, keys, password); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return OpenResult.Unreadable; }
        }

        /// <summary>멈췄던 일을 마저 한다. 실패한 이유를 돌려주며, 알림은 할 일을 다 한 뒤에 띄워야 한다.</summary>
        public List<string> Finish(Keyring keys) => Settle(notes => vault.Finish(keys, notes));

        List<string> Settle(Func<List<Note>, List<string>> work)
        {
            var notes = view.Notes;
            var had = notes.Count;
            var failed = work(notes);
            foreach (var note in notes.Skip(had)) view.Added(note);
            return failed;
        }

        /// <summary>전체 잠금을 푼다. 취소했거나, 알림을 보는 사이에 다시 잠겼으면 false.</summary>
        /// <param name="keys">쪽핀 잠금을 풀며 이미 확인한 암호. 없으면 묻는다.</param>
        public bool UnlockAll(Keyring keys = null)
        {
            if (Ring != null) return true;
            var left = vault.PlainLeft;
            keys = keys ?? view.AskPassword("쪽핀 잠금 풀기", "모든 메모의 잠금을 풉니다." + (left == 0 ? "" :
                "\n메모 " + left + "개의 파일은 아직 암호화되지 않았습니다.\n암호를 넣으면 이어서 잠급니다."));
            if (keys == null) return false;
            Ring = keys;
            var failed = Finish(keys);
            view.Report(failed, view.Notes.Count(n => Open(n, keys) != OpenResult.Ok));
            return Ring != null;
        }

        /// <summary>방식을 바꾼다. 취소하거나 오류가 나면 그러느라 연 메모를 다시 잠근다.</summary>
        public void SetMode(LockMode mode)
        {
            if (mode == LockMode.Off)
            {
                // 끌 때는 글을 볼 일이 없으므로 암호를 받기 전에 확인한다
                int count = view.Notes.Count(n => n.Encrypted), trash = vault.LockedTrash;
                if (count + trash > 0 && !view.ConfirmPlain(count, trash)) return;
            }
            var keys = vault.HasPassword ? view.AskPassword("잠금 방식 바꾸기", "바꾸려면 마스터 암호를 넣어 주세요.") : view.CreatePassword();
            if (keys == null) return;
            if (mode == LockMode.Selected && vault.Mode == LockMode.Selected) return; // 방금 암호를 정했다. 잠글 메모는 메뉴에서 고른다

            var shut = view.Notes.Where(n => n.Sealed).ToList();
            List<string> failed = null;
            try { failed = mode == LockMode.All ? ToAll(keys) : ToSelectedOrOff(keys, mode); }
            finally
            {
                if (vault.Mode != LockMode.All) Ring = null;
                if (failed == null) foreach (var note in shut) view.Seal(note);
            }
            if (failed != null) view.Report(failed, 0);
        }

        List<string> ToAll(Keyring keys)
        {
            var failed = Settle(notes => vault.LockEverything(keys, notes));
            Ring = keys;
            foreach (var note in view.Notes) Open(note, keys);
            return failed;
        }

        // 그만뒀으면 null
        List<string> ToSelectedOrOff(Keyring keys, LockMode mode)
        {
            var failed = Finish(keys);
            var before = locks;
            if (mode == LockMode.Off) failed.AddRange(vault.TurnOff(keys, view.Notes));
            else
            {
                // 목록에서 무엇인지 알아볼 수 있게 먼저 연다
                foreach (var note in view.Notes) Open(note, keys);
                var locked = view.Notes.Where(n => n.Encrypted).ToList();
                var free = new List<Note>();
                if (locked.Count > 0)
                {
                    var keeps = view.ChooseKeep(locked.Select(n => NoteList.Title(n, Reveal.All)).ToList());
                    if (LockedSince(before) || keeps == null) return null;
                    free = locked.Where((n, i) => !keeps(i)).ToList();
                }
                if (free.Count > 0)
                {
                    var yes = view.ConfirmPlain(free.Count, 0);
                    if (LockedSince(before) || !yes) return null;
                }
                failed.AddRange(vault.LockSelected(keys, free));
            }
            Ring = null;
            foreach (var note in view.Notes) view.Seal(note);
            return failed.Distinct().ToList();
        }

        // 묻는 창을 띄워 둔 사이에 잠겼으면, 받아 둔 암호로 계속하지 않는다
        bool LockedSince(int before)
        {
            if (locks == before) return false;
            view.LockedMeanwhile();
            return true;
        }
    }
}
