using System.Text;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Represents a single tokenized <c>Key=Value</c> row inside a SAP2000 <c>TABLE:</c> block.
/// </summary>
internal sealed record Sap2000TableRow(
    int LineNumber,
    Dictionary<string, string> Fields);

/// <summary>
/// Represents a parsed SAP2000 <c>TABLE:</c> block preserving its header line number and ordered rows.
/// </summary>
internal sealed class Sap2000TableBlock
{
    public string Name { get; }
    public int HeaderLineNumber { get; }
    public List<Sap2000TableRow> Rows { get; } = [];

    public Sap2000TableBlock(string name, int headerLineNumber)
    {
        Name = name;
        HeaderLineNumber = headerLineNumber;
    }
}

/// <summary>
/// Tokenizes SAP2000 <c>.s2k</c> and <c>$2k</c> text files into <see cref="Sap2000TableBlock"/> instances
/// with support for quoted values, comment lines, and trailing <c>_</c> line continuations.
/// </summary>
internal static class Sap2000TableLexer
{
    public static List<Sap2000TableBlock> Parse(TextReader reader, List<ImportWarning> warnings)
    {
        var tables = new List<Sap2000TableBlock>();
        Sap2000TableBlock? currentTable = null;

        int lineNumber = 0;
        StringBuilder? continuedRow = null;
        int continuedStartLine = 0;

        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            lineNumber++;
            string trimmed = rawLine.Trim();

            if (continuedRow is not null)
            {
                if (trimmed.Length == 0)
                {
                    FlushContinuedRow(currentTable, continuedRow.ToString(), continuedStartLine, warnings);
                    continuedRow = null;
                    continue;
                }

                bool continuesFurther = TryStripLineContinuation(rawLine, out string continuedSegment);
                continuedRow.Append(' ').Append(continuedSegment.Trim());

                if (!continuesFurther)
                {
                    FlushContinuedRow(currentTable, continuedRow.ToString(), continuedStartLine, warnings);
                    continuedRow = null;
                }

                continue;
            }

            if (trimmed.Length == 0)
            {
                continue;
            }

            if (IsCommentLine(trimmed))
            {
                continue;
            }

            if (trimmed.Equals("END TABLE DATA", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (TryParseTableHeader(trimmed, out string tableName))
            {
                currentTable = new Sap2000TableBlock(tableName, lineNumber);
                tables.Add(currentTable);
                continue;
            }

            if (currentTable is null)
            {
                // SAP2000 header lines like `File C:\model.sdb was saved on ...` appear before the first TABLE:
                continue;
            }

            if (TryStripLineContinuation(rawLine, out string firstSegment))
            {
                continuedRow = new StringBuilder(firstSegment.Trim());
                continuedStartLine = lineNumber;
                continue;
            }

            FlushContinuedRow(currentTable, trimmed, lineNumber, warnings);
        }

        if (continuedRow is not null && currentTable is not null)
        {
            FlushContinuedRow(currentTable, continuedRow.ToString(), continuedStartLine, warnings);
        }

        return tables;
    }

    private static bool IsCommentLine(string trimmed) =>
        trimmed.StartsWith(';') ||
        trimmed.StartsWith('\'') ||
        trimmed.StartsWith("//", StringComparison.Ordinal);

    private static bool TryParseTableHeader(string trimmed, out string tableName)
    {
        if (!trimmed.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase))
        {
            tableName = string.Empty;
            return false;
        }

        string rest = trimmed[6..].Trim();
        if (rest.Length >= 2 && rest[0] == '"' && rest[^1] == '"')
        {
            tableName = rest[1..^1].Trim();
        }
        else
        {
            tableName = rest.Trim('"').Trim();
        }

        return tableName.Length > 0;
    }

    private static bool TryStripLineContinuation(string rawLine, out string withoutContinuation)
    {
        string trimmedEnd = rawLine.TrimEnd();
        if (trimmedEnd.Length == 0 || trimmedEnd[^1] != '_')
        {
            withoutContinuation = rawLine;
            return false;
        }

        // Ensure trailing '_' is not inside an open double-quoted string and is standalone or whitespace-preceded.
        bool inQuotes = false;
        for (int i = 0; i < trimmedEnd.Length - 1; i++)
        {
            if (trimmedEnd[i] == '"')
            {
                inQuotes = !inQuotes;
            }
        }

        if (inQuotes)
        {
            withoutContinuation = rawLine;
            return false;
        }

        if (trimmedEnd.Length == 1 || char.IsWhiteSpace(trimmedEnd[^2]))
        {
            withoutContinuation = trimmedEnd[..^1];
            return true;
        }

        withoutContinuation = rawLine;
        return false;
    }

    private static void FlushContinuedRow(
        Sap2000TableBlock? currentTable,
        string rowText,
        int lineNumber,
        List<ImportWarning> warnings)
    {
        if (currentTable is null)
        {
            return;
        }

        Dictionary<string, string> fields = ParseKeyValueRow(rowText, lineNumber, currentTable.Name, warnings);
        if (fields.Count > 0)
        {
            currentTable.Rows.Add(new Sap2000TableRow(lineNumber, fields));
        }
    }

    private static Dictionary<string, string> ParseKeyValueRow(
        string rowText,
        int lineNumber,
        string tableName,
        List<ImportWarning> warnings)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int i = 0;
        int len = rowText.Length;

        while (i < len)
        {
            while (i < len && char.IsWhiteSpace(rowText[i]))
            {
                i++;
            }

            if (i >= len)
            {
                break;
            }

            // Read key up to '=' or whitespace
            int keyStart = i;
            while (i < len && rowText[i] != '=' && !char.IsWhiteSpace(rowText[i]))
            {
                i++;
            }

            string key = rowText[keyStart..i];
            if (i >= len || rowText[i] != '=')
            {
                // Skip non-key/value trailing token and warn once
                warnings.Add(new ImportWarning(
                    lineNumber,
                    "SAP_MALFORMED_TOKEN",
                    tableName,
                    $"Expected Key=Value pair near token '{key}' in table '{tableName}'."));
                while (i < len && !char.IsWhiteSpace(rowText[i]))
                {
                    i++;
                }

                continue;
            }

            i++; // consume '='

            string value;
            if (i < len && rowText[i] == '"')
            {
                i++; // consume opening '"'
                var sb = new StringBuilder();
                while (i < len)
                {
                    char c = rowText[i];
                    if (c == '"')
                    {
                        if (i + 1 < len && rowText[i + 1] == '"')
                        {
                            sb.Append('"');
                            i += 2;
                            continue;
                        }

                        i++; // consume closing '"'
                        break;
                    }

                    if (c == '\\' && i + 1 < len && rowText[i + 1] == '"')
                    {
                        sb.Append('"');
                        i += 2;
                        continue;
                    }

                    sb.Append(c);
                    i++;
                }

                value = sb.ToString();
            }
            else if (i < len && rowText[i] == '\'')
            {
                i++; // consume opening '\''
                int valStart = i;
                while (i < len && rowText[i] != '\'')
                {
                    i++;
                }

                value = rowText[valStart..i];
                if (i < len && rowText[i] == '\'')
                {
                    i++;
                }
            }
            else
            {
                int valStart = i;
                while (i < len && !char.IsWhiteSpace(rowText[i]))
                {
                    i++;
                }

                value = rowText[valStart..i];
            }

            if (key.Length > 0)
            {
                fields[key] = value;
            }
        }

        return fields;
    }
}
