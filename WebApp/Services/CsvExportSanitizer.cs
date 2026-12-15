namespace StudentPerformance.Web.Services;

/// <summary>Escapes CSV cells and neutralizes spreadsheet formula prefixes.</summary>
public static class CsvExportSanitizer
{
    public static string EscapeCell(string? value)
    {
        string text = value ?? "";
        if (text.Length > 0 && (text[0] == '=' || text[0] == '+' || text[0] == '-' ||
            text[0] == '@' || text[0] == '\\t' || text[0] == '\\r'))
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
