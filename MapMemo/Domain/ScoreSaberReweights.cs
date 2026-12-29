using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MapMemo.Domain
{
    /// <summary>
    /// 1 回のリウェイト（日付・旧★・新★）。
    /// </summary>
    internal struct ReweightChange
    {
        internal DateTime Date;
        internal double Old;
        internal double New;
    }

    /// <summary>
    /// 1 難易度分のリウェイトの記録（古い順）。
    /// </summary>
    internal sealed class ReweightedDifficulty
    {
        /// <summary>"Easy"・"Normal"・"Hard"・"Expert"・"Expert+" のいずれか。</summary>
        internal string Name;
        internal List<ReweightChange> Changes;

        /// <summary>
        /// ★の推移（小数 2 桁）を返します。前回の新★と次回の旧★が同じなら 1 つにまとめ、違う場合は両方を残します。
        /// </summary>
        internal List<string> Stars()
        {
            var stars = new List<string>();
            foreach (var change in Changes)
            {
                var old = Format(change.Old);
                if (stars.Count == 0 || stars[stars.Count - 1] != old) stars.Add(old);
                stars.Add(Format(change.New));
            }
            return stars;
        }

        private static string Format(double star) => star.ToString("0.00", CultureInfo.InvariantCulture);
    }

    internal sealed class ReweightPageLink
    {
        public string slug { get; set; }
        public string url { get; set; }
    }

    internal sealed class ReweightRow
    {
        public string name { get; set; }
        public string difficulty { get; set; }
        public string mapper { get; set; }
        public double old { get; set; }
        public double @new { get; set; }
    }

    internal sealed class ReweightPage
    {
        public DateTime date { get; set; }
        public List<ReweightRow> rows { get; set; }
    }

    /// <summary>
    /// ScoreSaber wiki のリウェイトのページの読み取りと、曲名などの正規化を行います（通信・保存はしません）。
    /// </summary>
    internal static class ScoreSaberReweights
    {
        private const string BaseUrl = "https://wiki.scoresaber.com";
        internal const string IndexUrl = BaseUrl + "/ranking/reweights.html";

        /// <summary>難易度の並び順。</summary>
        internal static readonly string[] Difficulties = { "Easy", "Normal", "Hard", "Expert", "Expert+" };

        private const RegexOptions Html = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant;
        private static readonly Regex PageLink = new Regex(
            "href=\"(/ranking/reweights/([0-9]{4})/((?:[A-Za-z]+-)*([A-Za-z]+)-[0-9]{4}))(?:\\.html)?\"", RegexOptions.CultureInvariant);
        private static readonly Regex Heading = new Regex("<h1\\b[^>]*>(.*?)</h1>", Html);
        private static readonly Regex HeadingDate = new Regex("([0-9]{1,2})\\s+([A-Za-z]+)\\s+([0-9]{4})", RegexOptions.CultureInvariant);
        private static readonly Regex Table = new Regex("<table\\b[^>]*>(.*?)</table>", Html);
        private static readonly Regex TableRow = new Regex("<tr\\b[^>]*>(.*?)</tr>", Html);
        private static readonly Regex Cell = new Regex("<t([hd])\\b[^>]*>(.*?)</t\\1>", Html);
        private static readonly Regex Tag = new Regex("<[^>]*>", RegexOptions.Singleline);
        private static readonly Regex StarChange = new Regex(
            "([0-9]+(?:\\.[0-9]+)?)\\s*→\\s*(?:⭐\\s*)?([0-9]+(?:\\.[0-9]+)?)", RegexOptions.CultureInvariant);
        private static readonly string[] Header = { "map name", "difficulty", "mapper(s)", "star rating change" };

        /// <summary>
        /// 一覧ページから、月ごとのページへのリンクを古い順に取り出します。
        /// </summary>
        internal static List<ReweightPageLink> ParseIndex(string html)
        {
            var pages = new Dictionary<string, (int month, ReweightPageLink link)>();
            foreach (Match match in PageLink.Matches(html))
            {
                var month = Month(match.Groups[4].Value);
                if (month == 0) continue;
                var year = match.Groups[2].Value;
                var slug = year + "/" + match.Groups[3].Value;
                pages[slug] = (Int(year) * 12 + month,
                    new ReweightPageLink { slug = slug, url = BaseUrl + match.Groups[1].Value + ".html" });
            }
            if (pages.Count == 0) throw new FormatException("The reweight index has no page links.");
            return pages.Values.OrderBy(p => p.month).ThenBy(p => p.link.slug, StringComparer.Ordinal).Select(p => p.link).ToList();
        }

        /// <summary>
        /// 月ごとのページから日付と★の変更の表を読み取ります。想定した形でなければ FormatException になります。
        /// </summary>
        internal static ReweightPage ParsePage(string html)
        {
            var title = Heading.Matches(html).Cast<Match>().Select(m => Text(m.Groups[1].Value))
                .FirstOrDefault(t => t.IndexOf("reweight", StringComparison.OrdinalIgnoreCase) >= 0);
            var date = HeadingDate.Match(title ?? "");
            var month = date.Success ? Month(date.Groups[2].Value) : 0;
            if (month == 0) throw new FormatException("The reweight page has no dated heading.");

            foreach (Match table in Table.Matches(html))
            {
                var rows = TableRow.Matches(table.Groups[1].Value).Cast<Match>()
                    .Select(r => Cell.Matches(r.Groups[1].Value).Cast<Match>().Select(c => Text(c.Groups[2].Value)).ToArray())
                    .ToList();
                if (rows.Count == 0 || !rows[0].Select(c => c.ToLowerInvariant()).SequenceEqual(Header)) continue;

                var page = new ReweightPage
                {
                    date = new DateTime(Int(date.Groups[3].Value), month, Int(date.Groups[1].Value)),
                    rows = new List<ReweightRow>()
                };
                foreach (var cells in rows.Skip(1))
                {
                    if (cells.Length != 4) throw new FormatException($"A reweight row has {cells.Length} cells.");
                    var stars = StarChange.Match(cells[3]);
                    if (!stars.Success) continue;
                    page.rows.Add(new ReweightRow
                    {
                        name = cells[0],
                        difficulty = cells[1],
                        mapper = cells[2],
                        old = double.Parse(stars.Groups[1].Value, CultureInfo.InvariantCulture),
                        @new = double.Parse(stars.Groups[2].Value, CultureInfo.InvariantCulture)
                    });
                }
                if (page.rows.Count == 0) throw new FormatException("The reweight page has no rows.");
                return page;
            }
            throw new FormatException("The reweight page has no star change table.");
        }

        /// <summary>
        /// 難易度の表記を Difficulties の名前にそろえます（ゲームの "ExpertPlus" も "Expert+" になります）。不明なら null。
        /// </summary>
        internal static string DifficultyName(string text)
        {
            var name = Normalize(text).Replace(" ", "").Replace("plus", "+");
            return Difficulties.FirstOrDefault(d => d.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 文字実体・Unicode の合成・大文字小文字・空白の違いをなくします。
        /// </summary>
        internal static string Normalize(string text)
        {
            var value = WebUtility.HtmlDecode(text ?? "");
            try { value = value.Normalize(NormalizationForm.FormC); }
            catch (ArgumentException) { /* 不正なサロゲートを含む名前は、そのまま比べる */ }
            value = value.ToUpperInvariant().ToLowerInvariant();
            return string.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// 譜面作者を「&amp;」「,」で分け、順序によらず比べられる形にします。
        /// </summary>
        internal static string MapperKey(string mappers)
        {
            return string.Join("\n", (mappers ?? "").Split('&', ',').Select(Normalize).Where(m => m.Length > 0)
                .Distinct().OrderBy(m => m, StringComparer.Ordinal));
        }

        private static string Text(string html) => WebUtility.HtmlDecode(Tag.Replace(html, "")).Trim();

        private static int Int(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        private static int Month(string name) =>
            Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames,
                m => m.Length > 0 && m.Equals(name, StringComparison.OrdinalIgnoreCase)) + 1;
    }
}
