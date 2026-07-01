using System.Text.Json.Serialization;

namespace ValidadorCsv.Core;

internal enum Severity { Erro, Aviso }

internal readonly record struct LogicalLine(int Orig, string Text);

public sealed record ReportItem(int Line, string Sev, string Description);

internal sealed record Finding(Severity Sev, int Line, string Column, string Message, bool AutoFixed = false)
{
    public const string NoColumn = "—";

    public static Finding Error(int line, string message, bool autoFixed = false) => new(Severity.Erro, line, NoColumn, message, autoFixed);

    public static Finding Error(int line, string column, string message, bool autoFixed = false) => new(Severity.Erro, line, column, message, autoFixed);

    public static Finding Warning(int line, string message, bool autoFixed = false) => new(Severity.Aviso, line, NoColumn, message, autoFixed);
}

internal sealed record CsvRecord(int Line, List<string> Fields, bool HadEmbeddedNewline, bool MalformedQuote);

internal sealed class ValidationResult(int recordCount)
{
    public List<Finding> Findings { get; } = [];
    public string CorrectedCsv { get; set; } = "";
    public int RecordCount { get; } = recordCount;
}

public sealed class ValidationOutcome
{
    public string Encoding { get; set; } = "";
    public int RecordCount { get; set; }
    public List<ReportItem> Auto { get; set; } = [];
    public List<ReportItem> Manual { get; set; } = [];
    [JsonIgnore] public string CorrectedCsv { get; set; } = "";
}
