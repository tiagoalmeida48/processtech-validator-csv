using System.Text;
using Microsoft.AspNetCore.Mvc;
using ValidadorCsv.Core;

namespace ValidadorCsv.Controllers;

[ApiController]
[Route("api/validar")]
[Consumes("application/json")]
public sealed class ValidacaoController : ControllerBase
{
    private const string Base64Prefix = "base64,";
    private static readonly Encoding Utf8ComBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    [HttpPost("resultado")]
    public IActionResult Resultado([FromBody] string base64)
    {
        var (bytes, erro) = Decode(base64);
        return bytes is null ? BadRequest(new { erro }) : Ok(ValidationService.Run(bytes));
    }

    [HttpPost("arquivo")]
    public IActionResult Arquivo([FromBody] string base64)
    {
        var (bytes, erro) = Decode(base64);
        if (bytes is null) return BadRequest(new { erro });

        var outcome = ValidationService.Run(bytes);
        byte[] csv = [.. Utf8ComBom.GetPreamble(), .. Utf8ComBom.GetBytes(outcome.CorrectedCsv)];
        return File(csv, "text/csv; charset=utf-8", "arquivo.corrigido.csv");
    }

    private static (byte[] Bytes, string Erro) Decode(string base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
            return (null, "Envie o base64 do CSV no corpo da requisição.");

        int marcador = base64.IndexOf(Base64Prefix, StringComparison.OrdinalIgnoreCase);
        base64 = marcador >= 0 ? base64[(marcador + Base64Prefix.Length)..].Trim() : base64.Trim();

        try { return (Convert.FromBase64String(base64), null); }
        catch (FormatException) { return (null, "Base64 inválido."); }
    }
}
