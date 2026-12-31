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
        /// <summary>Width 와 Height 를 잰 화면 배율(100% = 96). 0 이면 이 값이 없던 판에서 만든 것이라 배율을 모른다.</summary>
        [DataMember(EmitDefaultValue = false)] public int Dpi;
        [DataMember] public double Opacity = 1.0;
        [DataMember] public float FontSize = DefaultFont;
        [DataMember] public bool TopMost;
        [DataMember] public bool Hidden;
        /// <summary>잠긴 메모를 구별하는 별명. 이 파일(.json)에 그대로 남으므로 암호화되지 않는다.</summary>
        [DataMember(EmitDefaultValue = false)] public string Alias;

        /// <summary>따로 정한 제목. 저장할 때 Note.Title 을 옮겨 적는다. 잠긴 메모의 제목은 여기 두지 않고 글과 함께 암호화한다.</summary>
        [DataMember(EmitDefaultValue = false)] public string Title;

        public const int MaxAlias = 30, MaxTitle = 60;

        // DataContractJsonSerializer 는 생성자를 건너뛰므로, 빠진 항목이 0이 되지 않게 기본값을 다시 넣는다
        [OnDeserializing]
        void Defaults(StreamingContext c)
        {
            X = int.MinValue; Y = int.MinValue; Width = 340; Height = 300;
            Opacity = 1.0; FontSize = DefaultFont;
        }

        public static string CleanAlias(string s) => Clean(s, MaxAlias);

        public static string CleanTitle(string s) => Clean(s, MaxTitle);

        static string Clean(string s, int max)
        {
            s = System.Text.RegularExpressions.Regex.Replace((s ?? "").Replace("\0", ""), @"\s+", " ").Trim();
            return s.Length == 0 ? null : s.Length <= max ? s : s.Substring(0, char.IsHighSurrogate(s[max - 1]) ? max - 1 : max);
        }

        /// <summary>한 칸 크거나 작은 글자 크기. 기본 크기를 건너뛰지 않고 한 번 멈춘다(위쪽 바에 100% 로 보이는 크기).</summary>
        public static float StepFont(float size, int by, float normal)
        {
            var next = System.Math.Max(MinFont, System.Math.Min(MaxFont, size + by));
            return (size - normal) * (next - normal) < 0 ? normal : next;
        }

        /// <summary>투명도를 메뉴에 있는 값(40, 50 … 100%)으로 <paramref name="by"/>칸 옮긴다. 양끝에서 멈춘다.</summary>
        public static double StepOpacity(double now, int by)
        {
            var percent = (int)System.Math.Round(now * 100);
            var next = by > 0 ? (percent / 10 + by) * 10 : ((percent + 9) / 10 + by) * 10;
            return System.Math.Max((int)(MinOpacity * 100), System.Math.Min(100, next)) / 100.0;
        }

        /// <summary>기본 크기에 견준 글자 크기(%).</summary>
        public static int Zoom(float size, float normal) => (int)System.Math.Round(size * 100.0 / normal);

        /// <summary>
        /// 지금 화면 배율에 맞게 크기를 바꾼다. 바꿨으면 true. 전의 배율을 모르면 크기도 배율도 그대로 둔다.
        /// 다른 배율에서 만든 크기에 지금 배율을 적으면 원래 배율로 돌아갔을 때 창이 작아지거나 커진다. 사용자가 크기를 바꾸면 그때 적는다.
        /// </summary>
        public bool FitDpi(int now)
        {
            var was = Dpi;
            var known = was >= 48 && was <= 960; // 손으로 고쳐 망가진 값은 모르는 것으로 본다
            Dpi = known ? now : 0;
            if (!known || was == now) return false;
            Width = (int)System.Math.Min(short.MaxValue, System.Math.Round((double)Width * now / was));
            Height = (int)System.Math.Min(short.MaxValue, System.Math.Round((double)Height * now / was));
            return true;
        }

        public void Normalize(int colorCount)
        {
            if (Color < 0 || Color >= colorCount) Color = 0;
            if (!(Opacity >= MinOpacity && Opacity <= 1.0)) Opacity = Opacity < MinOpacity ? MinOpacity : 1.0;
            if (!(FontSize >= MinFont && FontSize <= MaxFont)) FontSize = FontSize < MinFont ? MinFont : FontSize > MaxFont ? MaxFont : DefaultFont;
            if (Width < MinWidth) Width = MinWidth;
            if (Height < MinHeight) Height = MinHeight;
            Alias = CleanAlias(Alias);
        }
    }

    public sealed class Note
    {
        /// <summary>디스크에 암호화한 파일(.locked)로 있는 메모.</summary>
        public bool Encrypted { get; internal set; }
        /// <summary>암호화했고 지금 잠겨 있다. 글(Text)은 비어 있으며, 저장해도 글 파일은 건드리지 않는다.</summary>
        public bool Sealed => Encrypted && Key == null;
        /// <summary>잠그거나 푸는 도중에 꺼져 .md 와 .locked 가 함께 남아 있다. 암호를 넣으면 비교해서 정리한다.</summary>
        public bool HasPlainCopy { get; internal set; }
        /// <summary>잠금을 푼 동안에만 있는 이 메모의 키. 마스터 암호나 다른 메모의 키가 아니다.</summary>
        internal byte[] Key, Envelope;

        /// <summary>글자 형식을 알 수 없는 .md. 보이는 글이 실제와 다를 수 있어 고치지 못하게 하고, 글 파일에 손대지 않는다.</summary>
        public bool ReadOnly { get; internal set; }

        /// <summary>파일이 읽기 전용이거나 권한이 없어 고친 글이 저장되지 않는다. 저장할 때마다 다시 본다.</summary>
        public bool Unwritable { get; internal set; }

        public string Id;
        public string Text = "";
        /// <summary>디스크에 있다고 알고 있는 글. 같으면 .md 를 다시 쓰지 않아 다른 편집기로 고친 내용을 덮지 않는다.</summary>
        internal string SavedText;
        public NoteMeta Meta = new NoteMeta();
        /// <summary>따로 정한 제목. 없으면 null 이고 첫 줄이 제목이다. 잠겨 있는 동안에는 글처럼 메모리에도 없다.</summary>
        public string Title;
        internal string SavedTitle; // 잠긴 파일에 있다고 알고 있는 제목
        /// <summary>글을 마지막으로 고친 때(.md 파일 시각).</summary>
        public System.DateTime Modified;
    }

    [DataContract]
    public sealed class Settings
    {
        public const string LightTheme = "light", DarkTheme = "dark";

        [DataMember] public string Hotkey = "Ctrl+Alt+N";
        // 1.1.0 에는 없던 항목. 비어 있으면 단축키가 없다. 파일에는 정한 것만 적는다
        [DataMember(EmitDefaultValue = false)] public string HotkeyShowAll, HotkeyHideAll, HotkeyPinAll, HotkeyList, HotkeyLock;

        public static readonly string[] HotkeyNames = { "새 메모", "모두 보이기", "모두 숨기기", "모두 위에 고정", "노트 목록", "쪽핀 잠그기" };

        /// <summary>HotkeyNames 와 같은 순서. 없으면 빈 글.</summary>
        public string[] Hotkeys
        {
            get => System.Array.ConvertAll(new[] { Hotkey, HotkeyShowAll, HotkeyHideAll, HotkeyPinAll, HotkeyList, HotkeyLock }, k => k ?? "");
            set
            {
                Hotkey = value[0]; // 1.1.0 도 읽는 항목이라 지웠어도 빈 글로 남긴다
                var rest = System.Array.ConvertAll(value, k => string.IsNullOrEmpty(k) ? null : k);
                HotkeyShowAll = rest[1]; HotkeyHideAll = rest[2]; HotkeyPinAll = rest[3]; HotkeyList = rest[4]; HotkeyLock = rest[5];
            }
        }

        [DataMember] public string Theme = LightTheme;
        public const string DefaultFontFamily = "Malgun Gothic";
        /// <summary>모든 메모 글의 글꼴.</summary>
        [DataMember] public string FontFamily = DefaultFontFamily;
        /// <summary>새 메모의 글자 크기. 이미 있는 메모는 각자 크기를 지닌다.</summary>
        [DataMember] public float FontSize = NoteMeta.DefaultFont;

        /// <summary>잠금을 푼 메모를 쓰지 않을 때 다시 잠그기까지의 시간(분).</summary>
        public static readonly int[] AutoLockChoices = { 1, 5, 15 };
        public const int DefaultAutoLock = 5;
        [DataMember] public int AutoLockMinutes = DefaultAutoLock;
        /// <summary>잠금을 푼 메모를 화면 캡처와 화면 공유에서 가린다(윈도우 10 2004 이상).</summary>
        [DataMember] public bool HideFromCapture;

        /// <summary>쪽핀을 잠근 채다. 끄거나 강제로 끝나도 다음에 잠긴 채 시작한다.</summary>
        [DataMember(EmitDefaultValue = false)] public bool AppLocked;
        /// <summary>자동으로 잠글 때 쪽핀도 함께 잠근다.</summary>
        [DataMember(EmitDefaultValue = false)] public bool AutoLockApp;
        /// <summary>쪽핀 잠금은 화면만 가린다고 이미 알렸다.</summary>
        [DataMember(EmitDefaultValue = false)] public bool AppLockTold;

        /// <summary>파일이 깨져 읽지 못하고 처음 설정으로 시작했다. 파일에는 적지 않는다.</summary>
        public bool Unread;

        [OnDeserializing]
        void Defaults(StreamingContext c)
        {
            AutoLockMinutes = DefaultAutoLock;
            Hotkey = "Ctrl+Alt+N"; Theme = LightTheme; FontFamily = DefaultFontFamily; FontSize = NoteMeta.DefaultFont;
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(FontFamily)) FontFamily = DefaultFontFamily;
            if (!(FontSize >= NoteMeta.MinFont && FontSize <= NoteMeta.MaxFont)) FontSize = NoteMeta.DefaultFont;
            if (System.Array.IndexOf(AutoLockChoices, AutoLockMinutes) < 0) AutoLockMinutes = DefaultAutoLock;
        }
    }
}
