using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>쪽핀이 네트워크를 쓰는 단 한 곳. 사람이 ‘업데이트 확인’ 단추를 누를 때만 부른다. 내려받거나 바꾸지 않는다.</summary>
    static class UpdateCheck
    {
        const int Wait = 10000, MaxAnswer = 1 << 20;
        /// <summary>시험에서만 바꾼다.</summary>
        public static string Address = "https://api.github.com/repos/l4lib/jjokpin/releases/latest";

        /// <summary>지금 버전(1.2.0). 뒤에 붙는 커밋 번호는 뺀다.</summary>
        public static readonly string Current =
            (typeof(UpdateCheck).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

        /// <summary>한 번 묻는다. 릴리스나, 묻지 못한 까닭을 준다.</summary>
        public static Task<(Release Found, string Failed)> Ask() => Task.Run(() =>
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(Address);
                request.UserAgent = "JjokPin"; // GitHub 가 요구하는 이름. 버전이나 PC 정보는 보내지 않는다
                request.Accept = "application/vnd.github+json";
                request.Timeout = request.ReadWriteTimeout = Wait;
                request.MaximumAutomaticRedirections = 3;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var body = response.GetResponseStream())
                {
                    if (response.ResponseUri.Host != request.RequestUri.Host || response.ResponseUri.Scheme != request.RequestUri.Scheme) return (null, "GitHub가 아닌 곳이 답했습니다. 로그인이 필요한 와이파이인지 확인해 주세요.");
                    var copy = new MemoryStream();
                    var part = new byte[8192];
                    for (int n; (n = body.Read(part, 0, part.Length)) > 0 && copy.Length <= MaxAnswer;) copy.Write(part, 0, n);
                    copy.Position = 0;
                    var found = copy.Length > MaxAnswer ? null : Release.Parse(copy);
                    return (found, found == null ? "GitHub의 답을 읽지 못했습니다." : null);
                }
            }
            catch (WebException e) { return ((Release)null, Why(e)); }
            catch (IOException) { return ((Release)null, "답을 받는 도중에 연결이 끊겼습니다. 다시 해 주세요."); }
        });

        static string Why(WebException e)
        {
            if (e.Response is HttpWebResponse r) using (r) return Release.Refused((int)r.StatusCode);
            switch (e.Status)
            {
                case WebExceptionStatus.Timeout: return "10초 안에 답이 오지 않았습니다. 인터넷 연결을 확인하고 다시 해 주세요.";
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure: return "GitHub와 안전한 연결을 맺지 못했습니다. PC의 날짜와 시각, 보안 프로그램을 확인해 주세요.";
                default: return "GitHub에 연결하지 못했습니다. 인터넷 연결을 확인하고 다시 해 주세요.";
            }
        }
    }
}
