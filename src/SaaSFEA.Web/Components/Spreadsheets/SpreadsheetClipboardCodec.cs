using System.Text;
using System.Text.RegularExpressions;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Parses and formats multi-cell clipboard payloads for Excel TSV and RFC 4180 CSV copy/paste.
/// </summary>
public static partial class SpreadsheetClipboardCodec
{
    [GeneratedRegex(@"^\s*[+-]?\d{1,3}(,\d{3})+(\.\d+)?\s*$")]
    private static partial Regex ThousandsNumberRegex();

    /// <summary>
    /// Parses clipboard text from Excel (TSV), LibreOffice, or CSV into a 2D list of string cell values.
    /// </summary>
    /// <param name="clipboardText">Raw <c>text/plain</c> clipboard string.</param>
    /// <returns>Parsed rows of cell strings (never null; empty if input has no data).</returns>
    public static IReadOnlyList<IReadOnlyList<string>> ParseDelimitedGrid(string? clipboardText)
    {
        if (string.IsNullOrEmpty(clipboardText))
        {
            return [];
        }

        // Excel appends a single trailing newline when copying ranges; strip only that final line terminator.
        string text = StripSingleTrailingNewline(clipboardText);
        if (text.Length == 0)
        {
            return [];
        }

        char delimiter = DetectDelimiter(text);
        if (delimiter == '\0')
        {
            // Single-column lines (e.g. formatted numbers with thousands commas).
            return SplitLinesPreservingEmptyCells(text)
                .Select(line => (IReadOnlyList<string>)[UnquoteSingle(line)])
                .ToList();
        }

        return ParseDelimited(text, delimiter);
    }

    /// <summary>
    /// Formats a rectangular matrix of cell strings as Excel-compatible tab-separated values (TSV).
    /// </summary>
    /// <param name="rows">Rectangular rows of display cell strings.</param>
    /// <returns>TSV clipboard string using <c>\r\n</c> line endings.</returns>
    public static string FormatTsv(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (int r = 0; r < rows.Count; r++)
        {
            if (r > 0)
            {
                sb.Append("\r\n");
            }

            IReadOnlyList<string> row = rows[r];
            for (int c = 0; c < row.Count; c++)
            {
                if (c > 0)
                {
                    sb.Append('\t');
                }

                sb.Append(EscapeTsvCell(row[c] ?? string.Empty));
            }
        }

        return sb.ToString();
    }

    private static string EscapeTsvCell(string cell)
    {
        if (cell.IndexOfAny(['\t', '\r', '\n', '"']) < 0)
        {
            return cell;
        }

        return "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static string StripSingleTrailingNewline(string text)
    {
        if (text.EndsWith("\r\n", StringComparison.Ordinal))
        {
            return text[..^2];
        }

        if (text.EndsWith('\n') || text.EndsWith('\r'))
        {
            return text[..^1];
        }

        return text;
    }

    private static char DetectDelimiter(string text)
    {
        bool hasUnquotedTab = false;
        bool hasUnquotedComma = false;
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (!inQuotes)
            {
                if (ch == '\t')
                {
                    hasUnquotedTab = true;
                    break;
                }

                if (ch == ',')
                {
                    hasUnquotedComma = true;
                }
            }
        }

        if (hasUnquotedTab)
        {
            return '\t';
        }

        if (!hasUnquotedComma)
        {
            return '\0';
        }

        // Guard against single-column formatted numeric values like "1,250.00".
        IReadOnlyList<string> lines = SplitLinesPreservingEmptyCells(text);
        bool allThousandsFormatted = lines.Count > 0 && lines.All(l =>
            string.IsNullOrWhiteSpace(l) || ThousandsNumberRegex().IsMatch(l));

        return allThousandsFormatted ? '\0' : ',';
    }

    private static List<string> SplitLinesPreservingEmptyCells(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                lines.Add(text[start..i]);
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                start = i + 1;
            }
            else if (text[i] == '\n')
            {
                lines.Add(text[start..i]);
                start = i + 1;
            }
        }

        lines.Add(text[start..]);
        return lines;
    }

    private static string UnquoteSingle(string cell)
    {
        if (cell.Length >= 2 && cell[0] == '"' && cell[^1] == '"')
        {
            return cell[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
        }

        return cell;
    }

    private static List<IReadOnlyList<string>> ParseDelimited(string text, char delimiter)
    {
        var rows = new List<IReadOnlyList<string>>();
        var currentRow = new List<string>();
        var cell = new StringBuilder();
        bool inQuotes = false;
        bool atCellStart = true;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cell.Append(ch);
                }

                continue;
            }

            if (atCellStart && ch == '"')
            {
                inQuotes = true;
                atCellStart = false;
                continue;
            }

            if (ch == delimiter)
            {
                currentRow.Add(cell.ToString());
                cell.Clear();
                atCellStart = true;
                continue;
            }

            if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                currentRow.Add(cell.ToString());
                cell.Clear();
                rows.Add(currentRow);
                currentRow = [];
                atCellStart = true;
                continue;
            }

            cell.Append(ch);
            atCellStart = false;
        }

        currentRow.Add(cell.ToString());
        rows.Add(currentRow);
        return rows;
    }
}
