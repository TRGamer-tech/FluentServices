using System.Text;

namespace FluentServices;

/// <summary>Writes tables as CSV files that spreadsheets and scripts read alike.</summary>
public static class Csv
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: true);

    /// <summary>
    /// The content of a CSV file with the given rows under a header row. It is UTF-8 with a byte
    /// order mark, without which Excel misreads names outside ASCII. A field is quoted when it holds
    /// a comma, a quote or a line break, so the file reads the same whatever the regional settings are.
    /// </summary>
    public static byte[] Write(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string>> rows)
    {
        var text = new StringBuilder();
        AppendRow(text, header);
        foreach (IReadOnlyList<string> row in rows) AppendRow(text, row);
        return [.. Utf8.GetPreamble(), .. Utf8.GetBytes(text.ToString())];
    }

    private static void AppendRow(StringBuilder text, IReadOnlyList<string> fields)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0) text.Append(',');
            AppendField(text, fields[i]);
        }
        text.Append("\r\n");
    }

    private static void AppendField(StringBuilder text, string field)
    {
        // A spreadsheet runs a cell that starts like this as a formula, and what a service is called
        // is up to whoever installed it. The apostrophe makes it plain text.
        if (field.Length > 0 && field[0] is '=' or '+' or '-' or '@' or '\t' or '\r') field = "'" + field;

        if (field.AsSpan().IndexOfAny(",\"\r\n") < 0)
        {
            text.Append(field);
            return;
        }
        text.Append('"').Append(field.Replace("\"", "\"\"")).Append('"');
    }
}
