using System.Text;
using System.Text.RegularExpressions;

namespace ValidadorCsv.Core;

internal static partial class PreCleaner
{
    private const int MinSemicolonRun = 3;
    private static readonly char[] JoinTrimChars = [';', ' ', '\t'];

    [GeneratedRegex(@"^\s*\d+;")]
    private static partial Regex RecordStart();

    private static Finding AvisoCorrigido(int line, string mensagem) =>
        new(Severity.Aviso, line, Finding.NoColumn, mensagem, AutoFixed: true);

    public static (List<LogicalLine> Lines, List<Finding> Actions) Clean(string text, char delimiter)
    {
        var actions = new List<Finding>();
        var lines = new List<LogicalLine>();

        var physicalLines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

        for (var i = 0; i < physicalLines.Length; i++)
        {
            var line = physicalLines[i];
            if (i == physicalLines.Length - 1 && line.Length == 0) break;
            var physicalNumber = i + 1;

            var isStart = lines.Count == 0 || RecordStart().IsMatch(line);
            if (isStart)
            {
                lines.Add(new LogicalLine(physicalNumber, line));
            }
            else
            {
                var last = lines[^1];
                var joined = last.Text.TrimEnd(JoinTrimChars) + " " + line.TrimStart(JoinTrimChars);
                lines[^1] = last with { Text = joined };
                actions.Add(AvisoCorrigido(last.Orig,
                    $"Quebra de linha juntada (linha física {physicalNumber} unida à linha {last.Orig})."));
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var (clean, removed) = CollapseSemicolonRuns(lines[i].Text, delimiter, MinSemicolonRun);
            if (removed > 0)
            {
                actions.Add(AvisoCorrigido(lines[i].Orig,
                    $"{removed} ponto(s) e vírgula em sequência removido(s)."));
                lines[i] = lines[i] with { Text = clean };
            }
        }

        return (lines, actions);
    }

    private static (string Text, int Removed) CollapseSemicolonRuns(string s, char delim, int threshold)
    {
        var sb = new StringBuilder(s.Length);
        var inQuotes = false;
        var removed = 0;
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '"')
            {
                sb.Append(c);
                if (inQuotes && i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                inQuotes = !inQuotes;
                i++;
                continue;
            }
            if (!inQuotes && c == delim)
            {
                var j = i;
                while (j < s.Length && s[j] == delim) j++;
                var run = j - i;
                if (run >= threshold) { sb.Append(' '); removed += run; }
                else sb.Append(s, i, run);
                i = j;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return (sb.ToString(), removed);
    }
}
