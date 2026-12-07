using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Typper
{
    internal static class TextCleaner
    {
        private const string AllowedPunctuation = ".,;:'\"!?()[]-–—/&@#$%*+=_<>";

        private static readonly Regex MultiSpace = new Regex(@"[ \t]+", RegexOptions.Compiled);
        private static readonly Regex SpaceBeforePunctuation = new Regex(@" +([,.;:!?\)\]\}])", RegexOptions.Compiled);
        private static readonly Regex SpaceAfterOpen = new Regex(@"([\(\[\{]) +", RegexOptions.Compiled);

        public static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";

            var sb = new StringBuilder(raw.Length);
            foreach (char original in raw)
            {
                char c = original;
                switch (c)
                {
                    case '\u00A0':
                    case '\r':
                    case '\n':
                    case '\t':
                        c = ' ';
                        break;
                    case '\u2018':
                    case '\u2019':
                    case '\u201A':
                    case '\u201B':
                        c = '\'';
                        break;
                    case '\u201C':
                    case '\u201D':
                    case '\u201E':
                    case '\u00AB':
                    case '\u00BB':
                        c = '"';
                        break;
                    case '\u2013':
                    case '\u2014':
                    case '\u2212':
                        c = '-';
                        break;
                    case '\u2026':
                        sb.Append("...");
                        continue;
                    case '\u00B7':
                    case '\u2022':
                        c = ' ';
                        break;
                }

                if (c == ' ' || char.IsLetterOrDigit(c) || AllowedPunctuation.IndexOf(c) >= 0)
                    sb.Append(c);
            }

            string text = MultiSpace.Replace(sb.ToString(), " ");
            text = SpaceBeforePunctuation.Replace(text, "$1");
            text = SpaceAfterOpen.Replace(text, "$1");
            return text.Trim();
        }
    }
}
