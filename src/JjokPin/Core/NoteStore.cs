using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace JjokPin.Core
{
    /// <summary>JjokPinData 폴더의 읽기·쓰기. 저장은 임시 파일에 쓴 뒤 교체해 중간에 꺼져도 이전 내용이 남는다.</summary>
    public sealed class NoteStore
    {
        internal const string Plain = ".md", Locked = ".locked";
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>시험용: 디스크를 바꾸기 직전마다 불린다. 여기서 예외를 던져 그 순간 꺼진 것을 흉내 낸다.</summary>
        internal Action<string> BeforeDisk { get; set; }

        public string Root { get; }
        internal string NotesDir => Path.Combine(Root, "notes");
        internal string TrashDir => Path.Combine(Root, "trash");
        string SettingsPath => Path.Combine(Root, "settings.json");

        public NoteStore(string root) { Root = root; }

        /// <summary>폴더를 만들고 실제로 쓸 수 있는지 확인한다. 쓸 수 없으면 예외.</summary>
        public void EnsureWritable()
        {
            Directory.CreateDirectory(NotesDir);
            Directory.CreateDirectory(TrashDir);
            var probe = Path.Combine(Root, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }

        public List<Note> LoadAll()
        {
            var list = new List<Note>();
            if (!Directory.Exists(NotesDir)) return list;
            var locked = new HashSet<string>(Ids(NotesDir, Locked), StringComparer.OrdinalIgnoreCase);
            var plain = new HashSet<string>(Ids(NotesDir, Plain), StringComparer.OrdinalIgnoreCase);
            var ids = new List<string>(locked);
            foreach (var id in plain) if (!locked.Contains(id)) ids.Add(id);
            ids.Sort(StringComparer.Ordinal);
            foreach (var id in ids)
            {
                var note = new Note { Id = id, Encrypted = locked.Contains(id) };
                var path = PathOf(note);
                if (note.Encrypted) note.HasPlainCopy = plain.Contains(id);
                else note.Text = note.SavedText = NormalizeNewlines(File.ReadAllText(path, Utf8));
                note.Modified = File.GetLastWriteTime(path);
                note.Meta = ReadJson<NoteMeta>(Path.Combine(NotesDir, id + ".json")) ?? new NoteMeta();
                list.Add(note);
            }
            return list;
        }

        internal string PathOf(Note note) => Path.Combine(NotesDir, note.Id + (note.Encrypted ? Locked : Plain));

        internal static List<string> Ids(string dir, string extension)
        {
            var ids = new List<string>();
            if (!Directory.Exists(dir)) return ids;
            foreach (var path in Directory.GetFiles(dir, "*" + extension))
                // 확장자가 .md 로 시작하는 다른 파일(.mdx 등)이 섞이지 않게 한다
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) ids.Add(Path.GetFileNameWithoutExtension(path));
            return ids;
        }

        static readonly Regex Leftover = new Regex(@"^(.+?)\.md(~[^.]*)?\.tmp$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>저장하다 꺼졌을 때 남는 임시 파일(.md.tmp, 윈도우가 만드는 .md~RF….TMP)과 그 메모의 id. 글이 들어 있다.</summary>
        internal static List<KeyValuePair<string, string>> Leftovers(string dir)
        {
            var found = new List<KeyValuePair<string, string>>();
            if (!Directory.Exists(dir)) return found;
            foreach (var path in Directory.GetFiles(dir))
            {
                var match = Leftover.Match(Path.GetFileName(path));
                if (match.Success) found.Add(new KeyValuePair<string, string>(path, match.Groups[1].Value));
            }
            found.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return found;
        }

        /// <summary>빈 메모를 만든다. 마스터 키를 주면 처음부터 암호화한 파일로 만든다.</summary>
        public Note Create(DateTime now, MasterKey master = null)
        {
            Directory.CreateDirectory(NotesDir);
            var stem = now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var note = new Note { Id = FreeId(stem), Modified = now };
            if (master != null)
            {
                note.Encrypted = true;
                note.Key = LockFile.Random(32);
                note.Envelope = LockFile.Wrap(LockFile.NoteKind, master, note.Key);
            }
            Save(note);
            return note;
        }

        internal string FreeId(string stem)
        {
            var id = stem;
            for (var i = 2; Exists(id); i++) id = stem + "-" + i;
            return id;
        }

        bool Exists(string id)
        {
            foreach (var dir in new[] { NotesDir, TrashDir })
                foreach (var extension in new[] { Plain, Locked })
                    if (File.Exists(Path.Combine(dir, id + extension))) return true;
            return false;
        }

        /// <param name="text">false 면 글 파일은 건드리지 않고 모양만 저장한다.</param>
        public void Save(Note note, bool text = true)
        {
            Directory.CreateDirectory(NotesDir);
            // 잠긴 메모는 글을 모르므로 글 파일에 손대지 않고 모양만 저장한다
            if (text && !note.Sealed)
            {
                var path = PathOf(note);
                var now = note.Text;
                if (now != note.SavedText || !File.Exists(path))
                {
                    if (note.Encrypted) WriteLocked(path, note.Envelope, note.Key, now);
                    else WriteAtomic(path, Utf8.GetBytes(now));
                    note.SavedText = now;
                }
            }
            WriteAtomic(Path.Combine(NotesDir, note.Id + ".json"), ToJson(note.Meta));
        }

        /// <summary>암호화해 임시 파일에 쓰고, 그 파일을 다시 읽어 같은 글이 나올 때만 바꿔 넣는다.</summary>
        internal void WriteLocked(string path, byte[] envelope, byte[] key, string text)
        {
            var payload = Utf8.GetBytes(text);
            WriteAtomic(path, LockFile.Seal(envelope, key, payload), written => { if (!SamePayload(written, key, payload)) throw new IOException("암호화한 파일을 다시 열어 보니 글이 달랐습니다. 원래 파일은 그대로 두었습니다."); });
        }

        // 글자로 비교하면 안 된다. 반쪽만 남은 이모지는 저장할 때 다른 글자로 바뀌므로 늘 다르게 나온다
        static bool SamePayload(byte[] data, byte[] key, byte[] payload)
        {
            byte[] again;
            return LockFile.OpenBody(data, key, out again) && again.SequenceEqual(payload);
        }

        public void MoveToTrash(Note note)
        {
            if (note.HasPlainCopy) throw new IOException("이 메모는 잠그던 중에 멈춘 적이 있습니다. 잠금을 한 번 푼 뒤에 삭제해 주세요.");
            Save(note);
            Directory.CreateDirectory(TrashDir);
            // 휴지통에서 복사해 되살린 메모를 다시 지우면 같은 이름이 이미 있다. 먼저 있던 글을 덮지 않는다
            var taken = File.Exists(Path.Combine(TrashDir, note.Id + Plain)) || File.Exists(Path.Combine(TrashDir, note.Id + Locked));
            var id = taken ? FreeId(note.Id) : note.Id;
            foreach (var ext in new[] { note.Encrypted ? Locked : Plain, ".json" })
            {
                var from = Path.Combine(NotesDir, note.Id + ext);
                var to = Path.Combine(TrashDir, id + ext);
                if (File.Exists(to)) Delete(to);
                Move(from, to);
            }
        }

        internal void Delete(string path)
        {
            BeforeDisk?.Invoke("delete " + Path.GetFileName(path));
            File.Delete(path);
        }

        internal void Move(string from, string to)
        {
            BeforeDisk?.Invoke("move " + Path.GetFileName(from));
            File.Move(from, to);
        }

        public Settings LoadSettings()
        {
            var settings = ReadJson<Settings>(SettingsPath) ?? new Settings();
            settings.Normalize();
            return settings;
        }

        public void SaveSettings(Settings s)
        {
            Directory.CreateDirectory(Root);
            WriteAtomic(SettingsPath, ToJson(s));
        }

        internal static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

        internal void WriteAtomic(string path, byte[] data, Action<byte[]> verify = null)
        {
            var tmp = path + ".tmp";
            BeforeDisk?.Invoke("write " + Path.GetFileName(tmp));
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            verify?.Invoke(File.ReadAllBytes(tmp));
            BeforeDisk?.Invoke("replace " + Path.GetFileName(path));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        internal static byte[] ToJson<T>(T value)
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(ms, value);
                return ms.ToArray();
            }
        }

        // 깨진 JSON 은 기본값을 쓴다(글 파일은 그대로 남는다)
        static T ReadJson<T>(string path) where T : class
        {
            if (!File.Exists(path)) return null;
            try
            {
                using (var f = File.OpenRead(path))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(f);
            }
            catch (Exception e) when (e is System.Runtime.Serialization.SerializationException || e is FormatException || e is System.Xml.XmlException || e is InvalidCastException || e is OverflowException)
            {
                return null;
            }
        }
    }
}
