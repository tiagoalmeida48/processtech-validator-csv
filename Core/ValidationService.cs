using System.Text;
using ValidadorCsv.Shared;
using static ValidadorCsv.Shared.Constants;

namespace ValidadorCsv.Core;

public static class ValidationService
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Windows1252 = LoadWindows1252();

    private static Encoding LoadWindows1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { return Encoding.GetEncoding(1252); }
        catch (NotSupportedException) { return Encoding.Latin1; }
        catch (ArgumentException) { return Encoding.Latin1; }
    }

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

    private static int ColumnCount => ExpectedHeader.Length;

    private static readonly (string Name, int OrderColumn, int DescriptionColumn, int[] ScopeColumns)[] Levels =
    [
        ("Ciclo",  0, 2, [0]),
        ("Plano",  3, 5, [0, 3]),
        ("Pacote", 6, 8, [0, 3, 6]),
    ];

    public static ValidationOutcome Run(byte[] bytes)
    {
        var (encoding, encodingName) = DetectEncoding(bytes);
        var text = encoding.GetString(bytes).Replace(Bom.ToString(), string.Empty);

        var (cleanLines, preActions) = PreCleaner.Clean(text);
        var cleanedText = string.Join('\n', cleanLines.Select(l => l.Text));

        var (records, unterminated) = CsvParser.Parse(cleanedText);
        var result = Validate(records, unterminated);

        var (auto, manual) = SplitFindings(result.Findings, preActions, cleanLines);

        return new ValidationOutcome
        {
            Encoding = encodingName,
            RecordCount = result.RecordCount,
            Auto = auto,
            Manual = manual,
            CorrectedCsv = result.CorrectedCsv,
        };
    }

    private static (List<ReportItem> Auto, List<ReportItem> Manual) SplitFindings(
        List<Finding> findings, List<Finding> preActions, List<LogicalLine> cleanLines)
    {
        var ordered = preActions
            .Concat(findings.Select(f => f with { Line = ToOriginalLine(f.Line) }))
            .OrderBy(f => f.Line).ThenBy(f => f.Column, StringComparer.Ordinal)
            .ToList();

        var auto = ordered.Where(f => f.AutoFixed).Select(ToReportItem).ToList();
        var manual = ordered.Where(f => !f.AutoFixed).Select(ToReportItem).ToList();
        return (auto, manual);

        int ToOriginalLine(int line) =>
            line >= 1 && line <= cleanLines.Count ? cleanLines[line - 1].Orig : line;

        static ReportItem ToReportItem(Finding f) =>
            new(f.Line, f.Sev.ToString(), f.Column == Finding.NoColumn ? f.Message : $"{f.Column}: {f.Message}");
    }

    private static ValidationResult Validate(List<CsvRecord> records, bool unterminatedQuote)
    {
        var result = new ValidationResult(Math.Max(0, records.Count - 1));

        if (records.Count == 0)
        {
            result.Findings.Add(Finding.Error(1, ValidationMessages.ArquivoVazio));
            return result;
        }

        if (unterminatedQuote)
            result.Findings.Add(Finding.Error(records[^1].Line, ValidationMessages.RegistroTruncado));

        ValidateHeader(records[0], result);

        var knownByLevel = Levels
            .Select(_ => new Dictionary<string, (string Description, int Line)>(StringComparer.Ordinal))
            .ToArray();

        var corrected = new StringBuilder();

        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];

            CheckEmbeddedNewlineAndQuotes(record, result);
            var fields = CheckColumnCount(record, result);
            CheckFields(record, result);

            var isDataRow = index > 0;
            if (isDataRow && fields.Count == ColumnCount)
                CheckDescriptionConsistency(record.Line, fields, knownByLevel, result);

            AppendCorrectedRow(corrected, fields);
        }

        result.CorrectedCsv = corrected.ToString();
        return result;
    }

    private static void CheckEmbeddedNewlineAndQuotes(CsvRecord record, ValidationResult result)
    {
        if (record.HadEmbeddedNewline)
            result.Findings.Add(Finding.Error(record.Line,
                ValidationMessages.QuebraDentroDeCampo, autoFixed: true));
        if (record.MalformedQuote)
            result.Findings.Add(Finding.Warning(record.Line, ValidationMessages.AspasInesperadas));
    }

    private static List<string> CheckColumnCount(CsvRecord record, ValidationResult result)
    {
        var found = record.Fields.Count;

        if (found > ColumnCount)
        {
            var cleaned = TrimEmptyToTarget(record.Fields, ColumnCount);
            if (cleaned.Count == ColumnCount)
            {
                result.Findings.Add(Finding.Warning(record.Line,
                    ValidationMessages.SeparadoresRemovidos(found - cleaned.Count), autoFixed: true));
                return cleaned;
            }

            result.Findings.Add(Finding.Error(record.Line,
                ValidationMessages.SeparadoresComConteudo(ColumnCount, found)));
        }
        else if (found < ColumnCount)
        {
            result.Findings.Add(Finding.Error(record.Line,
                ValidationMessages.ColunaFaltando(ColumnCount, found)));
        }
        else if (HasConsecutiveEmpties(record.Fields, MinAdjacentEmptyFields))
        {
            result.Findings.Add(Finding.Warning(record.Line, ValidationMessages.VirgulasSequenciais));
        }

        return record.Fields;
    }

    private static void CheckFields(CsvRecord record, ValidationResult result)
    {
        for (var col = 0; col < record.Fields.Count; col++)
        {
            var value = record.Fields[col];
            var columnName = col < ExpectedHeader.Length ? ExpectedHeader[col] : ValidationMessages.Coluna(col + 1);

            if (EndsWithWhitespace(value))
                result.Findings.Add(Finding.Error(record.Line, columnName,
                    ValidationMessages.EspacoNoFim(Preview(value)),
                    autoFixed: true));

            foreach (var issue in FindBracketIssues(value))
                result.Findings.Add(Finding.Error(record.Line, columnName,
                    ValidationMessages.ProblemaNoCampo(issue, Preview(value))));
        }
    }

    private static void AppendCorrectedRow(StringBuilder corrected, List<string> fields)
    {
        for (var col = 0; col < fields.Count; col++)
        {
            var fixedValue = fields[col].Replace('\n', ' ').TrimEnd();
            if (col > 0) corrected.Append(Delimiter);
            corrected.Append(ToCsvField(fixedValue));
        }
        corrected.Append("\r\n");
    }

    private static void ValidateHeader(CsvRecord header, ValidationResult result)
    {
        if (header.Fields.Count != ColumnCount)
            result.Findings.Add(Finding.Error(header.Line, ValidationMessages.ColunaCabecalho,
                ValidationMessages.CabecalhoContagem(header.Fields.Count, ColumnCount)));

        var compareCount = Math.Min(header.Fields.Count, ColumnCount);
        for (var col = 0; col < compareCount; col++)
        {
            var got = header.Fields[col].Trim();
            if (!string.Equals(got, ExpectedHeader[col], StringComparison.Ordinal))
                result.Findings.Add(Finding.Error(header.Line, ValidationMessages.Coluna(col + 1),
                    ValidationMessages.CabecalhoForaDeOrdem(ExpectedHeader[col], got)));
        }
    }

    private static void CheckDescriptionConsistency(
        int line, List<string> fields,
        Dictionary<string, (string Description, int Line)>[] knownByLevel, ValidationResult result)
    {
        for (var levelIndex = 0; levelIndex < Levels.Length; levelIndex++)
        {
            var (name, orderColumn, descriptionColumn, scopeColumns) = Levels[levelIndex];
            var key = string.Join(KeySeparator, scopeColumns.Select(i => fields[i].Trim()));
            var description = fields[descriptionColumn].TrimEnd();
            var order = fields[orderColumn].Trim();
            var known = knownByLevel[levelIndex];

            if (!known.TryGetValue(key, out var existing))
            {
                known[key] = (description, line);
            }
            else if (!string.Equals(existing.Description, description, StringComparison.Ordinal))
            {
                result.Findings.Add(Finding.Error(line, ValidationMessages.ColunaDescricao(name),
                    ValidationMessages.DescricaoDivergente(
                        name, order, description, existing.Line, existing.Description)));
            }
        }
    }

    private static (Encoding Encoding, string Name) DetectEncoding(byte[] bytes)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..])
            return (Utf8, ValidationMessages.EncodingUtf8ComBom);

        if (bytes is [0xFF, 0xFE, 0x00, 0x00, ..])
            return (new UTF32Encoding(false, true), ValidationMessages.EncodingUtf32Le);

        if (bytes is [0x00, 0x00, 0xFE, 0xFF, ..])
            return (new UTF32Encoding(true, true), ValidationMessages.EncodingUtf32Be);

        if (bytes is [0xFF, 0xFE, ..])
            return (Encoding.Unicode, ValidationMessages.EncodingUtf16Le);

        if (bytes is [0xFE, 0xFF, ..])
            return (Encoding.BigEndianUnicode, ValidationMessages.EncodingUtf16Be);

        try
        {
            StrictUtf8.GetString(bytes);
            return (Utf8, ValidationMessages.EncodingUtf8);
        }
        catch (DecoderFallbackException)
        {
            return (Windows1252, ValidationMessages.EncodingWindows1252);
        }
    }

    private static bool EndsWithWhitespace(string value) =>
        value.Length > 0 && char.IsWhiteSpace(value[^1]);

    private static string Preview(string value)
    {
        value = value.Replace("\r", "\\r").Replace("\n", "\\n");
        return value.Length > MaxPreviewLength ? value[..(MaxPreviewLength - 3)] + "..." : value;
    }

    private static string ToCsvField(string field)
    {
        var needsQuoting = field.Contains(Delimiter) || field.Contains('"');
        return needsQuoting ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
    }

    private static bool HasConsecutiveEmpties(List<string> fields, int run)
    {
        var streak = 0;
        foreach (var field in fields)
        {
            if (!string.IsNullOrWhiteSpace(field)) streak = 0;
            else if (++streak >= run) return true;
        }
        return false;
    }

    private static List<string> TrimEmptyToTarget(List<string> fields, int target)
    {
        var trimmed = new List<string>(fields);
        while (trimmed.Count > target && string.IsNullOrWhiteSpace(trimmed[^1]))
            trimmed.RemoveAt(trimmed.Count - 1);
        for (var i = trimmed.Count - 1; i > 0 && trimmed.Count > target; i--)
            if (string.IsNullOrWhiteSpace(trimmed[i]) && string.IsNullOrWhiteSpace(trimmed[i - 1]))
                trimmed.RemoveAt(i);
        return trimmed;
    }

    private static List<string> FindBracketIssues(string value)
    {
        var issues = new List<string>();
        if (!value.Contains('[') && !value.Contains(']')) return issues;

        var depth = 0;
        var balanceBad = false;
        foreach (var ch in value)
        {
            if (ch == '[') depth++;
            else if (ch == ']')
            {
                if (depth == 0) { issues.Add(ValidationMessages.ColcheteSemAbertura); balanceBad = true; break; }
                depth--;
            }
        }
        if (!balanceBad && depth > 0) issues.Add(ValidationMessages.ColcheteSemFechamento);

        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '[' && i + 1 < value.Length && char.IsWhiteSpace(value[i + 1]))
                issues.Add(ValidationMessages.EspacoAposAbreColchete);
            if (value[i] == ']' && i - 1 >= 0 && char.IsWhiteSpace(value[i - 1]))
                issues.Add(ValidationMessages.EspacoAntesFechaColchete);
        }
        return issues;
    }
}
