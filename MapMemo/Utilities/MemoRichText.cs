using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MapMemo.Utilities
{
    internal static class MemoRichText
    {
        private static readonly Regex Tag = new Regex(
            @"\G(?:</?(?:b|i|u|s|sub|sup|lowercase|uppercase|allcaps|smallcaps|nobr|noparse)>|" +
            @"<(?:br|page|nbsp|zwsp)>|" +
            @"<(?:font|material)=(?:default|""default"")>|" +
            @"<i angle=[+-]?(?:[0-9]{1,2}|1[0-7][0-9]|180)>|" +
            @"<scale=[+-]?[0-9]+(?:\.[0-9]+)?>|" +
            @"</(?:color|size|mark|align|cspace|mspace|indent|line-indent|line-height|margin|width|voffset|rotate|font-weight|link|pos|font|material|scale)>|" +
            @"<(?:color=)?#(?:[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})>|" +
            @"<color=(?:(?:red|green|blue|black|white|yellow|orange|purple|grey)|""(?:red|green|blue|black|white|yellow|orange|purple|grey)"")>|" +
            @"<mark(?:=(?:#[0-9a-f]{6}(?:[0-9a-f]{2})?|(?:red|green|blue|black|white|yellow|orange|purple|grey)))?(?: padding=""?[0-9., -]+""?)?>|" +
            @"<[us] color=#[0-9a-f]{6}(?:[0-9a-f]{2})?>|" +
            @"<(?:size|cspace|mspace|indent|line-indent|line-height|margin|margin-left|margin-right|width|voffset|pos|space)=[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:px|em|%)?>|" +
            @"<rotate=[+-]?[0-9]+(?:\.[0-9]+)?>|" +
            @"<font-weight=[1-9]00>|" +
            @"<align=(?:left|center|right|justified|flush)>|" +
            @"<link=(?:""[^""<>\r\n]+""|[^\s<>""]+)>|" +
            @"<alpha=#[0-9a-f]{2}>)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Share TMP token and grapheme boundaries with the quick editor.
        internal static IEnumerable<(int start, int end, bool line)> Elements(string text)
        {
            bool literal = false;
            for (int i = 0; i < text.Length;)
            {
                int start = i;
                if (text[i] == '<')
                {
                    var tag = Tag.Match(text, i);
                    if (tag.Success && (!literal || tag.Value.Equals("</noparse>", StringComparison.OrdinalIgnoreCase)))
                    {
                        i += tag.Length;
                        literal = tag.Value.Equals("<noparse>", StringComparison.OrdinalIgnoreCase);
                        if (tag.Value.Equals("<br>", StringComparison.OrdinalIgnoreCase))
                            yield return (start, i, true);
                        else if (tag.Value.Equals("<nbsp>", StringComparison.OrdinalIgnoreCase))
                            yield return (start, i, false);
                        continue;
                    }
                }
                i = ElementEnd(text, start);
                if (text[start] == '\r' && i < text.Length && text[i] == '\n') i++;
                yield return (start, i, text[start] == '\n' || text[start] == '\r');
            }
        }

        // Keep the original tag spelling. Never subtract markup from the visible budget.
        internal static (string, bool, double) Cut(string text, double limit, Func<string, double> weight)
        {
            var (cut, complete, used, _) = CutLines(text, limit, weight, int.MaxValue, double.PositiveInfinity);
            return (cut, complete, used);
        }

        private static readonly Regex AnyTag = new Regex(Tag.ToString().Substring(2), Tag.Options);

        // Also stop before line maxLines + 1. A line wraps when it exceeds lineWidth (same weight units).
        // lastLine is the width used on the final line, for placing text after the cut.
        // reserveEllipsis: when cut, keep room (width 1) for an ellipsis on the last line so it does not wrap.
        internal static (string text, bool complete, double used, double lastLine) CutLines(
            string text, double limit, Func<string, double> weight, int maxLines, double lineWidth,
            bool reserveEllipsis = false)
        {
            var output = new StringBuilder();
            var open = new List<string>();
            bool literal = false, complete = true;
            double used = 0, line = 0;
            int lines = 1;
            // Trailing blank lines or tags alone are not worth an ellipsis.
            bool Rest(int from) => Regex.Replace(AnyTag.Replace(text.Substring(from), ""), @"\s", "").Length > 0;
            // The last point where an ellipsis still fits on the line; an incomplete cut rolls back to it.
            int safeLen = 0;
            var safeOpen = new List<string>();
            double safeUsed = 0, safeLine = 0;
            void Mark()
            {
                if (reserveEllipsis && line + 1 > lineWidth) return;
                safeLen = output.Length;
                safeOpen = new List<string>(open);
                safeUsed = used;
                safeLine = line;
            }
            for (int i = 0; i < text.Length;)
            {
                if (text[i] == '<')
                {
                    var m = Tag.Match(text, i);
                    if (m.Success && (!literal || m.Value.Equals("</noparse>", StringComparison.OrdinalIgnoreCase)))
                    {
                        var raw = m.Value;
                        i += raw.Length;
                        var name = raw.Trim('<', '/', '>').Split('=', ' ')[0].ToLowerInvariant();
                        if (name.StartsWith("#")) name = "color";
                        if (name == "margin-left" || name == "margin-right") name = "margin";
                        if (name == "br")
                        {
                            if (lines + 1 > maxLines) { complete = !Rest(i); break; }
                            lines++;
                            line = 0;
                        }
                        if (name == "nbsp")
                        {
                            if (used + 1 > limit) { complete = false; break; }
                            if (line + 1 > lineWidth && line > 0)
                            {
                                if (lines + 1 > maxLines) { complete = false; break; }
                                lines++;
                                line = 0;
                            }
                            used++;
                            line++;
                        }
                        var closing = raw[1] == '/';
                        if (name == "noparse") literal = !closing;
                        if (closing)
                        {
                            int index = open.LastIndexOf(name);
                            if (index >= 0) open.RemoveAt(index);
                        }
                        else if (name != "br" && name != "space" && name != "page" && name != "nbsp" && name != "zwsp")
                            open.Add(name);
                        output.Append(raw);
                        Mark();
                        continue;
                    }
                }
                int end = ElementEnd(text, i);
                var element = text.Substring(i, end - i);
                i = end;
                if (element[0] == '\r' || element[0] == '\n')
                {
                    if (element == "\r" && i < text.Length && text[i] == '\n') i++;
                    if (lines + 1 > maxLines) { complete = !Rest(i); break; }
                    lines++;
                    line = 0;
                    output.Append('\n');
                    Mark();
                    continue;
                }
                double w = weight(element);
                double next = used + w;
                if (next > limit) { complete = false; break; }
                if (line + w > lineWidth && line > 0)
                {
                    if (lines + 1 > maxLines) { complete = false; break; }
                    lines++;
                    line = 0;
                }
                output.Append(element);
                used = next;
                line += w;
                Mark();
            }
            if (!complete && reserveEllipsis && line + 1 > lineWidth)
            {
                output.Length = safeLen;
                open = safeOpen;
                used = safeUsed;
                line = safeLine;
            }
            for (int j = open.Count - 1; j >= 0; j--)
                output.Append(open[j] == "alpha" ? "<alpha=#FF>" : "</" + open[j] + ">");
            return (output.ToString(), complete, used, line);
        }

        // Framework StringInfo predates emoji modifiers, joined sequences and flags.
        private static int ElementEnd(string text, int start)
        {
            int end = start + StringInfo.GetNextTextElement(text, start).Length;
            int first = CodePoint(text, start);
            bool flag = Regional(first);
            while (end < text.Length)
            {
                int cp = CodePoint(text, end);
                if (cp == 0x200D)
                {
                    end++;
                    if (end == text.Length || !Pictograph(first) || !Pictograph(CodePoint(text, end)))
                        break;
                }
                else if (!(flag && Regional(cp)) && !(cp >= 0x1F3FB && cp <= 0x1F3FF)
                         && !(cp >= 0xE0020 && cp <= 0xE007F)) break;
                flag = false;
                end += StringInfo.GetNextTextElement(text, end).Length;
            }
            return end;
        }

        private static int CodePoint(string s, int i) =>
            char.IsSurrogatePair(s, i) ? char.ConvertToUtf32(s, i) : s[i];

        private static bool Pictograph(int cp) =>
            (cp >= 0x1F000 && cp <= 0x1FAFF) || (cp >= 0x2300 && cp <= 0x27FF);

        private static bool Regional(int cp) => cp >= 0x1F1E6 && cp <= 0x1F1FF;
    }
}
