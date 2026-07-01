using System.Text;
using System.Text.RegularExpressions;
using ValidadorCsv.Shared;
using static ValidadorCsv.Shared.Constants;

namespace ValidadorCsv.Core;

internal static partial class PreCleaner
{
    [GeneratedRegex(@"^\s*\d+;")]
    private static partial Regex RecordStart();

    private static readonly char[] JoinTrimChars = [Delimiter, ' ', '\t'];

    public static (List<LogicalLine> Lines, List<Finding> Actions) Clean(string text)
    {
        var actions = new List<Finding>();
        var lines = new List<LogicalLine>();

        var physicalLines = text.ReplaceLineEndings(Newline.ToString()).Split(Newline);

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
                actions.Add(Finding.Warning(last.Orig,
                    ValidationMessages.QuebraJuntada(physicalNumber, last.Orig), autoFixed: true));
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var (clean, removed) = CollapseSemicolonRuns(lines[i].Text);
            if (removed > 0)
            {
                actions.Add(Finding.Warning(lines[i].Orig,
                    ValidationMessages.VirgulasEmSequencia(removed), autoFixed: true));
                lines[i] = lines[i] with { Text = clean };
            }
        }

        return (lines, actions);
    }

    private static (string Text, int Removed) CollapseSemicolonRuns(string text)
    {
        var result = new StringBuilder(text.Length);
        var inQuotes = false;
        var removed = 0;
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];
            if (c == Quote)
            {
                result.Append(c);
                if (inQuotes && i + 1 < text.Length && text[i + 1] == Quote)
                { result.Append(Quote); i += 2; continue; }
                inQuotes = !inQuotes;
                i++;
                continue;
            }

            if (!inQuotes && c == Delimiter)
            {
                var j = i;
                while (j < text.Length && text[j] == Delimiter) j++;
                var run = j - i;
                if (run >= MinSemicolonRun) { result.Append(' '); removed += run; }
                else result.Append(text, i, run);
                i = j;
                continue;
            }

            result.Append(c);
            i++;
        }
        return (result.ToString(), removed);
    }
}
