using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace JjokPin.Core
{
    /// <summary>JjokPinData 폴더의 읽기·쓰기. 저장은 임시 파일에 쓴 뒤 교체해 중간에 꺼져도 이전 내용이 남는다.</summary>
    public sealed class NoteStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public string Root { get; }
        string NotesDir => Path.Combine(Root, "notes");
        string TrashDir => Path.Combine(Root, "trash");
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
            var files = Directory.GetFiles(NotesDir, "*.md");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (var md in files)
            {
                // 확장자가 .md 로 시작하는 다른 파일(.mdx 등)이 섞이지 않게 한다
                if (!md.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
                var note = new Note { Id = Path.GetFileNameWithoutExtension(md) };
                note.Text = NormalizeNewlines(File.ReadAllText(md, Utf8));
                note.SavedText = note.Text;
                note.Modified = File.GetLastWriteTime(md);
                note.Meta = ReadJson<NoteMeta>(Path.Combine(NotesDir, note.Id + ".json")) ?? new NoteMeta();
                list.Add(note);
            }
            return list;
        }

        public Note Create(DateTime now)
        {
            Directory.CreateDirectory(NotesDir);
            var stem = now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var id = stem;
            for (var i = 2; Exists(id); i++) id = stem + "-" + i;
            var note = new Note { Id = id, Modified = now };
            Save(note);
            return note;
        }

        bool Exists(string id) =>
            File.Exists(Path.Combine(NotesDir, id + ".md")) || File.Exists(Path.Combine(TrashDir, id + ".md"));

        public void Save(Note note)
        {
            Directory.CreateDirectory(NotesDir);
            var md = Path.Combine(NotesDir, note.Id + ".md");
            var text = note.Text;
            if (text != note.SavedText || !File.Exists(md))
            {
                WriteAtomic(md, Utf8.GetBytes(text));
                note.SavedText = text;
            }
            WriteAtomic(Path.Combine(NotesDir, note.Id + ".json"), ToJson(note.Meta));
        }

        public void MoveToTrash(Note note)
        {
            Save(note);
            Directory.CreateDirectory(TrashDir);
            foreach (var ext in new[] { ".md", ".json" })
            {
                var from = Path.Combine(NotesDir, note.Id + ext);
                var to = Path.Combine(TrashDir, note.Id + ext);
                if (File.Exists(to)) File.Delete(to);
                File.Move(from, to);
            }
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

        static string NormalizeNewlines(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

        static void WriteAtomic(string path, byte[] data)
        {
            var tmp = path + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static byte[] ToJson<T>(T value)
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
