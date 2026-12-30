using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace JjokPin.Core
{
    /// <summary>GitHub 의 가장 새 공개 릴리스. 태그만 읽고, 여는 주소는 여기서 만든다(받은 주소를 그대로 열지 않는다).</summary>
    [DataContract]
    public sealed class Release
    {
        public const string Home = "https://github.com/l4lib/jjokpin";
        static readonly Regex Form = new Regex(@"^v?([0-9]{1,5})\.([0-9]{1,5})\.([0-9]{1,5})(-[0-9A-Za-z.]{1,20})?\z");

        [DataMember] string tag_name = null;

        public string Tag => tag_name;
        public string Version => tag_name.TrimStart('v');
        public string Page => Home + "/releases/tag/" + tag_name;
        public string Changes => Home + "/blob/" + tag_name + "/CHANGELOG.md";

        /// <summary>읽을 수 없는 답이면 null.</summary>
        public static Release Parse(Stream json)
        {
            try
            {
                var r = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
                return r?.tag_name != null && Form.IsMatch(r.tag_name) ? r : null;
            }
            catch (Exception e) when (NoteStore.BadJson(e)) { return null; }
        }

        /// <summary>a 가 b 보다 새 판인지. 숫자가 같으면 사전 공개판(-rc.1)이 더 옛것이다.</summary>
        public static bool Newer(string a, string b)
        {
            Match x = Form.Match(a), y = Form.Match(b);
            if (!x.Success || !y.Success) return false;
            for (var i = 1; i <= 3; i++)
            {
                int m = int.Parse(x.Groups[i].Value), n = int.Parse(y.Groups[i].Value);
                if (m != n) return m > n;
            }
            return !x.Groups[4].Success && y.Groups[4].Success;
        }

        /// <summary>서버가 200 이 아닌 답을 준 까닭.</summary>
        public static string Refused(int status) =>
            status == 407 ? "회사 네트워크(프록시)가 로그인을 요구해서 GitHub에 묻지 못했습니다."
            : status == 403 || status == 429 ? "GitHub나 회사 네트워크가 요청을 막았습니다. 짧은 시간에 여러 번 물었다면 나중에 다시 해 주세요."
            : status == 404 ? "GitHub에서 공개된 릴리스를 찾지 못했습니다."
            : "GitHub가 오류로 답했습니다(HTTP " + status + "). 나중에 다시 해 주세요.";

        /// <summary>트레이 아이콘에 올린 글과 메뉴 맨 윗줄. 윈폼은 63자까지만 받는다.</summary>
        public static string Status(string version, int notes, int hidden, bool locked)
        {
            var text = locked ? "쪽핀 · 잠김" : "쪽핀 " + version + " · 메모 " + notes + "개" + (hidden > 0 ? " (숨김 " + hidden + ")" : "");
            return text.Length <= 63 ? text : text.Substring(0, 62) + "…";
        }
    }
}
