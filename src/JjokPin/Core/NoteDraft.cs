using System;

namespace JjokPin.Core
{
    /// <summary>
    /// 창에 적힌 글을 메모로 옮기는 단 하나의 길. 규칙: 메모의 글을 불러온 적이 없거나, 불러온 뒤 메모가 따로 바뀐 창의 글은
    /// 받지 않는다. 디스크에는 늘 메모의 글(Note.Text)만 저장하므로, 비어 있는 창이 메모를 덮을 수 없다.
    /// </summary>
    public sealed class NoteDraft
    {
        readonly Note note;
        string known;  // 창에 마지막으로 불러왔거나 창에서 받은 메모의 글. 불러오지 않았으면 null
        string window; // 그때 창에 있던 글

        readonly Func<Note, bool> shut;

        /// <param name="shut">글을 보이지 않을 메모인지. 그런 메모의 창은 불러온 것으로 치지 않는다.</param>
        public NoteDraft(Note note, Func<Note, bool> shut) { this.note = note; this.shut = shut; }

        /// <summary>창이 지금 메모의 글을 담고 있다.</summary>
        public bool Loaded => !note.Sealed && known != null && known == note.Text;

        /// <summary>창을 채우기 전에 부른다. Load 할 때까지 창의 글을 받지 않는다.</summary>
        public void Unload() { known = window = null; }

        /// <summary>창에 메모의 글을 넣은 뒤 부른다.</summary>
        /// <param name="shown">넣고 나서 창에서 다시 읽은 글. 창이 담지 못하는 글자가 있으면 메모의 글과 다를 수 있다.</param>
        public void Load(string shown)
        {
            known = shut(note) ? null : note.Text;
            window = shown;
        }

        /// <summary>창에서 고친 글을 메모로 옮긴다. 옮겼으면 true.</summary>
        public bool Take(string shown)
        {
            if (!Loaded || note.ReadOnly || shown == window) return false;
            window = shown;
            var text = shown.Replace('\v', '\n').Replace("\n", "\r\n");
            if (text == note.Text) return false;
            note.Text = known = text;
            note.Modified = DateTime.Now;
            return true;
        }

        /// <summary>저장한 뒤 메모를 잠근다(아직 암호화하지 못한 메모는 창만 가린다). 저장하지 못하면 글을 잃지 않게 열어 두고 false. 잠근 뒤에는 창을 비워야 한다.</summary>
        public bool Seal(string shown, Func<bool> save, Vault vault)
        {
            Take(shown);
            if (!save()) return false;
            vault.Close(note);
            Unload();
            return true;
        }
    }
}
