using System.Text;

namespace ValidadorCsv.Core;

internal static class CsvParser
{
    private const char Quote = '"';

    public static List<CsvRecord> Parse(string text, char delimiter, out bool unterminatedQuote)
    {
        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var sb = new StringBuilder();

        var inQuotes = false;
        var embeddedNl = false;
        var malformed = false;
        var recordHasContent = false;
        var line = 1;
        var recordStartLine = 1;
        var recordStartChar = 0;
        unterminatedQuote = false;

        void EndField()
        {
            fields.Add(sb.ToString());
            sb.Clear();
        }

        void EndRecord(int endChar)
        {
            EndField();
            records.Add(new CsvRecord
            {
                Line = recordStartLine,
                Fields = fields,
                RawText = text.Substring(recordStartChar, endChar - recordStartChar),
                HadEmbeddedNewline = embeddedNl,
                MalformedQuote = malformed,
            });
            fields = [];
            embeddedNl = false;
            malformed = false;
            recordHasContent = false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (inQuotes)
            {
                if (c == Quote)
                {
                    if (i + 1 < text.Length && text[i + 1] == Quote) { sb.Append(Quote); i++; }
                    else inQuotes = false;
                }
                else if (c == '\n') { embeddedNl = true; sb.Append('\n'); line++; }
                else sb.Append(c);
            }
            else
            {
                if (c == Quote)
                {
                    if (sb.Length == 0) inQuotes = true;
                    else { malformed = true; sb.Append(Quote); }
                    recordHasContent = true;
                }
                else if (c == delimiter) { EndField(); recordHasContent = true; }
                else if (c == '\n') { EndRecord(i); line++; recordStartLine = line; recordStartChar = i + 1; }
                else { sb.Append(c); recordHasContent = true; }
            }
        }

        if (inQuotes) unterminatedQuote = true;

        if (recordHasContent)
            EndRecord(text.Length);

        return records;
    }
}
