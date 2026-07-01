namespace ValidadorCsv.Shared;

internal static class Constants
{
    public const char Delimiter = ';';
    public const char Quote = '"';
    public const char Newline = '\n';
    public const char Bom = '﻿';
    public const char KeySeparator = '¦';

    public const int MinSemicolonRun = 3;
    public const int MinAdjacentEmptyFields = 2;
    public const int MaxPreviewLength = 60;
}
