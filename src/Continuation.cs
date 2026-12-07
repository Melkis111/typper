using System;
using System.Collections.Generic;
using System.Text;

namespace Typper
{
    internal static class Continuation
    {
        private static readonly char[] CaretArtifacts = { '|', '¦', '│', '┃', '▏', '▎', '▍', '▌', '▐' };

        public static List<string> SplitWords(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            foreach (string raw in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = raw.Trim(CaretArtifacts);
                if (word.Length > 0) result.Add(word);
            }
            return result;
        }

        public static string JoinBatch(List<string> words, int start, int count)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(words[start + i]);
            }
            sb.Append(' ');
            return sb.ToString();
        }

        public static int ResumeIndex(List<string> history, List<string> words)
        {
            List<string> historyKeys = Keys(history);
            List<string> wordKeys = Keys(words);

            int maxK = Math.Min(Math.Min(40, historyKeys.Count), wordKeys.Count);
            int minK = Math.Min(2, historyKeys.Count);
            for (int k = maxK; k >= minK; k--)
            {
                int from = historyKeys.Count - k;
                for (int p = wordKeys.Count - k; p >= 0; p--)
                {
                    bool same = true;
                    for (int j = 0; j < k; j++)
                    {
                        if (historyKeys[from + j] != wordKeys[p + j])
                        {
                            same = false;
                            break;
                        }
                    }
                    if (same) return p + k;
                }
            }
            return 0;
        }

        public static int Overlap(List<string> a, List<string> b)
        {
            var set = new HashSet<string>();
            foreach (string word in a) set.Add(MatchKey(word));
            int hits = 0;
            foreach (string word in b)
            {
                if (set.Contains(MatchKey(word))) hits++;
            }
            return hits;
        }

        private static List<string> Keys(List<string> words)
        {
            var keys = new List<string>(words.Count);
            foreach (string word in words) keys.Add(MatchKey(word));
            return keys;
        }

        private static string MatchKey(string word)
        {
            var sb = new StringBuilder(word.Length);
            foreach (char c in word)
            {
                if (!char.IsLetterOrDigit(c)) continue;
                char lower = char.ToLowerInvariant(c);
                if (lower == '1') lower = 'l';
                if (lower == '0') lower = 'o';
                sb.Append(lower);
            }
            return sb.Length == 0 ? word.ToLowerInvariant() : sb.ToString();
        }
    }
}
