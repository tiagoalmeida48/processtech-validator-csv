namespace ValidadorCsv.Shared;

internal static class ValidationMessages
{
    public const string ArquivoVazio = "Arquivo vazio.";
    public const string RegistroTruncado = "Aspas abertas e nunca fechadas no fim do arquivo — registro truncado.";
    public const string QuebraDentroDeCampo = "Quebra de linha dentro de um campo — o registro ocupa mais de uma linha.";
    public const string AspasInesperadas = "Aspas (\") em posição inesperada — verifique o escape do campo.";
    public const string VirgulasSequenciais = "Pontos e vírgulas sequenciais (2+ campos vazios seguidos) — confira se algum é desnecessário.";

    public const string ColunaCabecalho = "Cabeçalho";
    public const string ColcheteSemAbertura = "Colchete que fecha ']' sem abertura correspondente";
    public const string ColcheteSemFechamento = "Colchete que abre '[' sem o ']' que fecha";
    public const string EspacoAposAbreColchete = "Espaço logo após '['";
    public const string EspacoAntesFechaColchete = "Espaço logo antes de ']'";

    public const string EncodingUtf8ComBom = "UTF-8 (com BOM)";
    public const string EncodingUtf8 = "UTF-8";
    public const string EncodingWindows1252 = "Windows-1252 (ANSI)";
    public const string EncodingUtf16Le = "UTF-16 LE";
    public const string EncodingUtf16Be = "UTF-16 BE";
    public const string EncodingUtf32Le = "UTF-32 LE";
    public const string EncodingUtf32Be = "UTF-32 BE";

    public static string Coluna(int number) => $"Coluna {number}";

    public static string ColunaDescricao(string levelName) => $"Descrição do {levelName.ToLowerInvariant()}";

    public static string SeparadoresRemovidos(int count) =>
        $"{count} ponto(s) e vírgula desnecessário(s) (campos vazios a mais) — removido(s) no corrigido.";

    public static string SeparadoresComConteudo(int expected, int found) =>
        $"Esperado {expected} colunas, encontrado {found} — separadores a mais COM conteúdo; não dá pra limpar sozinho.";

    public static string ColunaFaltando(int expected, int found) =>
        $"Esperado {expected} colunas, encontrado {found} — faltando coluna/separador.";

    public static string EspacoNoFim(string preview) =>
        $"Espaço em branco no fim do campo: \"{preview}\".";

    public static string ProblemaNoCampo(string issue, string preview) =>
        $"{issue} em \"{preview}\".";

    public static string CabecalhoContagem(int found, int expected) =>
        $"Cabeçalho com {found} colunas, esperado {expected}.";

    public static string CabecalhoForaDeOrdem(string expected, string found) =>
        $"Cabeçalho fora de ordem/descrição: esperado \"{expected}\", encontrado \"{found}\".";

    public static string DescricaoDivergente(string levelName, string order, string description, int firstLine, string firstDescription) =>
        $"{levelName} ordem '{order}' tem descrição \"{description}\", mas a linha {firstLine} definiu \"{firstDescription}\".";

    public static string QuebraJuntada(int physicalLine, int mergedInto) =>
        $"Quebra de linha juntada (linha física {physicalLine} unida à linha {mergedInto}).";

    public static string VirgulasEmSequencia(int removed) =>
        $"{removed} ponto(s) e vírgula em sequência removido(s).";
}
