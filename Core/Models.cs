using System.Text.Json.Serialization;

namespace ValidadorCsv.Core;

internal enum Severity { Erro, Aviso }

internal readonly record struct LogicalLine(int Orig, string Text);

public sealed record ReportItem(int Line, string Sev, string Description);

internal sealed record Finding(Severity Sev, int Line, string Column, string Message, bool AutoFixed = false)
{
    public const string NoColumn = "—";
}

internal sealed class CsvRecord
{
    public int Line { get; init; }
    public required List<string> Fields { get; init; }
    public bool HadEmbeddedNewline { get; init; }
    public bool MalformedQuote { get; init; }
}

internal sealed class ValidationResult
{
    public List<Finding> Findings { get; } = [];
    public string CorrectedCsv { get; set; } = "";
    public int RecordCount { get; set; }
}

public sealed class ValidationOutcome
{
    public string Encoding { get; set; } = "";
    public int RecordCount { get; set; }
    public List<ReportItem> Auto { get; set; } = [];
    public List<ReportItem> Manual { get; set; } = [];
    [JsonIgnore] public string CorrectedCsv { get; set; } = "";
}
