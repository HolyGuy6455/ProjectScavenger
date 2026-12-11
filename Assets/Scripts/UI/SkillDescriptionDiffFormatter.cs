using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Scavenger.UI
{
    /// <summary>
    /// Formats skill description upgrades within a single TextMeshPro block by highlighting
    /// changed numeric values inline and coloring newly added or rewritten sentences.
    /// </summary>
    public static class SkillDescriptionDiffFormatter
    {
        private const string OldValueColorHex = "#9A9088";
        private const string HighlightColorHex = "#2F7A48";

        private static readonly Regex NumberRegex = new Regex(@"\d+(?:\.\d+)?", RegexOptions.Compiled);
        private static readonly Regex EnglishArticleBeforeNumberRegex = new Regex(@"\b([Aa])n?(\s+#)", RegexOptions.Compiled);
        private static readonly Regex SentenceChunkRegex = new Regex(@"(?:[^\r\n.!?。！？]|\.(?=\d))+(?:[.!?。！？]+)?[\t ]*|[\r\n]+", RegexOptions.Compiled);

        public static string FormatComparison(string beforeText, string afterText)
        {
            if (string.IsNullOrWhiteSpace(afterText))
            {
                return beforeText ?? string.Empty;
            }

            if (string.IsNullOrWhiteSpace(beforeText) || string.Equals(beforeText, afterText, StringComparison.Ordinal))
            {
                return afterText;
            }

            if (TryFormatSameSkeleton(beforeText, afterText, out string inlineResult))
            {
                return inlineResult;
            }

            return FormatBySentenceChunks(beforeText, afterText);
        }

        private static bool TryFormatSameSkeleton(string beforeText, string afterText, out string formatted)
        {
            MatchCollection beforeMatches = NumberRegex.Matches(beforeText);
            MatchCollection afterMatches = NumberRegex.Matches(afterText);

            if (beforeMatches.Count != afterMatches.Count
                || !string.Equals(BuildSkeleton(beforeText), BuildSkeleton(afterText), StringComparison.Ordinal))
            {
                formatted = null;
                return false;
            }

            if (afterMatches.Count == 0)
            {
                formatted = afterText;
                return true;
            }

            var sb = new StringBuilder(afterText.Length + afterMatches.Count * 40);
            int cursor = 0;

            for (int i = 0; i < afterMatches.Count; i++)
            {
                Match afterMatch = afterMatches[i];
                sb.Append(afterText, cursor, afterMatch.Index - cursor);

                string oldVal = beforeMatches[i].Value;
                string newVal = afterMatch.Value;
                if (string.Equals(oldVal, newVal, StringComparison.Ordinal))
                {
                    sb.Append(newVal);
                }
                else
                {
                    sb.Append("<nobr><color=").Append(OldValueColorHex).Append('>').Append(oldVal)
                      .Append("</color>→<color=").Append(HighlightColorHex).Append("><b>").Append(newVal)
                      .Append("</b></color></nobr>");
                }

                cursor = afterMatch.Index + afterMatch.Length;
            }

            sb.Append(afterText, cursor, afterText.Length - cursor);
            formatted = sb.ToString();
            return true;
        }

        private static string FormatBySentenceChunks(string beforeText, string afterText)
        {
            MatchCollection beforeChunks = SentenceChunkRegex.Matches(beforeText);
            MatchCollection afterChunks = SentenceChunkRegex.Matches(afterText);

            string[] beforeTrimmed = new string[beforeChunks.Count];
            string[] beforeSkeletons = new string[beforeChunks.Count];
            int[] beforeNumCounts = new int[beforeChunks.Count];
            bool[] used = new bool[beforeChunks.Count];

            for (int i = 0; i < beforeChunks.Count; i++)
            {
                string trimmed = beforeChunks[i].Value.Trim();
                beforeTrimmed[i] = trimmed;
                beforeSkeletons[i] = trimmed.Length > 0 ? BuildSkeleton(trimmed) : string.Empty;
                beforeNumCounts[i] = trimmed.Length > 0 ? NumberRegex.Matches(trimmed).Count : 0;
            }

            var sb = new StringBuilder(afterText.Length + 64);

            for (int i = 0; i < afterChunks.Count; i++)
            {
                string chunk = afterChunks[i].Value;
                if (string.IsNullOrWhiteSpace(chunk))
                {
                    sb.Append(chunk);
                    continue;
                }

                SplitSurroundingWhitespace(chunk, out string leadingWs, out string trimmedAfter, out string trailingWs);
                string afterSkeleton = BuildSkeleton(trimmedAfter);
                int afterNumCount = NumberRegex.Matches(trimmedAfter).Count;

                int matchedIndex = -1;
                for (int b = 0; b < beforeChunks.Count; b++)
                {
                    if (!used[b] && beforeNumCounts[b] == afterNumCount
                        && string.Equals(beforeSkeletons[b], afterSkeleton, StringComparison.Ordinal))
                    {
                        matchedIndex = b;
                        break;
                    }
                }

                sb.Append(leadingWs);
                if (matchedIndex >= 0 && TryFormatSameSkeleton(beforeTrimmed[matchedIndex], trimmedAfter, out string inlineSentence))
                {
                    used[matchedIndex] = true;
                    sb.Append(inlineSentence);
                }
                else
                {
                    sb.Append("<color=").Append(HighlightColorHex).Append("><b>").Append(trimmedAfter).Append("</b></color>");
                }
                sb.Append(trailingWs);
            }

            return sb.ToString();
        }

        private static string BuildSkeleton(string text)
        {
            string skeleton = NumberRegex.Replace(text, "#");
            return EnglishArticleBeforeNumberRegex.Replace(skeleton, "$1$2");
        }

        private static void SplitSurroundingWhitespace(string input, out string leading, out string core, out string trailing)
        {
            int start = 0;
            while (start < input.Length && char.IsWhiteSpace(input[start])) start++;

            int end = input.Length;
            while (end > start && char.IsWhiteSpace(input[end - 1])) end--;

            leading = start > 0 ? input.Substring(0, start) : string.Empty;
            core = input.Substring(start, end - start);
            trailing = end < input.Length ? input.Substring(end) : string.Empty;
        }
    }
}
