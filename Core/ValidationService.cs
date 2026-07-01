using System.Text;

namespace ValidadorCsv.Core;

public static class ValidationService
{
    private const char Delimiter = ';';
    private const char Bom = '﻿';
    private const string LineJoinPrefix = "Quebra de linha";

    private static readonly string[] ExpectedHeader =
    [
        "Ordem do ciclo", "Ordem do ciclo predecessor", "Descrição do Ciclo",
        "Ordem do plano", "Ordem do plano predecessor", "Descrição do plano",
        "Ordem do pacote", "Ordem do pacote predecessor", "Descrição do pacote",
        "Ordem do teste", "Ordem do teste predecessor", "Descrição do teste",
        "Tipo da ferramenta", "Ferramenta", "Funcionalidade", "Gravar vídeo no teste",
        "Informação para o teste", "Equipe", "Usuários", "Notificação",
        "Data de início esperada", "Data do fim esperado",
    ];

    private static int ColCount => ExpectedHeader.Length;

    private static readonly (string Name, int OrderIdx, int DescIdx, int[] ScopeIdx)[] Levels =
    [
        ("Ciclo",  0, 2, [0]),
        ("Plano",  3, 5, [0, 3]),
        ("Pacote", 6, 8, [0, 3, 6]),
    ];

    private static Finding Erro(int line, string message, bool autoFixed = false) =>
        new(Severity.Erro, line, Finding.NoColumn, message, autoFixed);

    private static Finding Aviso(int line, string message, bool autoFixed = false) =>
        new(Severity.Aviso, line, Finding.NoColumn, message, autoFixed);

    public static ValidationOutcome Run(byte[] bytes)
    {
        var (encoding, encodingName) = DetectEncoding(bytes);
        var text = encoding.GetString(bytes);
        if (text.StartsWith(Bom)) text = text[1..];

        var (cleanLines, preActions) = PreCleaner.Clean(text, Delimiter);
        var cleanedText = string.Join('\n', cleanLines.Select(l => l.Text));

        var records = CsvParser.Parse(cleanedText, Delimiter, out bool unterminated);
        var result = Validate(records, unterminated);

        var (auto, manual) = SplitFindings(result.Findings, preActions, cleanLines);

        return new ValidationOutcome
        {
            Encoding = encodingName,
            RecordCount = result.RecordCount,
            CellsTrimmed = result.CellsTrimmed,
            SemicolonsRemoved = result.SemicolonsRemoved,
            LinesJoined = preActions.Count(a => a.Message.StartsWith(LineJoinPrefix)),
            ManualErros = manual.Count(m => m.Sev == nameof(Severity.Erro)),
            Auto = auto,
            Manual = manual,
            CorrectedCsv = result.CorrectedCsv,
        };
    }

    private static (List<ReportItem> Auto, List<ReportItem> Manual) SplitFindings(
        List<Finding> findings, List<Finding> preActions, List<LogicalLine> cleanLines)
    {
        var all = preActions
            .Concat(findings.Select(f => f with { Line = OrigLine(f.Line) }))
            .ToList();

        return (Pick(true), Pick(false));

        List<ReportItem> Pick(bool autoFixed) => all
            .Where(f => f.AutoFixed == autoFixed)
            .OrderBy(f => f.Line).ThenBy(f => f.Column, StringComparer.Ordinal)
            .Select(ToItem).ToList();

        static ReportItem ToItem(Finding f) =>
            new(f.Line, f.Sev.ToString(), f.Column == Finding.NoColumn ? f.Message : $"{f.Column}: {f.Message}");

        int OrigLine(int line) => line >= 1 && line <= cleanLines.Count ? cleanLines[line - 1].Orig : line;
    }

    private static ValidationResult Validate(List<CsvRecord> records, bool unterminatedQuote)
    {
        var r = new ValidationResult { RecordCount = Math.Max(0, records.Count - 1) };

        if (unterminatedQuote)
            r.Findings.Add(Erro(records[^1].Line,
                "Aspas abertas e nunca fechadas no fim do arquivo — registro truncado."));

        if (records.Count == 0)
        {
            r.Findings.Add(Erro(1, "Arquivo vazio."));
            return r;
        }

        ValidateHeader(records[0], r);

        var maps = Levels
            .Select(_ => new Dictionary<string, (string Desc, int Line)>(StringComparer.Ordinal))
            .ToArray();

        var sb = new StringBuilder();

        for (var idx = 0; idx < records.Count; idx++)
        {
            var rec = records[idx];

            CheckEmbeddedNewlineAndQuotes(rec, r);
            var outFields = CheckColumnCount(rec, r);
            CheckSemicolonRun(rec, r);
            CheckFields(rec, r);

            if (idx > 0 && outFields.Count == ColCount)
                CheckRule1(rec.Line, outFields, maps, r);

            AppendCorrectedRow(sb, outFields, r);
        }

        r.CorrectedCsv = sb.ToString();
        return r;
    }

    private static void CheckEmbeddedNewlineAndQuotes(CsvRecord rec, ValidationResult r)
    {
        if (rec.HadEmbeddedNewline)
            r.Findings.Add(Erro(rec.Line,
                "Quebra de linha dentro de um campo — o registro ocupa mais de uma linha.", autoFixed: true));
        if (rec.MalformedQuote)
            r.Findings.Add(Aviso(rec.Line,
                "Aspas (\") em posição inesperada — verifique o escape do campo."));
    }

    private static List<string> CheckColumnCount(CsvRecord rec, ValidationResult r)
    {
        var mismatch = $"Esperado {ColCount} colunas, encontrado {rec.Fields.Count}";

        if (rec.Fields.Count > ColCount)
        {
            var cleaned = CleanSeparators(rec.Fields, ColCount);
            if (cleaned.Count == ColCount)
            {
                var removed = rec.Fields.Count - cleaned.Count;
                r.SemicolonsRemoved += removed;
                r.Findings.Add(Aviso(rec.Line,
                    $"{removed} ponto(s) e vírgula desnecessário(s) (campos vazios a mais) — removido(s) no corrigido.", autoFixed: true));
                return cleaned;
            }

            r.Findings.Add(Erro(rec.Line,
                $"{mismatch} — separadores a mais COM conteúdo; não dá pra limpar sozinho."));
        }
        else if (rec.Fields.Count < ColCount)
        {
            r.Findings.Add(Erro(rec.Line, $"{mismatch} — faltando coluna/separador."));
        }
        else if (HasConsecutiveEmpties(rec.Fields, 2))
        {
            r.Findings.Add(Aviso(rec.Line,
                "Pontos e vírgulas sequenciais (2+ campos vazios seguidos) — confira se algum é desnecessário."));
        }

        return rec.Fields;
    }

    private static void CheckSemicolonRun(CsvRecord rec, ValidationResult r)
    {
        var semiRun = MaxSemicolonRun(rec.RawText, Delimiter);
        if (semiRun > 5)
            r.Findings.Add(Aviso(rec.Line,
                $"Mais de 5 ';' seguidos ({semiRun}) — removidos no corrigido.", autoFixed: true));
    }

    private static void CheckFields(CsvRecord rec, ValidationResult r)
    {
        for (var c = 0; c < rec.Fields.Count; c++)
        {
            var val = rec.Fields[c];
            var colName = c < ExpectedHeader.Length ? ExpectedHeader[c] : $"Coluna {c + 1}";

            if (val.Length > 0 && char.IsWhiteSpace(val[^1]))
                r.Findings.Add(new Finding(Severity.Erro, rec.Line, colName,
                    $"Espaço em branco no fim do campo: \"{Show(val)}\".", AutoFixed: true));

            foreach (var issue in CheckBrackets(val))
                r.Findings.Add(new Finding(Severity.Erro, rec.Line, colName,
                    $"{issue} em \"{Show(val)}\"."));
        }
    }

    private static void AppendCorrectedRow(StringBuilder sb, List<string> fields, ValidationResult r)
    {
        for (var c = 0; c < fields.Count; c++)
        {
            var original = fields[c];
            var fixedVal = original.Replace('\n', ' ').TrimEnd();
            if (fixedVal.Length != original.Length) r.CellsTrimmed++;
            if (c > 0) sb.Append(Delimiter);
            sb.Append(Serialize(fixedVal));
        }
        sb.Append("\r\n");
    }

    private static void ValidateHeader(CsvRecord header, ValidationResult r)
    {
        if (header.Fields.Count != ColCount)
            r.Findings.Add(new Finding(Severity.Erro, header.Line, "Cabeçalho",
                $"Cabeçalho com {header.Fields.Count} colunas, esperado {ColCount}."));

        var n = Math.Min(header.Fields.Count, ColCount);
        for (var c = 0; c < n; c++)
        {
            var got = header.Fields[c].Trim();
            if (!string.Equals(got, ExpectedHeader[c], StringComparison.Ordinal))
                r.Findings.Add(new Finding(Severity.Erro, header.Line, $"Coluna {c + 1}",
                    $"Cabeçalho fora de ordem/descrição: esperado \"{ExpectedHeader[c]}\", encontrado \"{got}\"."));
        }
    }

    private static void CheckRule1(int line, List<string> fields, Dictionary<string, (string Desc, int Line)>[] maps, ValidationResult r)
    {
        for (var l = 0; l < Levels.Length; l++)
        {
            var (name, orderIdx, descIdx, scopeIdx) = Levels[l];
            var key = string.Join('¦', scopeIdx.Select(ix => fields[ix].Trim()));
            var desc = fields[descIdx].TrimEnd();
            var orderVal = fields[orderIdx].Trim();

            if (maps[l].TryGetValue(key, out var prev))
            {
                if (!string.Equals(prev.Desc, desc, StringComparison.Ordinal))
                    r.Findings.Add(new Finding(Severity.Erro, line, $"Descrição do {name.ToLowerInvariant()}",
                        $"{name} ordem '{orderVal}' tem descrição \"{desc}\", mas a linha {prev.Line} definiu \"{prev.Desc}\"."));
            }
            else
            {
                maps[l][key] = (desc, line);
            }
        }
    }

    private static List<string> CleanSeparators(List<string> fields, int target)
    {
        var c = new List<string>(fields);
        while (c.Count > target && string.IsNullOrWhiteSpace(c[^1]))
            c.RemoveAt(c.Count - 1);
        for (var i = c.Count - 1; i > 0 && c.Count > target; i--)
            if (string.IsNullOrWhiteSpace(c[i]) && string.IsNullOrWhiteSpace(c[i - 1]))
                c.RemoveAt(i);
        return c;
    }

    private static int MaxSemicolonRun(string raw, char delim)
    {
        var max = 0;
        var cur = 0;
        var inQuotes = false;
        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < raw.Length && raw[i + 1] == '"') i++;
                else inQuotes = !inQuotes;
                cur = 0;
            }
            else if (!inQuotes && ch == delim)
            {
                cur++;
                if (cur > max) max = cur;
            }
            else cur = 0;
        }
        return max;
    }

    private static bool HasConsecutiveEmpties(List<string> fields, int run)
    {
        var streak = 0;
        foreach (var f in fields)
        {
            if (string.IsNullOrWhiteSpace(f)) { if (++streak >= run) return true; }
            else streak = 0;
        }
        return false;
    }

    private static List<string> CheckBrackets(string s)
    {
        var issues = new List<string>();
        if (!s.Contains('[') && !s.Contains(']')) return issues;

        var depth = 0;
        var balanceBad = false;
        foreach (var ch in s)
        {
            if (ch == '[') depth++;
            else if (ch == ']')
            {
                if (depth == 0) { issues.Add("Colchete que fecha ']' sem abertura correspondente"); balanceBad = true; break; }
                depth--;
            }
        }
        if (!balanceBad && depth > 0) issues.Add("Colchete que abre '[' sem o ']' que fecha");

        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '[' && i + 1 < s.Length && char.IsWhiteSpace(s[i + 1]))
                issues.Add("Espaço logo após '['");
            if (s[i] == ']' && i - 1 >= 0 && char.IsWhiteSpace(s[i - 1]))
                issues.Add("Espaço logo antes de ']'");
        }
        return issues;
    }

    private static string Serialize(string field)
    {
        var needQuote = field.Contains(Delimiter) || field.Contains('"');
        return needQuote ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
    }

    private static string Show(string s)
    {
        s = s.Replace("\r", "\\r").Replace("\n", "\\n");
        return s.Length > 60 ? s[..57] + "..." : s;
    }

    private static (Encoding Encoding, string Name) DetectEncoding(byte[] bytes)
    {
        var utf8 = new UTF8Encoding(false);
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) return (utf8, "UTF-8 (com BOM)");

        try
        {
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return (utf8, "UTF-8");
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.Latin1, "Latin1/Windows-1252");
        }
    }
}
