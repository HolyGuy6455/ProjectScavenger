using System;
using System.Text;

namespace Scavenger.UI
{
    [Flags]
    public enum AllowedInputChars
    {
        None = 0,
        Korean = 1 << 0,
        Japanese = 1 << 1,
        Hanzi = 1 << 2,
        EnglishUpper = 1 << 3,
        EnglishLower = 1 << 4,
        Digits = 1 << 5,
        Whitespace = 1 << 6,
        SpecialChars = 1 << 7,

        English = EnglishUpper | EnglishLower,
        Alphanumeric = English | Digits,
        Nickname = Korean | Japanese | Hanzi | English | Digits,
        All = ~0
    }

    /// <summary>
    /// 허용된 문자 집합 기준으로 입력 문자열을 검증하거나 비허용 문자를 제거합니다.
    /// </summary>
    public sealed class InputCharacterFilter
    {
        public static readonly InputCharacterFilter AllowAll = new InputCharacterFilter(AllowedInputChars.All);
        public static readonly InputCharacterFilter Nickname = new InputCharacterFilter(AllowedInputChars.Nickname);

        private readonly AllowedInputChars _allowedChars;
        private readonly string _extraAllowedChars;

        public InputCharacterFilter(AllowedInputChars allowedChars, string extraAllowedChars = null)
        {
            _allowedChars = allowedChars;
            _extraAllowedChars = extraAllowedChars;
        }

        public bool IsAllowed(char c)
        {
            if (char.IsControl(c))
                return false;

            if (!string.IsNullOrEmpty(_extraAllowedChars) && _extraAllowedChars.IndexOf(c) >= 0)
                return true;

            if (_allowedChars == AllowedInputChars.All)
                return !char.IsWhiteSpace(c) || c == ' ';

            if ((_allowedChars & AllowedInputChars.Korean) != 0 && IsKorean(c))
                return true;

            if ((_allowedChars & AllowedInputChars.Japanese) != 0 && IsJapanese(c))
                return true;

            if ((_allowedChars & AllowedInputChars.Hanzi) != 0 && IsHanzi(c))
                return true;

            if ((_allowedChars & AllowedInputChars.EnglishUpper) != 0 && c >= 'A' && c <= 'Z')
                return true;

            if ((_allowedChars & AllowedInputChars.EnglishLower) != 0 && c >= 'a' && c <= 'z')
                return true;

            if ((_allowedChars & AllowedInputChars.Digits) != 0 && c >= '0' && c <= '9')
                return true;

            if ((_allowedChars & AllowedInputChars.Whitespace) != 0 && c == ' ')
                return true;

            if ((_allowedChars & AllowedInputChars.SpecialChars) != 0 && IsAsciiSpecialChar(c))
                return true;

            return false;
        }

        public string Filter(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            int firstDisallowed = -1;
            for (int i = 0; i < input.Length; i++)
            {
                if (!IsAllowed(input[i]))
                {
                    firstDisallowed = i;
                    break;
                }
            }

            if (firstDisallowed < 0)
                return input;

            var sb = new StringBuilder(input.Length);
            if (firstDisallowed > 0)
                sb.Append(input, 0, firstDisallowed);

            for (int i = firstDisallowed + 1; i < input.Length; i++)
            {
                if (IsAllowed(input[i]))
                    sb.Append(input[i]);
            }

            return sb.ToString();
        }

        public bool IsValid(string input)
        {
            if (string.IsNullOrEmpty(input))
                return true;

            for (int i = 0; i < input.Length; i++)
            {
                if (!IsAllowed(input[i]))
                    return false;
            }
            return true;
        }

        private static bool IsKorean(char c)
        {
            return (c >= '\uAC00' && c <= '\uD7A3') ||
                   (c >= '\u3131' && c <= '\u3163') ||
                   (c >= '\u1100' && c <= '\u11FF');
        }

        private static bool IsJapanese(char c)
        {
            return (c >= '\u3040' && c <= '\u309F') ||
                   (c >= '\u30A0' && c <= '\u30FF') ||
                   (c >= '\u31F0' && c <= '\u31FF') ||
                   (c >= '\uFF66' && c <= '\uFF9F');
        }

        private static bool IsHanzi(char c)
        {
            return (c >= '\u4E00' && c <= '\u9FFF') ||
                   (c >= '\u3400' && c <= '\u4DBF') ||
                   (c >= '\uF900' && c <= '\uFAFF');
        }

        private static bool IsAsciiSpecialChar(char c)
        {
            if (c < 0x21 || c > 0x7E)
                return false;

            bool isAlnum = (c >= '0' && c <= '9') ||
                           (c >= 'A' && c <= 'Z') ||
                           (c >= 'a' && c <= 'z');
            return !isAlnum;
        }
    }
}
