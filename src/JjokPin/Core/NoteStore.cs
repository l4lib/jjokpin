using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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

        /// <summary>디스크에 남은 공간이 없어서 난 오류인지. ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL</summary>
        public static bool DiskFull(Exception e) => e is IOException && ((e.HResult & 0xFFFF) == 112 || (e.HResult & 0xFFFF) == 39);

        /// <summary>폴더를 만들고 실제로 쓸 수 있는지 확인한다. 쓸 수 없으면 예외.</summary>
        public void EnsureWritable()
        {
            Directory.CreateDirectory(NotesDir);
            Directory.CreateDirectory(TrashDir);
            var probe = Path.Combine(Root, ".write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }

        /// <param name="unread">주면, 다른 프로그램이 쓰고 있는 등으로 읽지 못한 메모는 건너뛰고 파일 이름을 여기에 넣는다. 없으면 예외.</param>
        public List<Note> LoadAll(List<string> unread = null)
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
                try
                {
                    var note = new Note { Id = id, Encrypted = locked.Contains(id) };
                    var path = PathOf(note);
                    if (note.Encrypted) note.HasPlainCopy = plain.Contains(id);
                    else
                    {
                        var data = File.ReadAllBytes(path);
                        var text = Decode(data);
                        note.ReadOnly = text == null;
                        note.Text = note.SavedText = NormalizeNewlines(text ?? Utf8.GetString(data).Replace('\0', '\uFFFD'));
                    }
                    note.Modified = File.GetLastWriteTime(path);
                    note.Unwritable = Protected(path);
                    var look = Path.Combine(NotesDir, id + ".json");
                    note.Meta = ReadJson<NoteMeta>(look) ?? new NoteMeta();
                    if (note.Encrypted) broken.Remove(look); // 잠긴 메모의 것은 깨졌어도 따로 남기지 않는다. 제목이 읽히는 채로 남을 수 있다
                    if (!note.Encrypted) note.Title = NoteMeta.CleanTitle(note.Meta.Title);
                    note.Meta.Title = null; // 잠긴 메모의 제목은 잠긴 파일 안의 것만 믿는다
                    list.Add(note);
                }
                catch (Exception e) when (unread != null && (e is IOException || e is UnauthorizedAccessException)) { unread.Add(id + (locked.Contains(id) ? Locked : Plain)); }
            }
            return list;
        }

        // ── 글자 형식 ──

        /// <summary>.md 의 글. UTF-8 이 아니면 옛 한글 메모장의 형식(CP949)으로 읽어 보되, 되돌려 쓴 바이트가 원본과 똑같을 때만 믿는다. 모르는 형식이면 null.</summary>
        internal static string Decode(byte[] data)
        {
            var text = DecodeUtf8(data);
            if (text == null && Marked(data) != null) return null; // 형식 표시(BOM)가 있는데 그 형식이 아니면 깨진 파일이다
            if (text == null)
                try
                {
                    var korean = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                    text = korean.GetString(data);
                    if (!korean.GetBytes(text).SequenceEqual(data)) return null;
                }
                catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { return null; }
            return text.IndexOf('\0') >= 0 ? null : text; // 0 이 든 글은 창이 뒤를 잘라 보인다
        }

        // 모두 틀린 바이트에서 예외를 낸다. UTF-32 의 표시는 UTF-16 의 표시로 시작하므로 먼저 본다.
        // StreamReader 에 맡기면 안 된다. 표시를 보면 틀린 바이트를 조용히 "�" 로 바꿔 읽는다
        static readonly Encoding[] MarkedEncodings =
        {
            new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
            new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true), new UTF8Encoding(true, true),
        };

        /// <summary>파일 첫머리의 형식 표시(BOM)가 가리키는 형식. 표시가 없으면 null.</summary>
        static Encoding Marked(byte[] data) => MarkedEncodings.FirstOrDefault(e => data.Take(e.GetPreamble().Length).SequenceEqual(e.GetPreamble()));

        /// <summary>UTF-8(또는 BOM 이 있는 유니코드) 글. 한 바이트라도 맞지 않으면 null.</summary>
        internal static string DecodeUtf8(byte[] data)
        {
            var marked = Marked(data);
            var skip = marked == null ? 0 : marked.GetPreamble().Length;
            try { return (marked ?? new UTF8Encoding(false, true)).GetString(data, skip, data.Length - skip); }
            catch (ArgumentException) { return null; } // DecoderFallbackException 포함
        }

        /// <summary>저장하다 남은 임시 파일의 글. 끝에 남은 반쪽 글자는 뺀다. 전원이 끊겨 0 으로만 채워진 파일은 빈 글로 본다. 읽을 수 없으면 null.</summary>
        internal static string DecodeLeftover(byte[] data) => data.All(b => b == 0) ? "" : DecodeUtf8(data.Take(WholeLength(data)).ToArray());

        /// <summary>쓰다가 끊긴 파일에서 끝에 남은 반쪽 글자를 뺀 길이. 반쪽 글자가 없으면 원래 길이.</summary>
        internal static int WholeLength(byte[] data)
        {
            if (Marked(data) is Encoding marked && !(marked is UTF8Encoding)) return data.Length; // 쪽핀은 UTF-8 로만 쓴다
            for (var back = 1; back <= 3 && back <= data.Length; back++)
            {
                var b = data[data.Length - back];
                if (b < 0x80) break;
                if (b < 0xC0) continue; // 글자의 뒷부분
                return back < (b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : 2) ? data.Length - back : data.Length;
            }
            return data.Length;
        }

        // ── 저장하다 꺼졌을 때 ──

        readonly HashSet<string> writing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 저장하다 꺼져 남은 임시 파일의 글을 살린다. 지금 메모에 다 들어 있는 글이면 지우고, 다르면 따로 메모로 만든다.
        /// 잠긴 메모의 것은 암호를 넣을 때 Vault 가 정리하므로 두고, 전체 잠금에서는 부르지 않는다. 따로 만든 메모 수를 돌려준다.
        /// </summary>
        public int Rescue()
        {
            var rescued = 0;
            foreach (var left in Leftovers(NotesDir))
                try { if (RescueOne(left.Key, left.Value)) rescued++; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // 파일은 그대로 있다. 다음에 다시 한다
            return rescued;
        }

        bool RescueOne(string path, string id)
        {
            if (File.Exists(Path.Combine(NotesDir, id + Locked))) return false;
            var data = File.ReadAllBytes(path);
            var length = WholeLength(data);
            var there = DecodeLeftover(data);
            if (there == null) return false;
            var plain = Path.Combine(NotesDir, id + Plain);
            var exists = File.Exists(plain);
            var text = exists ? Decode(File.ReadAllBytes(plain)) : "";
            if (there.Length == 0 || text != null && NormalizeNewlines(text).StartsWith(NormalizeNewlines(there), StringComparison.Ordinal)) { Delete(path); return false; }
            if (length < data.Length) using (var f = new FileStream(path, FileMode.Open, FileAccess.Write)) f.SetLength(length);
            if (!exists) { Move(path, plain); return true; }
            var other = FreeId(id);
            var look = ReadJson<NoteMeta>(Path.Combine(NotesDir, id + ".json")) ?? new NoteMeta();
            // 원래 메모와 꼭 겹치면 못 알아보므로 조금 비켜 놓고, 숨긴 메모였어도 보여 준다
            if (look.X != int.MinValue && look.Y != int.MinValue) { look.X += 28; look.Y += 28; }
            look.Hidden = false;
            look.Title = null; // 제목이 같으면 어느 쪽인지 모른다
            Move(path, Path.Combine(NotesDir, other + Plain));
            WriteAtomic(Path.Combine(NotesDir, other + ".json"), ToJson(look));
            return true;
        }

        // 지난번에 남은 .md.tmp 에 이번에 쓸 글에 없는 글이 있으면 덮지 않고 이름을 바꿔 둔다. 다음에 켤 때 Rescue 가 살린다
        void KeepLeftover(string tmp, byte[] data)
        {
            if (!tmp.EndsWith(Plain + ".tmp", StringComparison.OrdinalIgnoreCase) || writing.Contains(tmp) || !File.Exists(tmp)) return;
            var there = DecodeLeftover(File.ReadAllBytes(tmp));
            if (there != null && Utf8.GetString(data).StartsWith(there, StringComparison.Ordinal)) return;
            Move(tmp, FreeLeftover(tmp.Substring(0, tmp.Length - ".tmp".Length)));
        }

        // "….md" 의 임시 파일로 알아볼 수 있으면서 아직 없는 이름
        static string FreeLeftover(string plain)
        {
            var n = 1;
            while (File.Exists(plain + "~" + n + ".tmp")) n++;
            return plain + "~" + n + ".tmp";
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

        /// <summary>빈 메모를 만들어 저장한다.</summary>
        public Note Create(DateTime now, MasterKey master = null)
        {
            var note = New(now, master);
            Save(note);
            return note;
        }

        /// <summary>빈 메모를 만든다. 파일은 저장할 때 생긴다. 마스터 키를 주면 처음부터 암호화한 파일로 저장한다.</summary>
        public Note New(DateTime now, MasterKey master = null)
        {
            var stem = now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var note = new Note { Id = FreeId(stem), Modified = now };
            given.Add(note.Id);
            if (master != null)
            {
                note.Encrypted = true;
                note.Key = LockFile.Random(32);
                note.Envelope = LockFile.Wrap(LockFile.NoteKind, master, note.Key);
            }
            return note;
        }

        // 이번에 켠 뒤 새 메모에 준 이름. 아직 저장하지 못한 메모끼리 이름이 겹치지 않게 한다
        readonly HashSet<string> given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal string FreeId(string stem)
        {
            var id = stem;
            for (var i = 2; Exists(id); i++) id = stem + "-" + i;
            return id;
        }

        bool Exists(string id)
        {
            if (given.Contains(id)) return true;
            foreach (var dir in new[] { NotesDir, TrashDir })
                foreach (var extension in new[] { Plain, Locked })
                    if (File.Exists(Path.Combine(dir, id + extension))) return true;
            return false;
        }

        /// <param name="text">false 면 글 파일은 건드리지 않고 모양만 저장한다.</param>
        public void Save(Note note, bool text = true)
        {
            Directory.CreateDirectory(NotesDir);
            string blank = null; // 이번에 새로 만든 빈 글 파일
            // 잠긴 메모는 글을 모르므로 글 파일에 손대지 않고 모양만 저장한다
            if (text && !note.Sealed && !note.ReadOnly)
            {
                var path = PathOf(note);
                var now = note.Text;
                if (now != note.SavedText || note.Encrypted && note.Title != note.SavedTitle || !File.Exists(path))
                {
                    if (now.Length == 0 && !File.Exists(path)) blank = path;
                    try
                    {
                        if (note.Encrypted) WriteLocked(path, note.Envelope, note.Key, Pack(now, note.Title));
                        else WriteAtomic(path, Utf8.GetBytes(now));
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { note.Unwritable = e is UnauthorizedAccessException || Protected(path); throw; }
                    note.SavedText = now;
                    note.SavedTitle = note.Title;
                }
                note.Unwritable = Protected(path);
            }
            var look = Path.Combine(NotesDir, note.Id + ".json");
            note.Meta.Title = note.Encrypted ? null : note.Title;
            try { WriteAtomic(look, ToJson(note.Meta)); }
            catch (Exception e) when (blank != null && (e is IOException || e is UnauthorizedAccessException))
            {
                // 디스크가 꽉 차 새 메모를 다 만들지 못했다. 빈 파일을 남기면 다음에 켤 때 빈 메모가 하나 더 보인다
                try { Delete(blank); if (!File.Exists(look)) Delete(look + ".tmp"); }
                catch (Exception again) when (again is IOException || again is UnauthorizedAccessException) { }
                throw;
            }
        }

        // ── 따로 정한 제목 ──

        // 잠긴 파일에는 글 뒤에 제목을 붙여 함께 암호화한다. 글에는 0 이 들 수 없어 섞이지 않고, 제목이 없으면 예전과 같은 파일이다
        const string TitleMark = "\0쪽핀 제목\0";

        internal static string Pack(string text, string title) => title == null ? text : text + TitleMark + title;

        internal static string Unpack(byte[] payload, out string title)
        {
            var all = Utf8.GetString(payload);
            var at = all.LastIndexOf(TitleMark, StringComparison.Ordinal);
            title = at < 0 ? null : NoteMeta.CleanTitle(all.Substring(at + TitleMark.Length));
            return at < 0 ? all : all.Substring(0, at);
        }

        internal string TitleIn(string dir, string id) => NoteMeta.CleanTitle(ReadJson<NoteMeta>(Path.Combine(dir, id + ".json"))?.Title);

        static readonly Regex LookFile = new Regex(@"^(.+?)\.json(?:(?:~.*)?\.tmp|\.broken\d*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>고른 메모의 모양 파일에서 제목을 지운다. 저장하다 남은 임시 파일과 읽지 못해 따로 둔 파일에 제목이 있으면 그 파일을 지운다.</summary>
        internal void HideTitles(string dir, Func<string, bool> which)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var path in Directory.GetFiles(dir))
            {
                var match = LookFile.Match(Path.GetFileName(path));
                if (!match.Success || !which(match.Groups[1].Value)) continue;
                if (Utf8.GetString(File.ReadAllBytes(path)).IndexOf("\"Title\"", StringComparison.Ordinal) < 0) continue;
                var look = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? ReadJson<NoteMeta>(path) : null;
                if (look == null) { Delete(path); continue; }
                look.Title = null;
                broken.Remove(path); // 끝이 잘린 파일이어도 따로 남기지 않는다. 제목이 읽히는 채로 남는다
                WriteAtomic(path, ToJson(look));
            }
        }

        // 파일이 읽기 전용으로 표시되어 있는지
        static bool Protected(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        /// <summary>암호화해 임시 파일에 쓰고, 그 파일을 다시 읽어 같은 글이 나올 때만 바꿔 넣는다.</summary>
        /// <param name="create">새 파일이어야 한다. 그사이 같은 이름의 파일이 생겼으면 덮지 않고 예외.</param>
        internal void WriteLocked(string path, byte[] envelope, byte[] key, string text, bool create = false)
        {
            var payload = Utf8.GetBytes(text);
            WriteAtomic(path, LockFile.Seal(envelope, key, payload), written => { if (!SamePayload(written, key, payload)) throw new IOException("암호화한 파일을 다시 열어 보니 글이 달랐습니다. 원래 파일은 그대로 두었습니다."); }, create);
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
            try { Save(note); }
            catch (IOException e) when (DiskFull(e))
            {
                // 옮기는 데는 새 공간이 들지 않는다. 지금 글과 제목이 파일에 다 있으면 모양만 옛것인 채로 옮긴다
                var path = PathOf(note);
                var exists = File.Exists(path);
                if (exists ? !note.Sealed && (note.Text != note.SavedText || note.Title != (note.Encrypted ? note.SavedTitle : TitleIn(NotesDir, note.Id)))
                    : note.Sealed || note.Text.Trim().Length > 0 || note.Title != null) throw;
                // 이 메모를 쓰다 실패한 임시 파일. 두면 지운 글이 다음에 켤 때 되살아날 수 있다
                foreach (var tmp in new[] { path + ".tmp", Path.Combine(NotesDir, note.Id + ".json.tmp") })
                    if (writing.Contains(tmp)) Delete(tmp);
                if (!exists) return; // 저장한 적 없는 빈 메모라 휴지통에 옮길 것이 없다
            }
            Directory.CreateDirectory(TrashDir);
            // 휴지통에서 복사해 되살린 메모를 다시 지우면 같은 이름이 이미 있다. 먼저 있던 글을 덮지 않는다
            var taken = File.Exists(Path.Combine(TrashDir, note.Id + Plain)) || File.Exists(Path.Combine(TrashDir, note.Id + Locked));
            var id = taken ? FreeId(note.Id) : note.Id;
            foreach (var ext in new[] { note.Encrypted ? Locked : Plain, ".json" })
            {
                var from = Path.Combine(NotesDir, note.Id + ext);
                var to = Path.Combine(TrashDir, id + ext);
                if (File.Exists(to)) Delete(to);
                if (ext != ".json" || File.Exists(from)) Move(from, to); // 디스크가 꽉 차 모양은 저장하지 못했을 수 있다
            }
            // 이 메모의 임시 파일도 함께 옮긴다. 두면 다음에 켤 때 지운 글이 메모로 되살아난다
            foreach (var left in Leftovers(NotesDir).Where(l => string.Equals(l.Value, note.Id, StringComparison.OrdinalIgnoreCase)))
                try { Move(left.Key, FreeLeftover(Path.Combine(TrashDir, id + Plain))); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // 메모는 이미 옮겼다. 글이 다시 보일 뿐 사라지지 않는다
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
            var settings = ReadJson<Settings>(SettingsPath, true)
                ?? new Settings { HideFromCapture = File.Exists(SettingsPath), AppLocked = File.Exists(SettingsPath), Unread = File.Exists(SettingsPath) }; // 읽지 못했으면 켜 두었는지 알 수 없으니 가리는 쪽으로
            settings.Normalize();
            return settings;
        }

        public void SaveSettings(Settings s)
        {
            Directory.CreateDirectory(Root);
            WriteAtomic(SettingsPath, ToJson(s));
        }

        internal static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

        internal void WriteAtomic(string path, byte[] data, Action<byte[]> verify = null, bool create = false)
        {
            var tmp = path + ".tmp";
            KeepLeftover(tmp, data);
            KeepBroken(path);
            BeforeDisk?.Invoke("write " + Path.GetFileName(tmp));
            writing.Add(tmp); // 이번에 켠 뒤 쓰다 실패한 것은 글이 메모리에 있으므로 덮어도 된다
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            verify?.Invoke(File.ReadAllBytes(tmp));
            BeforeDisk?.Invoke("replace " + Path.GetFileName(path));
            if (!create && File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
            writing.Remove(tmp);
        }

        internal static byte[] ToJson<T>(T value)
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(ms, value);
                return ms.ToArray();
            }
        }

        // 읽지 못한 .json. 처음 새로 쓸 때 원본을 덮지 않고 이름을 바꿔 남긴다
        readonly HashSet<string> broken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void KeepBroken(string path)
        {
            if (!broken.Contains(path)) return;
            var n = 1;
            while (File.Exists(path + ".broken" + n)) n++;
            if (File.Exists(path)) Move(path, path + ".broken" + n);
            broken.Remove(path);
        }

        internal static bool BadJson(Exception e) =>
            e is System.Runtime.Serialization.SerializationException || e is FormatException || e is System.Xml.XmlException || e is InvalidCastException || e is OverflowException
            || e is IndexOutOfRangeException // 엉뚱한 자리의 ]
            || e is TargetInvocationException && e.InnerException != null && BadJson(e.InnerException); // .NET 대체품(wine-mono)은 감싸서 낸다

        // 깨진 JSON 은 기본값을 쓴다(글 파일은 그대로 남는다)
        // 값 하나가 끝난 자리에서 잘린 파일은 오류 없이 읽히고, 뒤의 항목만 말없이 기본값이 된다. 끝이 } 로 닫히지 않았으면 읽은 값은 쓰되 원본을 남긴다
        /// <param name="whole">끝이 } 로 닫히지 않았으면 읽은 값도 쓰지 않는다.</param>
        T ReadJson<T>(string path, bool whole = false) where T : class
        {
            if (!File.Exists(path)) return null;
            try
            {
                var closed = File.ReadAllText(path).TrimEnd().EndsWith("}", StringComparison.Ordinal);
                if (whole && !closed) throw new FormatException();
                using (var f = File.OpenRead(path))
                {
                    var value = (T)new DataContractJsonSerializer(typeof(T)).ReadObject(f);
                    if (closed) broken.Remove(path); else broken.Add(path);
                    return value;
                }
            }
            catch (Exception e) when (BadJson(e))
            {
                broken.Add(path);
                return null;
            }
        }
    }
}
