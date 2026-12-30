using System;
using System.Collections.Generic;

namespace JjokPin.Core
{
    /// <summary>"Ctrl+Alt+N" 형식의 전역 단축키. Modifiers 값은 RegisterHotKey 의 MOD_* 와 같다.</summary>
    public struct HotkeyCombo
    {
        public const int Alt = 1, Ctrl = 2, Shift = 4, Win = 8;
        public int Modifiers;
        public int Key; // 가상 키 코드

        public static bool TryParse(string text, out HotkeyCombo combo)
        {
            combo = default(HotkeyCombo);
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Split('+');
            for (var i = 0; i < parts.Length; i++)
            {
                var p = parts[i].Trim().ToUpperInvariant();
                if (i < parts.Length - 1)
                {
                    if (p == "CTRL") combo.Modifiers |= Ctrl;
                    else if (p == "ALT") combo.Modifiers |= Alt;
                    else if (p == "SHIFT") combo.Modifiers |= Shift;
                    else if (p == "WIN") combo.Modifiers |= Win;
                    else return false;
                }
                else combo.Key = KeyCode(p);
            }
            // 전역 단축키라 Ctrl+C 같은 흔한 조합을 가로채지 않게 한다:
            // Ctrl·Alt·Win 중 하나는 꼭, 글자·숫자는 보조키 두 개 이상, Alt+F4 는 제외
            if (combo.Key == 0 || (combo.Modifiers & (Ctrl | Alt | Win)) == 0) return false;
            var isFunctionKey = combo.Key >= 0x70 && combo.Key <= 0x7B;
            if (combo.Modifiers == Alt && combo.Key == 0x73) return false;
            var modifierCount = 0;
            for (var bit = Alt; bit <= Win; bit <<= 1) if ((combo.Modifiers & bit) != 0) modifierCount++;
            return isFunctionKey || modifierCount >= 2;
        }

        /// <summary>새로 정하기에 알맞지 않은 조합이면 이유, 괜찮으면 null. 이미 저장해 둔 조합은 막지 않는다.</summary>
        public static string Refuse(HotkeyCombo combo)
        {
            if ((combo.Modifiers & Win) != 0) return "윈도우 키가 든 조합은 윈도우가 쓰는 키라 정할 수 없습니다.";
            if (combo.Key == 0x7B) return "F12는 윈도우가 쓰는 키라 정할 수 없습니다.";
            if (combo.Key == 0x73 && (combo.Modifiers == Alt || combo.Modifiers == Ctrl)) return combo + "는 창이나 탭을 닫는 키라 정할 수 없습니다.";
            if (KeyCode(((char)combo.Key).ToString()) == 0 && (combo.Key < 0x70 || combo.Key > 0x7B)) return "글자(A~Z), 숫자, F1~F11만 쓸 수 있습니다.";
            HotkeyCombo same;
            return TryParse(combo.ToString(), out same) && same.Equals(combo) ? null
                : "글자와 숫자는 Ctrl, Alt, Shift 가운데 둘 이상과, F1~F11은 Ctrl이나 Alt와 함께 눌러 주세요.";
        }

        static int KeyCode(string p)
        {
            if (p.Length == 1 && (p[0] >= 'A' && p[0] <= 'Z' || p[0] >= '0' && p[0] <= '9')) return p[0];
            int n;
            if (p.Length >= 2 && p[0] == 'F' && int.TryParse(p.Substring(1), out n) && n >= 1 && n <= 12) return 0x70 + n - 1;
            return 0;
        }

        public override string ToString()
        {
            var parts = new List<string>();
            if ((Modifiers & Ctrl) != 0) parts.Add("Ctrl");
            if ((Modifiers & Alt) != 0) parts.Add("Alt");
            if ((Modifiers & Shift) != 0) parts.Add("Shift");
            if ((Modifiers & Win) != 0) parts.Add("Win");
            parts.Add(Key >= 0x70 && Key <= 0x7B ? "F" + (Key - 0x70 + 1) : ((char)Key).ToString());
            return string.Join("+", parts);
        }
    }
}
