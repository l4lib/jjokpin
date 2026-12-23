using System;

namespace JjokPin.Core
{
    /// <summary>
    /// 한글을 조합하는 중인지. 조합 중에 꾸미면 글자가 깨지므로 그동안 꾸밈을 미룬다.
    /// 시작 신호로 켜고 끝 신호로 끄되, 끝 신호가 오지 않아도 영영 미루지 않도록 입력기에 직접 물어 확인한다.
    /// </summary>
    public sealed class Composition
    {
        /// <summary>입력기의 답. Unknown 은 묻는 데 실패한 것.</summary>
        public enum Answer { None, Typing, Unknown }

        readonly Func<Answer> ask;
        readonly Func<bool> focused;
        bool started;

        public Composition(Func<Answer> ask, Func<bool> focused) { this.ask = ask; this.focused = focused; }

        public void Start() { started = true; }
        public void End() { started = false; }

        /// <summary>
        /// 지금 조합하는 중인지. 답을 모르면(Unknown) 초점이 있는 동안은 조합 중으로 본다. 꾸밈이 늦는 것이 치던 글자가 깨지는 것보다 낫다.
        /// 초점이 없으면 끝난 것으로 본다. 조합은 초점이 있는 창에서만 이어진다.
        /// </summary>
        public bool Active
        {
            get
            {
                if (!started) return false;
                var answer = ask();
                if (answer == Answer.None || answer == Answer.Unknown && !focused()) started = false;
                return started;
            }
        }

        /// <summary>ImmGetCompositionString 이 돌려준 조합 중인 글자의 길이를 답으로 바꾼다. 음수는 오류이고, -1(IMM_ERROR_NODATA)은 조합하는 글자가 없다는 뜻이다.</summary>
        public static Answer FromLength(int length) => length > 0 ? Answer.Typing : length == 0 || length == -1 ? Answer.None : Answer.Unknown;
    }
}
