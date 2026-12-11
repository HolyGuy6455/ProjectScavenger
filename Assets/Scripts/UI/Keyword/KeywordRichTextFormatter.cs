using System;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;

namespace Scavenger.UI
{
    /// <summary>
    /// Converts explicit [kw:id] or [kw:id|label] tokens outside existing TMP tags into
    /// clickable inline icon, color, underline, and link markup, or strips them to plain text.
    /// </summary>
    public static class KeywordRichTextFormatter
    {
        private static readonly Regex KeywordTokenRegex = new Regex(@"\[kw:([^\]|]+?)(?:\|([^\]]+))?\]", RegexOptions.Compiled);

        public static string Apply(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("[kw:", StringComparison.Ordinal) < 0)
            {
                return text ?? string.Empty;
            }

            var sb = new StringBuilder(text.Length + 64);
            int iPos = 0;
            int linkDepth = 0;

            while (iPos < text.Length)
            {
                if (text[iPos] == '<')
                {
                    int close = text.IndexOf('>', iPos);
                    if (close >= 0)
                    {
                        string tag = text.Substring(iPos, close - iPos + 1);
                        if (tag.StartsWith("<link", StringComparison.OrdinalIgnoreCase))
                        {
                            linkDepth++;
                        }
                        else if (tag.Equals("</link>", StringComparison.OrdinalIgnoreCase))
                        {
                            if (linkDepth > 0) linkDepth--;
                        }
                        sb.Append(tag);
                        iPos = close + 1;
                        continue;
                    }
                }

                int nextTag = text.IndexOf('<', iPos);
                int segEnd = nextTag >= 0 ? nextTag : text.Length;
                string segment = text.Substring(iPos, segEnd - iPos);

                if (linkDepth > 0 || segment.IndexOf("[kw:", StringComparison.Ordinal) < 0)
                {
                    sb.Append(segment);
                }
                else
                {
                    sb.Append(ReplaceTokensInSegment(segment));
                }

                iPos = segEnd;
            }

            return sb.ToString();
        }

        public static string StripToPlainText(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("[kw:", StringComparison.Ordinal) < 0)
            {
                return text ?? string.Empty;
            }

            return KeywordTokenRegex.Replace(text, match =>
            {
                string idToken = match.Groups[1].Value;
                string customLabel = match.Groups[2].Success ? match.Groups[2].Value : null;
                if (!string.IsNullOrWhiteSpace(customLabel))
                {
                    return customLabel;
                }

                return KeywordCatalog.TryResolve(idToken, out KeywordEntry entry)
                    ? entry.GetTerm()
                    : idToken.Trim();
            });
        }

        public static KeywordTooltipTrigger ApplyTo(TMP_Text target, string text)
        {
            if (target == null) return null;

            string formatted = Apply(text);
            bool hasKeywords = formatted.IndexOf("<link=", StringComparison.Ordinal) >= 0;

            target.richText = true;
            if (hasKeywords)
            {
                TMP_SpriteAsset spriteAsset = KeywordCatalog.GetSpriteAsset();
                if (spriteAsset != null)
                {
                    target.spriteAsset = spriteAsset;
                }
            }

            target.text = formatted;

            KeywordTooltipTrigger trigger = target.GetComponent<KeywordTooltipTrigger>();
            if (hasKeywords)
            {
                target.raycastTarget = true;
                if (trigger == null)
                {
                    trigger = target.gameObject.AddComponent<KeywordTooltipTrigger>();
                }
            }

            return trigger;
        }

        private static string ReplaceTokensInSegment(string segment)
        {
            return KeywordTokenRegex.Replace(segment, match =>
            {
                string idToken = match.Groups[1].Value;
                string customLabel = match.Groups[2].Success ? match.Groups[2].Value : null;

                if (!KeywordCatalog.TryResolve(idToken, out KeywordEntry entry))
                {
                    return !string.IsNullOrWhiteSpace(customLabel) ? customLabel : idToken.Trim();
                }

                string displayText = !string.IsNullOrWhiteSpace(customLabel) ? customLabel : entry.GetTerm();
                return $"<link=\"{entry.Id}\"><nobr><color={entry.ColorHex}><sprite name=\"{entry.SpriteName}\" tint=1><u>{displayText}</u></color></nobr></link>";
            });
        }
    }
}
