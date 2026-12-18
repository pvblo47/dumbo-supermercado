using System.Text;

namespace Dumbo.Infrastructure.Imports;

/// <summary>
/// Minimal RFC 4180 CSV parser supporting quoted fields, escaped double quotes (<c>""</c>),
/// and embedded line breaks inside quoted values. Delimiter detection inspects the header line
/// because Spanish locale Excel exports often use semicolons instead of commas.
/// </summary>
internal static class CsvParser
{
    /// <summary>
    /// Detects whether the CSV uses <c>';'</c> or <c>','</c> by comparing occurrences on the first line.
    /// </summary>
    public static char DetectDelimiter(string text)
    {
        var end = text.IndexOf('\n');
        var firstLine = end < 0 ? text : text[..end];
        return firstLine.Count(character => character == ';') > firstLine.Count(character => character == ',')
            ? ';'
            : ',';
    }

    /// <summary>
    /// Parses <paramref name="text"/> into rows of field strings using <paramref name="delimiter"/>,
    /// setting <paramref name="unterminatedQuote"/> if input ends while still inside a quoted field.
    /// </summary>
    public static List<string[]> Parse(string text, char delimiter, out bool unterminatedQuote)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];
            if (inQuotes)
            {
                if (character != '"')
                    field.Append(character);
                // Escaped quote pair ("") inside a quoted field becomes a literal quote; advance past the second quote.
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                    inQuotes = false;
            }
            // Only enter quoted mode when a quote appears at the start of an empty field.
            else if (character == '"' && field.Length == 0)
                inQuotes = true;
            else if (character == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (character is '\r' or '\n')
            {
                // Normalize CRLF pairs into a single record terminator.
                if (character == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;

                fields.Add(field.ToString());
                field.Clear();
                records.Add(fields.ToArray());
                fields.Clear();
            }
            else
                field.Append(character);
        }

        // Flush the final record when the file does not end with a newline.
        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(fields.ToArray());
        }

        unterminatedQuote = inQuotes;
        return records;
    }
}