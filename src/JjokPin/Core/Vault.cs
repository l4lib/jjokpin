using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JjokPin.Core
{
    /// <summary>Selected: 고른 메모만 잠근다. All: 모든 메모를 잠그고 켤 때 한 번에 푼다.</summary>
    public enum LockMode { Off, Selected, All }

    /// <summary>암호가 맞을 때 얻는 마스터 키. 암호를 바꾸다 멈춘 동안에는 두 개일 수 있다.</summary>
    public sealed class Keyring
    {
        internal readonly List<MasterKey> Keys = new List<MasterKey>();
        /// <summary>새로 잠글 때 쓰는 키.</summary>
        public MasterKey Current => Keys[0];

        internal Keyring(params MasterKey[] keys) { Keys.AddRange(keys); }

        internal MasterKey Find(byte[] salt) => Keys.FirstOrDefault(k => k.Salt.SequenceEqual(salt));
    }

    /// <summary>
    /// 메모 잠금. 파일을 바꿀 때는 새 파일을 쓰고, 다시 열어 비교한 뒤에만 원본을 지운다. 그래서 어느 순간에 꺼져도
    /// 글은 .md 나 .locked 어느 한쪽에는 온전히 남고, 다음에 암호를 넣으면 하던 일을 마저 한다.
    /// lock.key: 잠금 방식과 암호 확인. lock.next: 암호를 바꾸는 동안에만 있는 기록(옛 암호와 새 암호 어느 쪽으로도 열린다).
    /// </summary>
    public sealed class Vault
    {
        public const int MinPassword = 8;
        readonly NoteStore store;
        readonly int iterations;

        string KeyPath => Path.Combine(store.Root, "lock.key");
        string JournalPath => Path.Combine(store.Root, "lock.next");

        public LockMode Mode { get; private set; }
        /// <summary>암호가 정해져 있다.</summary>
        public bool HasPassword => Mode != LockMode.Off;
        /// <summary>잠긴 메모는 있는데 lock.key 가 없거나 깨졌다. 암호를 한 번 넣으면 다시 만든다.</summary>
        public bool KeyFileLost { get; private set; }

        public string LostNotice => "잠금 정보 파일(lock.key)이 없거나 깨졌습니다. " + (Mode == LockMode.All ? "지금은 전체 잠금으로 보고 있습니다. " : "")
            + "암호를 한 번 넣으면 다시 만듭니다. 그 뒤 설정에서 잠금 방식을 확인해 주세요.";
        /// <summary>휴지통에 있는 잠긴 메모 수.</summary>
        public int LockedTrash => NoteStore.Ids(store.TrashDir, NoteStore.Locked).Count;

        public Vault(NoteStore store, int iterations = MasterKey.DefaultIterations)
        {
            this.store = store;
            this.iterations = iterations;
            Reload();
        }

        /// <summary>쓸 수 없는 암호면 이유, 괜찮으면 null.</summary>
        public static string Weakness(string password)
        {
            if (password.Length < MinPassword) return "암호는 " + MinPassword + "자 이상으로 정해 주세요.";
            if (password.All(char.IsDigit)) return "숫자만으로는 금방 풀립니다. 글자를 섞어 주세요.";
            if (password.Distinct().Count() < 4) return "같은 글자가 너무 많습니다. 다르게 정해 주세요.";
            return null;
        }

        void Reload()
        {
            byte kind; byte[] salt; int count;
            var key = ReadKeyFile();
            if (key != null && LockFile.TryReadHead(key, out kind, out salt, out count))
            {
                Mode = kind == LockFile.AllKind ? LockMode.All : LockMode.Selected;
                KeyFileLost = false;
                return;
            }
            var locked = NoteStore.Ids(store.NotesDir, NoteStore.Locked).Count > 0;
            KeyFileLost = locked || File.Exists(KeyPath);
            // 방식을 알 수 없으면 남은 파일로 짐작한다: 보통 메모가 하나도 없으면 전체 잠금이었다고 본다
            Mode = !locked ? LockMode.Off : NoteStore.Ids(store.NotesDir, NoteStore.Plain).Count == 0 ? LockMode.All : LockMode.Selected;
        }

        // ── lock.key: 암호화한 상자 뒤에 SHA-256 을 붙여, 깨진 파일과 틀린 암호를 구별한다 ──

        byte[] ReadKeyFile()
        {
            if (!File.Exists(KeyPath)) return null;
            var data = File.ReadAllBytes(KeyPath);
            if (data.Length <= 32) return null;
            var box = data.Take(data.Length - 32).ToArray();
            using (var sha = SHA256.Create())
                return sha.ComputeHash(box).SequenceEqual(data.Skip(box.Length)) ? box : null;
        }

        void WriteKeyFile(LockMode mode, MasterKey master)
        {
            var box = LockFile.Seal(mode == LockMode.All ? LockFile.AllKind : LockFile.SelectedKind, master, new byte[0]);
            using (var sha = SHA256.Create()) store.WriteAtomic(KeyPath, box.Concat(sha.ComputeHash(box)).ToArray());
            Mode = mode;
            KeyFileLost = false;
        }

        // ── 암호 ──

        static bool Opens(byte[] data, MasterKey master, out byte[] payload)
        {
            byte[] envelope, key;
            return LockFile.Open(data, master, out envelope, out key, out payload) == OpenResult.Ok;
        }

        static MasterKey Derive(string password, byte[] data)
        {
            byte kind; byte[] salt; int count;
            return LockFile.TryReadHead(data, out kind, out salt, out count) ? MasterKey.Derive(password, salt, count) : null;
        }

        /// <summary>처음 암호를 정한다.</summary>
        public Keyring Create(string password, LockMode mode)
        {
            if (HasPassword) throw new InvalidOperationException("이미 암호가 있습니다.");
            var master = MasterKey.Create(password, iterations);
            WriteKeyFile(mode, master);
            return new Keyring(master);
        }

        /// <summary>암호가 맞으면 키를, 틀리면 null 을 준다. 암호를 바꾸다 멈춘 적이 있으면 넣은 암호 쪽으로 마저 정리한다.</summary>
        /// <param name="notes">지금 창에 떠 있는 메모. 파일을 다시 감싸면 풀려 있는 메모의 키도 함께 바꾼다.</param>
        public Keyring Unlock(string password, IEnumerable<Note> notes = null)
        {
            var journal = ReadJournal();
            if (journal != null) return FinishChange(password, journal, notes ?? new Note[0]);

            byte[] payload;
            var file = ReadKeyFile();
            if (file != null)
            {
                var master = Derive(password, file);
                return master != null && Opens(file, master, out payload) ? new Keyring(master) : null;
            }
            // lock.key 가 없으면 메모 파일로 암호를 확인하고 lock.key 를 다시 만든다
            var tried = new List<MasterKey>();
            foreach (var id in NoteStore.Ids(store.NotesDir, NoteStore.Locked))
            {
                var data = File.ReadAllBytes(Path.Combine(store.NotesDir, id + NoteStore.Locked));
                byte kind; byte[] salt; int count;
                if (!LockFile.TryReadHead(data, out kind, out salt, out count)) continue;
                var master = tried.FirstOrDefault(k => k.Salt.SequenceEqual(salt));
                if (master == null)
                {
                    if (tried.Count == 4) continue; // 암호가 여러 번 섞인 폴더에서 끝없이 기다리지 않게
                    tried.Add(master = MasterKey.Derive(password, salt, count));
                }
                if (!Opens(data, master, out payload)) continue;
                WriteKeyFile(Mode, master);
                return new Keyring(master);
            }
            return null;
        }

        // ── 메모 하나 ──

        /// <summary>잠긴 메모를 연다. keys 에 없는 키로 잠겼으면(예전 백업을 되돌린 파일) 암호로 직접 열어 본다.</summary>
        public OpenResult Open(Note note, Keyring keys, string password = null)
        {
            if (!note.Sealed) return OpenResult.Ok;
            var data = File.ReadAllBytes(store.PathOf(note));
            byte kind; byte[] salt; int count;
            if (!LockFile.TryReadHead(data, out kind, out salt, out count)) return OpenResult.Damaged;
            var known = keys?.Find(salt);
            var master = known ?? (password == null ? null : MasterKey.Derive(password, salt, count));
            if (master == null) return OpenResult.WrongPassword;
            byte[] envelope, key, payload;
            var result = LockFile.Open(data, master, out envelope, out key, out payload);
            // 암호는 맞다고 확인된 키인데 머리 부분이 안 맞으면 파일이 깨진 것이다
            if (result != OpenResult.Ok) return known != null ? OpenResult.Damaged : result;
            note.Text = note.SavedText = NoteStore.Utf8.GetString(payload);
            note.Envelope = envelope;
            note.Key = key;
            return OpenResult.Ok;
        }

        /// <summary>메모리에서 글과 키를 지운다. 먼저 저장해야 하며, 저장하지 않은 글이 있으면 잠그지 않는다.</summary>
        public void Close(Note note)
        {
            if (!note.Encrypted || note.Sealed) return;
            if (note.Text != note.SavedText) throw new InvalidOperationException("저장하지 않은 글이 있습니다.");
            Array.Clear(note.Key, 0, note.Key.Length);
            note.Key = note.Envelope = null;
            note.Text = "";
            note.SavedText = null;
        }

        /// <summary>보통 메모를 암호화한다. 디스크에 있는 글을 기준으로 하므로 다른 편집기로 고친 내용도 남는다.</summary>
        public void Lock(Note note, Keyring keys)
        {
            if (note.Encrypted) return;
            store.Save(note);
            byte[] envelope, key;
            var text = EncryptFile(store.NotesDir, note.Id, keys.Current, out envelope, out key);
            note.Encrypted = true;
            note.Envelope = envelope;
            note.Key = key;
            note.Text = note.SavedText = text;
        }

        /// <summary>잠금을 없애고 보통 텍스트 파일로 되돌린다. 메모가 풀려 있어야 한다.</summary>
        public void Unprotect(Note note)
        {
            if (!note.Encrypted) return;
            if (note.Sealed) throw new InvalidOperationException("먼저 잠금을 풀어야 합니다.");
            store.Save(note);
            var locked = store.PathOf(note);
            var plain = Path.Combine(store.NotesDir, note.Id + NoteStore.Plain);
            var data = NoteStore.Utf8.GetBytes(note.Text);
            store.WriteAtomic(plain, data, written => { if (!written.SequenceEqual(data)) throw new IOException("쓴 파일을 다시 읽어 보니 글이 달랐습니다. 잠긴 파일은 그대로 두었습니다."); });
            if (!File.ReadAllBytes(plain).SequenceEqual(data)) throw new IOException("쓴 파일을 다시 읽어 보니 글이 달랐습니다. 잠긴 파일은 그대로 두었습니다.");
            File.SetLastWriteTime(plain, note.Modified);
            DeleteOriginal(locked, plain, null);
            note.Encrypted = false;
            note.Key = note.Envelope = null;
            note.Meta.Alias = null;
            store.Save(note);
        }

        // 원본을 지우지 못하면 새로 만든 쪽을 치워 처음 상태로 돌아간다
        void DeleteOriginal(string original, string copy, Action before)
        {
            try { before?.Invoke(); store.Delete(original); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                try { store.Delete(copy); }
                catch (Exception again) when (again is IOException || again is UnauthorizedAccessException) { } // 둘 다 남아도 글은 같다
                throw;
            }
        }

        // UTF-8 이 아닌 파일을 그냥 읽으면 글자가 깨진 채 암호화되고 원본이 지워진다. 그런 파일은 잠그지 않는다
        static string ReadStrict(string path)
        {
            try
            {
                using (var reader = new StreamReader(path, new UTF8Encoding(false, true), true)) return NoteStore.NormalizeNewlines(reader.ReadToEnd());
            }
            catch (DecoderFallbackException) { throw new IOException("UTF-8 이 아닌 파일이라 잠글 수 없습니다: " + Path.GetFileName(path)); }
        }

        string EncryptFile(string dir, string id, MasterKey master, out byte[] envelope, out byte[] key)
        {
            var plain = Path.Combine(dir, id + NoteStore.Plain);
            var locked = Path.Combine(dir, id + NoteStore.Locked);
            var text = ReadStrict(plain);
            var modified = File.GetLastWriteTime(plain);
            key = LockFile.Random(32);
            envelope = LockFile.Wrap(LockFile.NoteKind, master, key);
            store.WriteLocked(locked, envelope, key, text);
            File.SetLastWriteTime(locked, modified);
            // 바꿔 넣은 파일을 마스터 키부터 다시 열어 비교한 뒤에만 원본을 지운다
            byte[] payload;
            if (!Opens(File.ReadAllBytes(locked), master, out payload) || NoteStore.Utf8.GetString(payload) != text)
                throw new IOException("암호화한 파일을 다시 열어 보니 글이 달랐습니다. 원래 파일은 그대로 두었습니다.");
            DeleteOriginal(plain, locked, () => DeleteLeftovers(dir, id));
            return text;
        }

        // 저장하다 꺼졌을 때 남는 임시 파일(.md.tmp, 윈도우가 만드는 .md~RF….TMP)에도 글이 있다
        void DeleteLeftovers(string dir, string id)
        {
            foreach (var path in Directory.GetFiles(dir, id + NoteStore.Plain + "*"))
            {
                var name = Path.GetFileName(path);
                if (name.StartsWith(id + NoteStore.Plain, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    store.Delete(path);
            }
        }

        // ── 멈췄던 일 마저 하기 ──

        /// <summary>
        /// 암호를 넣은 뒤 부른다. .md 와 .locked 가 함께 남은 메모를 비교해 정리하고, 전체 잠금이면 아직 보통 파일인 메모와 휴지통도 잠근다.
        /// 글이 서로 다르면 .md 를 새 메모로 떼어 둘 다 남긴다. 잠그지 못한 파일의 이유를 돌려준다.
        /// </summary>
        public List<string> Finish(Keyring keys, List<Note> notes)
        {
            var failed = new List<string>();
            foreach (var note in notes.Where(n => n.HasPlainCopy).ToArray())
                Try(failed, () =>
                {
                    var added = Settle(store.NotesDir, note.Id, keys);
                    note.HasPlainCopy = File.Exists(Path.Combine(store.NotesDir, note.Id + NoteStore.Plain));
                    if (added != null) notes.Add(store.LoadAll().Single(n => n.Id == added));
                });
            foreach (var note in notes.Where(n => n.Encrypted && !n.HasPlainCopy)) Try(failed, () => DeleteLeftovers(store.NotesDir, note.Id));
            if (Mode != LockMode.All) return failed;

            foreach (var note in notes.Where(n => !n.Encrypted).ToArray()) Try(failed, () => Lock(note, keys));
            var lockedTrash = new HashSet<string>(NoteStore.Ids(store.TrashDir, NoteStore.Locked), StringComparer.OrdinalIgnoreCase);
            foreach (var id in NoteStore.Ids(store.TrashDir, NoteStore.Plain))
                Try(failed, () =>
                {
                    var name = lockedTrash.Contains(id) ? Settle(store.TrashDir, id, keys) : id;
                    byte[] envelope, key;
                    if (name != null) EncryptFile(store.TrashDir, name, keys.Current, out envelope, out key);
                });
            return failed;
        }

        static void Try(List<string> failed, Action work)
        {
            try { work(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { failed.Add(e.Message); }
        }

        /// <summary>.md 와 .locked 가 같으면 .md 를 지운다. 다르면 .md 를 새 이름으로 옮기고 그 이름을 준다. 비교할 수 없으면 그대로 둔다.</summary>
        string Settle(string dir, string id, Keyring keys)
        {
            var plain = Path.Combine(dir, id + NoteStore.Plain);
            if (!File.Exists(plain)) return null;
            var data = File.ReadAllBytes(Path.Combine(dir, id + NoteStore.Locked));
            byte kind; byte[] salt, payload = null; int count;
            var master = LockFile.TryReadHead(data, out kind, out salt, out count) ? keys.Find(salt) : null;
            var opened = master != null && Opens(data, master, out payload);
            if (opened && NoteStore.Utf8.GetString(payload) == ReadStrict(plain))
            {
                store.Delete(plain);
                return null;
            }
            var other = store.FreeId(id);
            var look = Path.Combine(dir, id + ".json");
            if (File.Exists(look)) File.Copy(look, Path.Combine(dir, other + ".json"), true);
            store.Move(plain, Path.Combine(dir, other + NoteStore.Plain));
            return other;
        }

        // ── 방식 바꾸기 ──

        /// <summary>전체 잠금으로 바꾼다. 방식을 먼저 적어 두므로, 도중에 꺼지면 다음에 암호를 넣을 때 나머지를 잠근다.</summary>
        public List<string> LockEverything(Keyring keys, List<Note> notes)
        {
            RequireNoJournal();
            WriteKeyFile(LockMode.All, keys.Current);
            return Finish(keys, notes);
        }

        /// <summary>고른 메모만 잠그는 방식으로 바꾼다. 이미 잠긴 메모는 그대로 잠겨 있고, unprotect 에 든 것만 보통 파일로 푼다.</summary>
        public List<string> LockSelected(Keyring keys, IEnumerable<Note> unprotect)
        {
            RequireNoJournal();
            WriteKeyFile(LockMode.Selected, keys.Current);
            return UnprotectAll(keys, unprotect);
        }

        List<string> UnprotectAll(Keyring keys, IEnumerable<Note> notes)
        {
            var failed = new List<string>();
            foreach (var note in notes)
                Try(failed, () =>
                {
                    if (Open(note, keys) != OpenResult.Ok) throw new IOException("열 수 없는 메모라 잠긴 채로 두었습니다: " + note.Id + NoteStore.Locked);
                    Unprotect(note);
                });
            return failed;
        }

        /// <summary>
        /// 잠금을 끈다. 모든 메모를 보통 파일로 풀고 마지막에 lock.key 를 지운다. 풀지 못한 메모가 있으면 lock.key 를 남긴다.
        /// 휴지통에 있는 잠긴 메모는 그대로 두며, 되돌려 놓으면 그때의 암호로 열린다.
        /// </summary>
        public List<string> TurnOff(Keyring keys, IEnumerable<Note> notes)
        {
            RequireNoJournal();
            WriteKeyFile(LockMode.Selected, keys.Current);
            var failed = UnprotectAll(keys, notes.Where(n => n.Encrypted).ToArray());
            if (failed.Count > 0 || NoteStore.Ids(store.NotesDir, NoteStore.Locked).Count > 0) return failed;
            store.Delete(KeyPath);
            Mode = LockMode.Off;
            return failed;
        }

        // ── 암호 바꾸기 ──

        sealed class Journal { public byte[] ByNew, ByOld; }

        Journal ReadJournal()
        {
            if (!File.Exists(JournalPath)) return null;
            var data = File.ReadAllBytes(JournalPath);
            var half = data.Length / 2; // 두 상자의 크기는 늘 같다
            var journal = new Journal { ByNew = data.Take(half).ToArray(), ByOld = data.Skip(half).ToArray() };
            byte kind; byte[] fresh, old, now; int count;
            if (!LockFile.TryReadHead(journal.ByNew, out kind, out fresh, out count) || !LockFile.TryReadHead(journal.ByOld, out kind, out old, out count)) return null;
            // lock.key 가 이미 새 암호로 바뀌었으면 일은 끝났고 기록만 남은 것이다
            var file = ReadKeyFile();
            if (file == null || !LockFile.TryReadHead(file, out kind, out now, out count) || !now.SequenceEqual(fresh)) return journal;
            DropJournal();
            return null;
        }

        // 못 지워도 괜찮다. lock.key 가 새 암호이면 다음에 읽을 때 다시 지운다
        void DropJournal()
        {
            try { store.Delete(JournalPath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // 암호 바꾸기가 끝나지 않았을 때 다른 일을 시작하면 옛 암호로 감싼 메모가 남는다
        void RequireNoJournal()
        {
            if (ReadJournal() != null) throw new IOException("지난번 암호 바꾸기가 아직 끝나지 않았습니다. 저장 폴더를 확인하고 다시 해 주세요.");
        }

        /// <summary>
        /// 암호를 바꾼다. 풀려 있는 메모는 먼저 저장해 두어야 한다. 도중에 꺼지면 다음에 옛 암호를 넣으면 옛 암호로,
        /// 새 암호를 넣으면 새 암호로 모두 맞춘다. 돌려주는 값은 다른 암호로 잠겼거나 깨져서 그대로 둔 파일 이름.
        /// </summary>
        public Keyring ChangePassword(Keyring keys, string password, IEnumerable<Note> notes, out List<string> skipped)
        {
            RequireNoJournal();
            var old = keys.Current;
            var fresh = MasterKey.Create(password, iterations);
            store.WriteAtomic(JournalPath, LockFile.Seal(LockFile.JournalKind, fresh, old.Key).Concat(LockFile.Seal(LockFile.JournalKind, old, fresh.Key)).ToArray());
            keys.Keys.Add(fresh); // 도중에 실패해도 이미 바꾼 메모를 계속 열 수 있게
            skipped = Rewrap(old, fresh, notes);
            WriteKeyFile(Mode, fresh);
            DropJournal();
            return new Keyring(fresh);
        }

        Keyring FinishChange(string password, Journal journal, IEnumerable<Note> notes)
        {
            byte[] key, salt; byte kind; int count;
            var target = Derive(password, journal.ByOld);
            var other = journal.ByNew;
            if (!Opens(journal.ByOld, target, out key))
            {
                target = Derive(password, journal.ByNew);
                other = journal.ByOld;
                if (!Opens(journal.ByNew, target, out key)) return null;
            }
            LockFile.TryReadHead(other, out kind, out salt, out count);
            var from = new MasterKey(salt, count, key);
            try
            {
                Rewrap(from, target, notes);
                WriteKeyFile(Mode, target);
                DropJournal();
                return new Keyring(target);
            }
            // 아직 못 끝냈으면 기록을 남기고 두 키를 모두 쓴다. 다음에 다시 이어 한다
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new Keyring(target, from); }
        }

        List<string> Rewrap(MasterKey from, MasterKey to, IEnumerable<Note> notes)
        {
            var skipped = new List<string>();
            foreach (var dir in new[] { store.NotesDir, store.TrashDir })
                foreach (var id in NoteStore.Ids(dir, NoteStore.Locked))
                {
                    var path = Path.Combine(dir, id + NoteStore.Locked);
                    var data = File.ReadAllBytes(path);
                    byte kind; byte[] salt; int count;
                    if (!LockFile.TryReadHead(data, out kind, out salt, out count)) { skipped.Add(id + NoteStore.Locked); continue; }
                    if (salt.SequenceEqual(to.Salt)) continue;
                    byte[] envelope, key, payload;
                    if (!salt.SequenceEqual(from.Salt) || LockFile.Open(data, from, out envelope, out key, out payload) != OpenResult.Ok)
                    {
                        skipped.Add(id + NoteStore.Locked);
                        continue;
                    }
                    var modified = File.GetLastWriteTime(path);
                    // 메모 키도 새로 만들어, 옛 암호와 옛 파일을 가진 사람이 앞으로의 글을 열지 못하게 한다
                    key = LockFile.Random(32);
                    envelope = LockFile.Wrap(LockFile.NoteKind, to, key);
                    store.WriteAtomic(path, LockFile.Seal(envelope, key, payload), written =>
                    {
                        byte[] again;
                        if (!Opens(written, to, out again) || !again.SequenceEqual(payload)) throw new IOException("다시 잠근 파일을 열어 보니 글이 달랐습니다. 원래 파일은 그대로 두었습니다.");
                    });
                    File.SetLastWriteTime(path, modified);
                    var note = dir == store.NotesDir ? notes.FirstOrDefault(n => n.Id == id && n.Encrypted && !n.Sealed) : null;
                    if (note != null) { note.Envelope = envelope; note.Key = key; }
                }
            return skipped;
        }
    }
}
