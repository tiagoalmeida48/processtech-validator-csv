using System.Text;
using static ValidadorCsv.Shared.Constants;

namespace ValidadorCsv.Core;

internal static class CsvParser
{
    public static List<CsvRecord> Parse(string text, char delimiter, out bool unterminatedQuote)
    {
        var scanner = new Scanner(text, delimiter);
        var records = scanner.ScanAll();
        unterminatedQuote = scanner.UnterminatedQuote;
        return records;
    }

    private sealed class Scanner(string text, char delimiter)
    {
        private readonly List<CsvRecord> _records = [];
        private readonly StringBuilder _field = new();
        private List<string> _fields = [];

        private bool _insideQuotes;
        private bool _hadEmbeddedNewline;
        private bool _hadMalformedQuote;
        private bool _recordHasContent;
        private int _lineNumber = 1;
        private int _recordStartLine = 1;
        private int _position;

        public bool UnterminatedQuote { get; private set; }

        public List<CsvRecord> ScanAll()
        {
            for (_position = 0; _position < text.Length; _position++)
            {
                var c = text[_position];
                if (_insideQuotes) ScanInsideQuotes(c);
                else ScanOutsideQuotes(c);
            }

            if (_insideQuotes) UnterminatedQuote = true;
            if (_recordHasContent) EndRecord();

            return _records;
        }

        private void ScanInsideQuotes(char c)
        {
            if (c == Quote)
            {
                if (NextIsQuote()) { _field.Append(Quote); _position++; }
                else _insideQuotes = false;
            }
            else if (c == Newline)
            {
                _hadEmbeddedNewline = true;
                _field.Append(Newline);
                _lineNumber++;
            }
            else
            {
                _field.Append(c);
            }
        }

        private void ScanOutsideQuotes(char c)
        {
            if (c == Quote) OpenQuoteOrFlagStray();
            else if (c == delimiter) EndFieldAtDelimiter();
            else if (c == Newline) EndLine();
            else AppendContent(c);
        }

        private void OpenQuoteOrFlagStray()
        {
            if (_field.Length == 0) _insideQuotes = true;
            else { _hadMalformedQuote = true; _field.Append(Quote); }
            _recordHasContent = true;
        }

        private void AppendContent(char c)
        {
            _field.Append(c);
            _recordHasContent = true;
        }

        private void EndFieldAtDelimiter()
        {
            EndField();
            _recordHasContent = true;
        }

        private void EndLine()
        {
            EndRecord();
            _lineNumber++;
            _recordStartLine = _lineNumber;
        }

        private void EndField()
        {
            _fields.Add(_field.ToString());
            _field.Clear();
        }

        private void EndRecord()
        {
            EndField();
            _records.Add(new CsvRecord
            {
                Line = _recordStartLine,
                Fields = _fields,
                HadEmbeddedNewline = _hadEmbeddedNewline,
                MalformedQuote = _hadMalformedQuote,
            });

            _fields = [];
            _hadEmbeddedNewline = false;
            _hadMalformedQuote = false;
            _recordHasContent = false;
        }

        private bool NextIsQuote() =>
            _position + 1 < text.Length && text[_position + 1] == Quote;
    }
}
