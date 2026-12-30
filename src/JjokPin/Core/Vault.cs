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
        /// <summary>암호를 바꾸다 멈춘 기록이 깨져, 지금 넣은 암호로 맞추지 못하고 다른 암호로 잠긴 채 남은 메모 수(휴지통 포함).</summary>
        public int OtherPassword { get; private set; }
        bool journalBroken;

        /// <summary>휴지통에 있는 잠긴 메모 수.</summary>
        public int LockedTrash => NoteStore.Ids(store.TrashDir, NoteStore.Locked).Count;

        /// <summary>전체 잠금인데 아직 보통 텍스트로 남은 메모 수(휴지통 포함). 도중에 멈췄거나 잠그지 못한 것이다.</summary>
        public int PlainLeft => Mode != LockMode.All ? 0 : new[] { store.NotesDir, store.TrashDir }.Sum(dir =>
            NoteStore.Ids(dir, NoteStore.Plain).Concat(NoteStore.Leftovers(dir).Where(f => new FileInfo(f.Key).Length > 0).Select(f => f.Value))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count());

        public Vault(NoteStore store, int iterations = MasterKey.DefaultIterations)
        {
            this.store = store;
            this.iterations = iterations;
            Reload();
            // 잠그거나 푸는 도중에 꺼졌으면 잠긴 메모의 제목이 모양 파일에 남아 있을 수 있다. 제목은 잠긴 파일 안에도 있다
            foreach (var dir in new[] { store.NotesDir, store.TrashDir })
                try { HideTitles(dir, Mode == LockMode.All); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // 다음에 켤 때 다시 한다
        }

        /// <param name="orphans">글 파일이 없는 모양 파일에서도 지운다.</param>
        void HideTitles(string dir, bool orphans)
        {
            var locked = new HashSet<string>(NoteStore.Ids(dir, NoteStore.Locked), StringComparer.OrdinalIgnoreCase);
            if (locked.Count == 0 && !orphans) return;
            var plain = new HashSet<string>(NoteStore.Ids(dir, NoteStore.Plain).Concat(NoteStore.Leftovers(dir).Select(l => l.Value)), StringComparer.OrdinalIgnoreCase);
            store.HideTitles(dir, id => locked.Contains(id) || orphans && !plain.Contains(id));
        }

        /// <summary>쓸 수 없는 암호면 이유, 괜찮으면 null.</summary>
        public static string Refuse(string password) => password.Length == 0 ? "새 암호를 넣어 주세요." : null;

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
            if (journal != null)
            {
                var finished = FinishChange(password, journal, notes ?? new Note[0]);
                if (finished != null) return finished;
            }

            byte[] payload;
            var file = ReadKeyFile();
            if (file != null)
            {
                var master = Derive(password, file);
                if (master == null || !Opens(file, master, out payload)) return null;
                if (File.Exists(JournalPath)) JournalUseless(master);
                return new Keyring(master);
            }
            if (journal != null && journal.Whole) return null;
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
            note.Text = note.SavedText = NoteStore.Unpack(payload, out note.Title);
            note.SavedTitle = note.Title;
            note.Envelope = envelope;
            note.Key = key;
            return OpenResult.Ok;
        }

        /// <summary>메모리에서 글과 키를 지운다. 먼저 저장해야 하며, 저장하지 않은 글이 있으면 잠그지 않는다.</summary>
        public void Close(Note note)
        {
            if (!note.Encrypted || note.Sealed) return;
            if (note.Text != note.SavedText || note.Title != note.SavedTitle) throw new InvalidOperationException("저장하지 않은 글이 있습니다.");
            Array.Clear(note.Key, 0, note.Key.Length);
            note.Key = note.Envelope = null;
            note.Text = "";
            note.SavedText = note.Title = note.SavedTitle = null;
        }

        /// <summary>보통 메모를 암호화한다. 디스크에 있는 글을 기준으로 하므로 다른 편집기로 고친 내용도 남는다.</summary>
        public void Lock(Note note, Keyring keys)
        {
            if (note.Encrypted) return;
            store.Save(note);
            byte[] envelope, key;
            string title;
            var text = EncryptFile(store.NotesDir, note.Id, keys.Current, out envelope, out key, out title);
            note.Encrypted = true;
            note.Envelope = envelope;
            note.Key = key;
            note.Text = note.SavedText = text;
            note.Title = note.SavedTitle = title;
        }

        /// <summary>잠금을 없애고 보통 텍스트 파일로 되돌린다. 메모가 풀려 있어야 한다.</summary>
        public void Unprotect(Note note)
        {
            if (!note.Encrypted) return;
            if (note.Sealed) throw new InvalidOperationException("먼저 잠금을 풀어야 합니다.");
            var plain = Path.Combine(store.NotesDir, note.Id + NoteStore.Plain);
            var locked = store.PathOf(note);
            byte[] data;
            string title;
            // 메모가 비어 있으면 저장하기 전에 잠긴 파일을 열어, 그 안도 비어 있을 때만 푼다. 먼저 저장하면 남아 있던 글을 빈 글로 덮는다
            if (note.Text.Length == 0 && (!LockFile.OpenBody(File.ReadAllBytes(locked), note.Key, out data) || NoteStore.Unpack(data, out title).Length > 0))
                throw new IOException("잠긴 파일에는 글이 있는데 메모가 비어 있어, 잠긴 파일을 그대로 남겼습니다. 쪽핀을 다시 켜서 글을 확인해 주세요: " + note.Id + NoteStore.Locked);
            // 시작할 때 없던 파일도 그사이 생길 수 있으므로 디스크를 직접 본다
            RefuseOtherText(plain, note.Text);
            RefuseOtherText(plain + ".tmp", note.Text);
            store.Save(note);
            // 메모리의 글이 아니라 잠긴 파일에 든 글을 옮기고, 쓴 파일을 다시 열어 그 글과 같을 때만 잠긴 파일을 지운다
            if (!LockFile.OpenBody(File.ReadAllBytes(locked), note.Key, out data) || !data.SequenceEqual(NoteStore.Utf8.GetBytes(NoteStore.Pack(note.Text, note.Title)))) throw Differs(note);
            data = NoteStore.Utf8.GetBytes(note.Text);
            try { store.WriteAtomic(plain, data, written => { if (!written.SequenceEqual(data)) throw Differs(note); }); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Drop(plain + ".tmp"); // 메모는 잠긴 채로 있으므로 쓰다 만 읽히는 글을 남기지 않는다. 다른 글이 아닌 것은 위에서 봤다
                throw;
            }
            if (!File.ReadAllBytes(plain).SequenceEqual(data))
            {
                store.Delete(plain); // 방금 쓴 잘못된 파일이다. 있던 글은 위에서 잠긴 파일에 들어 있음을 확인했다
                throw Differs(note);
            }
            File.SetLastWriteTime(plain, note.Modified);
            if (note.Title != null) // 잠긴 파일을 지우기 전에 제목을 옮겨 둔다. 도중에 꺼져도 어느 한쪽에는 있다
            {
                note.Meta.Title = note.Title;
                try { store.WriteAtomic(Path.Combine(store.NotesDir, note.Id + ".json"), NoteStore.ToJson(note.Meta)); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Drop(plain); HideTitles(store.NotesDir, false); throw; }
            }
            try { DeleteOriginal(locked, plain); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { HideTitles(store.NotesDir, false); throw; }
            note.Encrypted = false;
            note.Key = note.Envelope = null;
            note.Meta.Alias = null;
            store.Save(note);
        }

        void Drop(string path)
        {
            try { store.Delete(path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static IOException Differs(Note note) => new IOException("보통 파일로 쓴 글이 잠긴 파일의 글과 달라 잠긴 파일을 남겼습니다: " + note.Id + NoteStore.Locked);

        // 원본을 지우지 못하면 새로 만든 쪽을 치워 처음 상태로 돌아간다
        void DeleteOriginal(string original, string copy)
        {
            try { store.Delete(original); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                try { store.Delete(copy); }
                catch (Exception again) when (again is IOException || again is UnauthorizedAccessException) { } // 둘 다 남아도 글은 같다
                throw;
            }
        }

        // 창에 보이는 것과 같은 방법(Decode)으로 읽는다. 글자 형식을 모르는 파일은 null
        /// <param name="cutOff">쓰다가 끊긴 임시 파일. 끝에 남은 반쪽 글자는 빼고 읽는다.</param>
        static string TryRead(string path, bool cutOff = false)
        {
            var data = File.ReadAllBytes(path);
            var text = cutOff ? NoteStore.DecodeLeftover(data) : NoteStore.Decode(data);
            return text == null ? null : NoteStore.NormalizeNewlines(text);
        }

        // 깨진 채 암호화하고 원본을 지우는 일이 없게, 글자 형식을 모르는 파일은 잠그지 않는다
        static string ReadStrict(string path, bool cutOff)
        {
            var text = TryRead(path, cutOff);
            if (text == null) throw new IOException("글자 형식을 알 수 없는 파일이라 잠글 수 없습니다: " + Path.GetFileName(path));
            return text;
        }

        static IOException UnreadableBeside(string path) => new IOException("잠긴 메모와 이름이 같은 파일의 글자 형식을 알 수 없어 비교할 수 없습니다. 둘 다 그대로 두었습니다. 그 파일을 다른 폴더로 옮긴 뒤 다시 해 주세요: " + Path.GetFileName(path));

        /// <summary>path 에 우리가 쓰려는 글에 들어 있지 않은 글이 있으면 예외. 그 파일을 덮으면 글이 사라진다.</summary>
        static void RefuseOtherText(string path, string text)
        {
            if (!File.Exists(path)) return;
            var there = TryRead(path);
            if (there == null) throw UnreadableBeside(path);
            if (!text.StartsWith(there, StringComparison.Ordinal))
                throw new IOException("잠긴 메모와 이름이 같은 파일에 다른 글이 있습니다. 둘 다 그대로 두었습니다. 쪽핀을 다시 켜고 암호를 넣으면 따로 나눕니다: " + Path.GetFileName(path));
        }

        /// <param name="source">글을 읽고, 다 잠근 뒤 지울 파일. 없으면 id.md.</param>
        string EncryptFile(string dir, string id, MasterKey master, out byte[] envelope, out byte[] key, out string title, string source = null)
        {
            string old;
            var plain = source ?? Path.Combine(dir, id + NoteStore.Plain);
            var locked = Path.Combine(dir, id + NoteStore.Locked);
            var text = ReadStrict(plain, source != null);
            // 켜 둔 동안 누가 같은 이름의 잠긴 파일을 넣었을 수 있다. 같은 글로 확인되지 않으면 덮지 않는다
            byte[] payload;
            old = null;
            var fresh = !File.Exists(locked);
            if (!fresh && !(Opens(File.ReadAllBytes(locked), master, out payload) && NoteStore.Unpack(payload, out old) == text))
                throw new IOException("같은 이름의 잠긴 파일이 이미 있어 잠그지 않았습니다. 둘 다 그대로 두었습니다. 쪽핀을 다시 켜고 암호를 넣으면 따로 나눕니다: " + id + NoteStore.Locked);
            title = store.TitleIn(dir, id) ?? old;
            var modified = File.GetLastWriteTime(plain);
            key = LockFile.Random(32);
            envelope = LockFile.Wrap(LockFile.NoteKind, master, key);
            store.WriteLocked(locked, envelope, key, NoteStore.Pack(text, title), fresh);
            File.SetLastWriteTime(locked, modified);
            // 바꿔 넣은 파일을 마스터 키부터 다시 열어 비교한 뒤에만 원본을 지운다
            if (!Opens(File.ReadAllBytes(locked), master, out payload) || NoteStore.Unpack(payload, out old) != text || old != title)
                throw new IOException("암호화한 파일을 다시 열어 보니 글이 달랐습니다. 원래 파일은 그대로 두었습니다.");
            // 읽히는 제목을 먼저 지운다. 못 지우면 잠그지 않은 것으로 되돌린다
            var look = Path.Combine(dir, id + ".json");
            var was = title != null && File.Exists(look) ? File.ReadAllBytes(look) : null;
            try { store.HideTitles(dir, x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { store.Delete(locked); if (was != null) store.WriteAtomic(look, was); throw; }
            try { DeleteOriginal(plain, locked); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (was != null && !File.Exists(locked)) store.WriteAtomic(look, was); throw; }
            return text;
        }

        /// <summary>
        /// .md 를 잠근 뒤 남은 임시 파일을 정리한다. 하나뿐인 글일 수 있으므로, 잠긴 메모의 글과 같을 때만 지우고
        /// 다르면 따로 잠긴 메모로 만들어 남긴다. 새로 만든 메모의 id 를 돌려준다.
        /// </summary>
        List<string> LockLeftovers(string dir, Keyring keys, List<string> failed)
        {
            var added = new List<string>();
            foreach (var left in NoteStore.Leftovers(dir))
                Try(failed, () =>
                {
                    string path = left.Key, id = left.Value;
                    if (File.Exists(Path.Combine(dir, id + NoteStore.Plain))) return;
                    var pair = File.Exists(Path.Combine(dir, id + NoteStore.Locked));
                    if (!pair && Mode != LockMode.All) return;
                    var text = pair ? TextOf(dir, id, keys) : null;
                    var there = TryRead(path, cutOff: true);
                    // 글이 한 글자도 없는 파일(빈 파일, 반쪽 글자뿐인 파일)도 지운다
                    if (there == "" || text != null && there == text) { store.Delete(path); return; }
                    var other = store.FreeId(id);
                    byte[] envelope, key;
                    string title;
                    EncryptFile(dir, other, keys.Current, out envelope, out key, out title, path);
                    CopyLook(dir, id, other);
                    added.Add(other);
                });
            return added;
        }

        /// <summary>잠긴 파일의 글. 열 수 없으면 null.</summary>
        static string TextOf(string dir, string id, Keyring keys)
        {
            var data = File.ReadAllBytes(Path.Combine(dir, id + NoteStore.Locked));
            byte kind; byte[] salt, payload; int count;
            string title;
            var master = LockFile.TryReadHead(data, out kind, out salt, out count) ? keys.Find(salt) : null;
            return master != null && Opens(data, master, out payload) ? NoteStore.Unpack(payload, out title) : null;
        }

        // 색과 위치만 옮긴다. 제목이 같으면 어느 쪽인지 모르고, 잠긴 메모 옆에 읽히는 제목이 남는다
        void CopyLook(string dir, string id, string other)
        {
            var look = Path.Combine(dir, id + ".json");
            if (other == id || !File.Exists(look)) return;
            File.Copy(look, Path.Combine(dir, other + ".json"), true);
            store.HideTitles(dir, x => x == other);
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
                    if (added != null) Bring(new[] { added }, notes, failed);
                });
            if (Mode == LockMode.All) foreach (var note in notes.Where(n => !n.Encrypted).ToArray()) Try(failed, () => Lock(note, keys));
            var rescued = LockLeftovers(store.NotesDir, keys, failed);
            Bring(rescued, notes, failed);
            if (Mode != LockMode.All) return failed;

            var lockedTrash = new HashSet<string>(NoteStore.Ids(store.TrashDir, NoteStore.Locked), StringComparer.OrdinalIgnoreCase);
            foreach (var id in NoteStore.Ids(store.TrashDir, NoteStore.Plain))
                Try(failed, () =>
                {
                    var name = lockedTrash.Contains(id) ? Settle(store.TrashDir, id, keys) : id;
                    byte[] envelope, key;
                    string title;
                    if (name != null) EncryptFile(store.TrashDir, name, keys.Current, out envelope, out key, out title);
                });
            LockLeftovers(store.TrashDir, keys, failed);
            Try(failed, () => { HideTitles(store.NotesDir, true); HideTitles(store.TrashDir, true); });
            return failed;
        }

        // 따로 나눈 메모를 읽어 notes 에 넣는다. 다른 프로그램이 쓰고 있는 파일이 있어도 나머지는 연다
        void Bring(ICollection<string> ids, List<Note> notes, List<string> failed)
        {
            if (ids.Count == 0) return;
            var unread = new List<string>();
            Try(failed, () => notes.AddRange(store.LoadAll(unread).Where(n => ids.Contains(n.Id))));
            foreach (var name in unread.Where(u => ids.Contains(Path.GetFileNameWithoutExtension(u))))
                failed.Add("따로 나눈 메모를 읽지 못했습니다. 파일은 그대로 있고, 쪽핀을 다시 켜면 보입니다: " + name);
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
            var text = TextOf(dir, id, keys);
            if (text != null)
            {
                var there = TryRead(plain);
                if (there == null) throw UnreadableBeside(plain);
                if (there == text) { store.Delete(plain); return null; }
            }
            var other = store.FreeId(id);
            CopyLook(dir, id, other);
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
            var left = NoteStore.Ids(store.NotesDir, NoteStore.Locked).Count;
            if (failed.Count == 0 && left > 0) failed.Add("켤 때 읽지 못한 잠긴 메모가 " + left + "개 있어 잠금을 끄지 않았습니다. 쪽핀을 다시 켜고 해 주세요.");
            if (failed.Count > 0) return failed;
            store.Delete(KeyPath);
            Mode = LockMode.Off;
            return failed;
        }

        // ── 암호 바꾸기 ──

        /// <summary>두 상자. 한쪽이 깨져도 남은 쪽의 암호를 넣으면 다른 쪽 키가 나와 마저 할 수 있다. Whole: 둘 다 머리 부분은 읽힌다.</summary>
        sealed class Journal { public byte[] ByNew, ByOld; public bool Whole; }
        const int JournalHalf = LockFile.EnvelopeSize + 16 + 48 + 32; // 키 하나(32)를 담은 상자의 크기는 늘 같다

        Journal ReadJournal()
        {
            if (!File.Exists(JournalPath)) return null;
            var data = File.ReadAllBytes(JournalPath);
            var journal = new Journal { ByNew = data.Take(JournalHalf).ToArray(), ByOld = data.Skip(JournalHalf).ToArray() };
            byte kind; byte[] fresh, old, now; int count;
            bool hasNew = LockFile.TryReadHead(journal.ByNew, out kind, out fresh, out count), hasOld = LockFile.TryReadHead(journal.ByOld, out kind, out old, out count);
            if (!hasNew && !hasOld) return null;
            journal.Whole = hasNew && hasOld;
            // lock.key 가 이미 새 암호로 바뀌었으면 일은 끝났고 기록만 남은 것이다
            var file = ReadKeyFile();
            if (file == null || !LockFile.TryReadHead(file, out kind, out now, out count)) return journal;
            if (!hasNew) return now.SequenceEqual(old) ? journal : null;
            if (!now.SequenceEqual(fresh)) return journal;
            DropJournal();
            return null;
        }

        // 암호는 lock.key 와 맞는데 기록으로는 마저 할 수 없다: 기록이 깨졌다. 다른 암호로 잠긴 메모가 없으면 기록을 지우고, 있으면 세어 두어 알리게 한다.
        // 기록은 남긴다. 나머지 반쪽이 멀쩡하면 다른 암호를 넣었을 때 마저 할 수 있다
        void JournalUseless(MasterKey master)
        {
            var others = 0;
            try
            {
                foreach (var dir in new[] { store.NotesDir, store.TrashDir })
                    foreach (var id in NoteStore.Ids(dir, NoteStore.Locked))
                    {
                        byte kind; byte[] salt; int count;
                        if (LockFile.TryReadHead(File.ReadAllBytes(Path.Combine(dir, id + NoteStore.Locked)), out kind, out salt, out count) && !salt.SequenceEqual(master.Salt)) others++;
                    }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { journalBroken = true; return; } // 다 보지 못했으면 지우지 않는다
            OtherPassword = others;
            journalBroken = others > 0;
            if (others == 0) DropJournal();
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
            if (!journalBroken && ReadJournal() != null) throw new IOException("지난번 암호 바꾸기가 아직 끝나지 않았습니다. 저장 폴더를 확인하고 다시 해 주세요.");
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
            journalBroken = false;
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
            else
            {
                // 끝나지 않은 바꾸기에서는 lock.key 가 늘 옛 암호 쪽이다. 아니면 이미 끝났고 기록만 남은 것이니 옛 암호로 되돌리지 않는다
                byte[] now;
                var file = ReadKeyFile();
                if (file != null && LockFile.TryReadHead(file, out kind, out now, out count) && !now.SequenceEqual(target.Salt)) return null;
            }
            LockFile.TryReadHead(other, out kind, out salt, out count);
            var from = new MasterKey(salt ?? new byte[16], count, key); // 다른 쪽 상자가 깨졌으면 소금값은 모르지만 키는 맞다
            try
            {
                Rewrap(from, target, notes);
                WriteKeyFile(Mode, target);
                DropJournal();
                OtherPassword = 0;
                journalBroken = false;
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
                    // 소금값이 아니라 키로 확인한다. 기록이 깨졌으면 from 의 소금값은 믿을 수 없다
                    if (LockFile.Open(data, from, out envelope, out key, out payload) != OpenResult.Ok)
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
            // 디스크가 꽉 차 아직 파일이 없는 새 메모. 그대로 두면 나중에 옛 암호로 저장된다
            foreach (var note in notes.Where(n => n.Encrypted && !n.Sealed && !File.Exists(store.PathOf(n))))
            {
                note.Key = LockFile.Random(32);
                note.Envelope = LockFile.Wrap(LockFile.NoteKind, to, note.Key);
            }
            return skipped;
        }
    }
}
