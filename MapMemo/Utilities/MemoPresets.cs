using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MapMemo.Domain;

namespace MapMemo.Utilities
{
    internal static class MemoPresets
    {
        private static readonly string[] Names = { "Easy", "Normal", "Hard", "Expert", "Expert+" };
        private static readonly string[] Colors = { "#35C878", "#429AFF", "#FF962E", "#FF525D", "#BC78FF" };
        // 1 文字の N と H は、2 文字の難易度と★の位置が揃うように空白を付ける（MyBeatSaberStats と同じ表記）
        private static readonly string[] ShortNames = { "Es", "N ", "H ", "Ex", "E+" };

        internal static string Label(string key)
        {
            int index = Array.IndexOf(Names, key);
            return index < 0 ? key : $"<color={Colors[index]}>{key}</color>";
        }

        internal static string Ranked(IDictionary<int, double> ratings)
        {
            var rows = new List<string>();
            for (int i = 0; i < Names.Length; i++)
                if (ratings.TryGetValue(2 * i + 1, out var stars) && stars > 0 && !double.IsInfinity(stars))
                    rows.Add(Label(Names[i]) + " ⭐" + stars.ToString("F2", CultureInfo.InvariantCulture));
            return string.Join("\n", rows);
        }

        // One difficulty of the reweight history: "⭐4.59(v2.9)", "⭐5.21", "⭐3.46(v3)" (same as MyBeatSaberStats).
        internal sealed class HistoryRow
        {
            internal string Name;
            internal List<string> Parts;
            /// <summary>v3 の適用後にリウェイトがあるときの、最後の 1 回の向き。無ければ null。</summary>
            internal int? AfterV3;
        }

        // PPv3 の開始日（MyBeatSaberStats の PPV3_START と同じ）
        private static readonly DateTime PpV3Start = new DateTime(2026, 12, 14);

        /// <summary>
        /// PPv2.9 の★の推移の右端に PPv3 の★を並べます。PPv2.9 のリウェイトが無い難易度は「PPv2.9 の★、PPv3 の★」で、
        /// 両方そろわなければ出しません。PPv3 の★が無い難易度には (v3) の項を付けません。
        /// </summary>
        /// <param name="v2">現在の PPv2.9 の★（難易度の番号 1/3/5/7/9 → ★）。取得していなければ null。</param>
        /// <param name="v3">現在の PPv3 の★。取得していなければ null。</param>
        internal static List<HistoryRow> History(IEnumerable<ReweightedDifficulty> reweights,
            IDictionary<int, double> v2, IDictionary<int, double> v3)
        {
            var rows = new List<HistoryRow>();
            for (int i = 0; i < Names.Length; i++)
            {
                var reweighted = reweights.FirstOrDefault(d => d.Name == Names[i]);
                double current = 0;
                bool hasV3 = v3 != null && v3.TryGetValue(2 * i + 1, out current) && current > 0;
                List<string> parts;
                if (reweighted != null) parts = reweighted.Stars().Select(s => "⭐" + s).ToList();
                else if (hasV3 && v2 != null && v2.TryGetValue(2 * i + 1, out var old) && old > 0)
                    parts = new List<string> { Star(old) };
                else continue;
                parts[0] += "(v2.9)";
                if (hasV3) parts.Add(Star(current) + "(v3)");
                var row = new HistoryRow { Name = Names[i], Parts = parts };
                if (reweighted != null && reweighted.Changes.Count > 0)
                {
                    var last = reweighted.Changes[reweighted.Changes.Count - 1];
                    if (last.Date >= PpV3Start)
                        row.AfterV3 = Math.Sign(Value(Star(last.New)).CompareTo(Value(Star(last.Old))));
                }
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>
        /// 選択中の難易度の最後のリウェイトの向き（1：上がり、-1：下がり、0：変化なし・履歴なし）。
        /// 最後の 2 つの値（小数 2 桁）を比べます。(v3) があれば直前の PPv2.9 の★と v3 の★、無ければ最後の旧★と新★です。
        /// ただし v3 の適用後にもリウェイトがあれば、その旧★と新★を比べます。
        /// </summary>
        internal static int Trend(IEnumerable<HistoryRow> history, string selected)
        {
            var found = history.FirstOrDefault(row => row.Name == selected);
            if (found?.AfterV3 != null) return found.AfterV3.Value;
            var parts = found?.Parts;
            if (parts == null || parts.Count < 2) return 0;
            return Math.Sign(Value(parts[parts.Count - 1]).CompareTo(Value(parts[parts.Count - 2])));
        }

        private static double Value(string part) =>
            double.Parse(part.Substring(1).Split('(')[0], CultureInfo.InvariantCulture);

        private static string Star(double stars) => "⭐" + stars.ToString("F2", CultureInfo.InvariantCulture);

        private static string ShortLabel(string name)
        {
            int index = Array.IndexOf(Names, name);
            return $"<color={Colors[index]}>{ShortNames[index]}</color>";
        }

        // One difficulty per line, such as "N ⭐4.59(v2.9)→⭐5.21→⭐3.46(v3)"; empty when there are none.
        internal static string Reweights(IEnumerable<HistoryRow> history) =>
            string.Join("\n", history.Select(row => ShortLabel(row.Name) + string.Join("→", row.Parts)));

        // 本文に同じ推移があるか。以前の形式（N・H の後の空白なし、難易度名の省略・(v2.9) なし）で挿入した行も対象にする
        private static bool Contains(string text, HistoryRow row) =>
            text.Contains(Reweights(new[] { row })) ||
            text.Contains(Reweights(new[] { row }).Replace(" </color>", "</color>")) ||
            !row.Parts[row.Parts.Count - 1].EndsWith("(v3)") &&
            text.Contains(Label(row.Name) + string.Join("→", row.Parts.Select(p => p.Replace("(v2.9)", ""))));

        /// <summary>
        /// ツールチップの履歴の見出し。ここから末尾まで（見出しと各行）を左寄せにします。
        /// ゲームの設定は中央寄せのため、この行より上は中央寄せのままです。履歴は末尾に置くので、閉じタグは付けません。
        /// </summary>
        internal const string HistoryHeading = "\n<align=left>[Reweight history]\n";

        // The pen tooltip with the reweight history below it; unchanged when there is none.
        // A long row (4 stars or more) may wrap after an arrow, never before it.
        // The row of the selected difficulty (such as "Expert+") is bold.
        internal static string WithReweights(string tooltip, List<HistoryRow> history, string selected = null)
        {
            // 省略後の本文に挿入済みの行が残っている場合のみ、同じ履歴の追記を省く。
            if (tooltip.Contains("→"))
                history = history.Where(row => !Contains(tooltip, row)).ToList();
            if (history.Count == 0) return tooltip;
            var rows = history.Select(row =>
            {
                var line = row.Parts.Count <= 3
                    ? Reweights(new[] { row })
                    : "<nobr>" + ShortLabel(row.Name) + string.Join("→</nobr> <nobr>", row.Parts) + "</nobr>";
                return row.Name == selected ? "<b>" + line + "</b>" : line;
            });
            return tooltip + HistoryHeading + string.Join("\n", rows);
        }

        // A block starts on its own line.
        internal static string OnNewLine(string block, string before)
        {
            return block.Length == 0 || before.Length == 0 || before.EndsWith("\n") ||
                before.EndsWith("<br>", StringComparison.OrdinalIgnoreCase) ? block : "\n" + block;
        }

        internal static int LineEnd(string text, int current, bool previous)
        {
            int last = current;
            foreach (var element in MemoRichText.Elements(text))
            {
                if (!element.line) continue;
                if (element.start < current) last = element.start;
                else if (!previous && element.start > current) return element.start;
            }
            return previous ? last : text.Length;
        }

        internal static string Backspace(string text)
        {
            var last = MemoRichText.Elements(text).LastOrDefault();
            if (last.end == 0) return "";
            string result = text.Remove(last.start, last.end - last.start);
            // Drop an emptied preset wrapper, keeping all surrounding tags intact.
            const int opening = 15; // <color=#RRGGBB>
            if (last.start >= opening && Regex.IsMatch(result.Substring(last.start - opening),
                    @"^<color=#[0-9a-f]{6}></color>", RegexOptions.IgnoreCase))
                result = result.Remove(last.start - opening, opening + "</color>".Length);
            return MemoRichText.Elements(result).Any() ? result : "";
        }
    }
}
