using System;
using System.Linq;
using MapMemo.Utilities;

// Test tokenization independently of the game's per-letter font metrics.
static void Check(string source, double limit, string expected, bool complete, double width)
{
    var result = MemoRichText.Cut(source, limit, s => s.Length == 1 && (s[0] < 128 || s[0] == 'ｱ') ? .5 : 1);
    if (result != (expected, complete, width))
        throw new Exception($"{source}: {result} expected ({expected}, {complete}, {width})");
}

foreach (var text in new[] { "重要", "<b>重要</b>", "<color=red>重要</color>",
    "<i angle=15><u><s><mark=#ff112244><size=110%>重<br>要</size></mark></s></u></i>" })
    Check(text, 2, text, true, 2);

foreach (var glyph in new[] { "😀", "👩🏽‍💻", "🇯🇵", "か\u3099", "❤️" })
    Check(glyph + "後", 1, glyph, false, 1);

var full = new string('本', 40);
Check(full, 40, full, true, 40);
Check($"<color=red><b>{full}後</b></color>", 40, $"<color=red><b>{full}</b></color>", false, 40);
Check("Ａ1ｱ後", 2, "Ａ1ｱ", false, 2);
Check("重\r\n要", 2, "重\n要", true, 2);
Check("<bad>", 3, "<bad>", true, 2.5);
Check("<noparse><br>本</noparse>", 2, "<noparse><br></noparse>", false, 2);
Check("A\u200D重要", 1, "A\u200D", false, 1);
// Line limit: explicit breaks, <br>, wrapping by width, and closing tags after a cut.
static void Lines(string source, int maxLines, double width, string expected, bool complete, double last)
{
    var r = MemoRichText.CutLines(source, 1000, s => s.Length == 1 && s[0] < 128 ? .5 : 1, maxLines, width);
    if ((r.text, r.complete, r.lastLine) != (expected, complete, last))
        throw new Exception($"{source}: {r} expected ({expected}, {complete}, {last})");
}
Lines("重\n要\n点", 2, 18, "重\n要", false, 1);
Lines("重\r\n要\r\n", 2, 18, "重\n要", true, 1);
Lines("重\n要\n</b>", 2, 18, "重\n要", true, 1);
Lines("重<br>要<br>点", 2, 18, "重<br>要", false, 1);
Lines("<color=red>重\n要\n点</color>", 2, 18, "<color=red>重\n要</color>", false, 1);
Lines(new string('本', 40), 2, 18, new string('本', 36), false, 18);
Lines(new string('本', 40), 3, 18, new string('本', 40), true, 4);
Lines("<noparse>\n</noparse>本", 1, 18, "<noparse></noparse>", false, 0);
Lines("重\n要\n<b></b>", 2, 18, "重\n要", true, 1);
Lines("重\n要\n<color=red>", 2, 18, "重\n要", true, 1);
// Reserve room for the ellipsis on the last line so it never wraps to an extra line.
static void Reserve(string source, int maxLines, string expected, bool complete, double last)
{
    var r = MemoRichText.CutLines(source, 85, s => 1, maxLines, 17, true);
    if ((r.text, r.complete, r.lastLine) != (expected, complete, last))
        throw new Exception($"reserve {source}: {r} expected ({expected}, {complete}, {last})");
}
var row = new string('本', 17);
Reserve(new string('本', 100), 5, new string('本', 84), false, 16);
Reserve(string.Join("\n", Enumerable.Repeat(row, 6)), 5, string.Join("\n", Enumerable.Repeat(row, 4)) + "\n" + new string('本', 16), false, 16);
Reserve(string.Join("\n", Enumerable.Repeat(row, 5)), 5, string.Join("\n", Enumerable.Repeat(row, 5)), true, 17);
Reserve("<b>" + new string('本', 100) + "</b>", 5, "<b>" + new string('本', 84) + "</b>", false, 16);
Reserve("重\n要\n点\n本\n本\n本", 5, "重\n要\n点\n本\n本", false, 1);
// The tooltip of a five-difficulty memo must keep the last ★ within the defaults (85 chars, 5 lines, 17 per line).
var all = string.Join("\n", MemoPresets.Ranked(new[] { 1, 3, 5, 7, 9 }.ToDictionary(i => i, i => (double)i))
    .Split('\n').Select(line => line + " 良い譜面"));
var fit = MemoRichText.CutLines(all, 85, s => s.Length == 1 && s[0] < 128 ? .5 : 1, 5, 17);
if (!fit.complete || !fit.text.EndsWith("Expert+</color> ⭐9.00 良い譜面")) throw new Exception("difficulties: " + fit);
if (MemoRichText.CutLines(all, 40, s => s.Length == 1 && s[0] < 128 ? .5 : 1, 5, 17).complete)
    throw new Exception("old 40-char limit should have cut the difficulty memo");
Console.WriteLine("MemoRichText tests passed");

var lines = MemoPresets.OnNewLine(MemoPresets.Ranked(new System.Collections.Generic.Dictionary<int,double> { [9]=9.13, [5]=4.12 }), "old");
if (lines != "\n<color=#FF962E>Hard</color> ⭐4.12\n<color=#BC78FF>Expert+</color> ⭐9.13")
    throw new Exception(lines);
foreach (var c in "★☆⭐♥◆●◎○△×✓↑↓→←⚠")
    if (MemoPresets.Label(c.ToString()) != c.ToString()) throw new Exception("symbol");
string sample = "x<br><noparse><br></noparse>\r\ny";
if (MemoPresets.LineEnd(sample, sample.Length, true) != sample.IndexOf('\r') ||
    MemoPresets.LineEnd(sample, sample.IndexOf('\r'), true) != 1 ||
    MemoPresets.LineEnd(sample, 1, false) != sample.IndexOf('\r')) throw new Exception("lines");
var original = "<bad><b>👩🏽‍💻</b>";
string value = original + MemoPresets.Label("Hard");
for (int i = 0; i < 4; i++) value = MemoPresets.Backspace(value);
if (value != original || MemoPresets.Backspace(value) != "<bad><b></b>") throw new Exception(value);
if (MemoPresets.Backspace("<b><i>A</i></b>") != "") throw new Exception("empty tags");
Console.WriteLine("MemoPresets tests passed");
