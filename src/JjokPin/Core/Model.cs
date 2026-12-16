using System.Runtime.Serialization;

namespace JjokPin.Core
{
    /// <summary>메모 한 장의 모양 정보(id.json). 글은 id.md 에 따로 둔다.</summary>
    [DataContract]
    public sealed class NoteMeta
    {
        public const double MinOpacity = 0.4;
        public const float MinFont = 8f, MaxFont = 36f, DefaultFont = 12.75f; // 본문 17px
        
        public const int MinWidth = 180, MinHeight = 120;

        [DataMember] public int Color;
        [DataMember] public int X = int.MinValue; // MinValue = 아직 위치 없음
        [DataMember] public int Y = int.MinValue;
        [DataMember] public int Width = 340;
        [DataMember] public int Height = 300;
        [DataMember] public double Opacity = 1.0;
        [DataMember] public float FontSize = DefaultFont;
        [DataMember] public bool TopMost;
        [DataMember] public bool Hidden;

        // DataContractJsonSerializer 는 생성자를 건너뛰므로, 빠진 항목이 0이 되지 않게 기본값을 다시 넣는다
        [OnDeserializing]
        void Defaults(StreamingContext c)
        {
            X = int.MinValue; Y = int.MinValue; Width = 340; Height = 300;
            Opacity = 1.0; FontSize = DefaultFont;
        }

        public void Normalize(int colorCount)
        {
            if (Color < 0 || Color >= colorCount) Color = 0;
            if (!(Opacity >= MinOpacity && Opacity <= 1.0)) Opacity = Opacity < MinOpacity ? MinOpacity : 1.0;
            if (!(FontSize >= MinFont && FontSize <= MaxFont)) FontSize = FontSize < MinFont ? MinFont : FontSize > MaxFont ? MaxFont : DefaultFont;
            if (Width < MinWidth) Width = MinWidth;
            if (Height < MinHeight) Height = MinHeight;
        }
    }

    public sealed class Note
    {
        public string Id;
        public string Text = "";
        /// <summary>디스크에 있다고 알고 있는 글. 같으면 .md 를 다시 쓰지 않아 다른 편집기로 고친 내용을 덮지 않는다.</summary>
        internal string SavedText;
        public NoteMeta Meta = new NoteMeta();
        /// <summary>글을 마지막으로 고친 때(.md 파일 시각).</summary>
        public System.DateTime Modified;
    }

    [DataContract]
    public sealed class Settings
    {
        public const string LightTheme = "light", DarkTheme = "dark";

        [DataMember] public string Hotkey = "Ctrl+Alt+N";
        [DataMember] public string Theme = LightTheme;
        public const string DefaultFontFamily = "Malgun Gothic";
        /// <summary>모든 메모 글의 글꼴.</summary>
        [DataMember] public string FontFamily = DefaultFontFamily;
        /// <summary>새 메모의 글자 크기. 이미 있는 메모는 각자 크기를 지닌다.</summary>
        [DataMember] public float FontSize = NoteMeta.DefaultFont;

        [OnDeserializing]
        void Defaults(StreamingContext c)
        {
            Hotkey = "Ctrl+Alt+N"; Theme = LightTheme; FontFamily = DefaultFontFamily; FontSize = NoteMeta.DefaultFont;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = DefaultFontFamily;
            if (!(FontSize >= NoteMeta.MinFont && FontSize <= NoteMeta.MaxFont)) FontSize = NoteMeta.DefaultFont;
        }
    }
}
