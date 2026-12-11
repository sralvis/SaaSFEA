using System.Text;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Represents a single whitespace/quote-delimited token parsed from a STAAD.Pro <c>.std</c> file.
/// </summary>
internal sealed record StaadToken(string Text, bool WasQuoted, int LineNumber);

/// <summary>
/// Represents one semicolon- or newline-terminated logical statement in a STAAD.Pro <c>.std</c> file.
/// </summary>
internal sealed record StaadStatement(int LineNumber, IReadOnlyList<StaadToken> Tokens);

/// <summary>
/// Free-format tokenizer for STAAD.Pro (<c>.std</c>) command files supporting:
/// <list type="bullet">
///   <item>Comment lines starting with <c>*</c> (or inline <c>*</c> comment statements).</item>
///   <item>Trailing hyphen (<c>-</c>) line continuations across multiple physical lines.</item>
///   <item>Semicolon (<c>;</c>) inline statement separators.</item>
///   <item>Single- and double-quoted strings preserving spaces and special characters.</item>
/// </list>
/// </summary>
internal static class StaadLexer
{
    public static List<StaadStatement> Parse(TextReader reader, List<ImportWarning> warnings)
    {
        var statements = new List<StaadStatement>();
        var currentTokens = new List<StaadToken>();
        int currentStmtLine = 0;
        bool continuing = false;

        int lineNumber = 0;
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            lineNumber++;
            string trimmed = rawLine.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('*'))
            {
                continue;
            }

            List<List<StaadToken>> lineSegments = TokenizeLine(rawLine, lineNumber, warnings, out bool hasTrailingContinuation);

            if (!continuing)
            {
                currentTokens.Clear();
                currentStmtLine = lineNumber;
            }

            for (int segIdx = 0; segIdx < lineSegments.Count; segIdx++)
            {
                List<StaadToken> seg = lineSegments[segIdx];
                if (seg.Count > 0)
                {
                    if (currentTokens.Count == 0)
                    {
                        currentStmtLine = seg[0].LineNumber;
                    }

                    currentTokens.AddRange(seg);
                }

                bool isLastSegment = segIdx == lineSegments.Count - 1;
                if (!isLastSegment)
                {
                    // Semicolon terminated statement
                    if (currentTokens.Count > 0)
                    {
                        statements.Add(new StaadStatement(currentStmtLine, [.. currentTokens]));
                        currentTokens.Clear();
                    }

                    continuing = false;
                }
            }

            if (hasTrailingContinuation)
            {
                continuing = true;
                continue;
            }

            if (currentTokens.Count > 0)
            {
                statements.Add(new StaadStatement(currentStmtLine, [.. currentTokens]));
                currentTokens.Clear();
            }

            continuing = false;
        }

        if (currentTokens.Count > 0)
        {
            statements.Add(new StaadStatement(currentStmtLine, [.. currentTokens]));
        }

        return statements;
    }

    private static List<List<StaadToken>> TokenizeLine(
        string line,
        int lineNumber,
        List<ImportWarning> warnings,
        out bool hasTrailingContinuation)
    {
        var segments = new List<List<StaadToken>> { new() };
        var currentText = new StringBuilder();
        bool inQuotes = false;
        char quoteChar = '\0';
        bool tokenWasQuoted = false;

        void FlushToken()
        {
            if (currentText.Length > 0 || tokenWasQuoted)
            {
                segments[^1].Add(new StaadToken(currentText.ToString(), tokenWasQuoted, lineNumber));
                currentText.Clear();
                tokenWasQuoted = false;
            }
        }

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (inQuotes)
            {
                if (c == quoteChar)
                {
                    if (i + 1 < line.Length && line[i + 1] == quoteChar)
                    {
                        currentText.Append(quoteChar);
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentText.Append(c);
                }

                continue;
            }

            if (c == '\'' || c == '"')
            {
                if (currentText.Length > 0)
                {
                    FlushToken();
                }

                inQuotes = true;
                quoteChar = c;
                tokenWasQuoted = true;
                continue;
            }

            if (c == ';')
            {
                FlushToken();
                segments.Add([]);
                continue;
            }

            // Treat '*' at the start of a segment (after whitespace or ';') as a comment to end-of-line
            if (c == '*' && currentText.Length == 0 && !tokenWasQuoted && segments[^1].Count == 0)
            {
                break;
            }

            if (char.IsWhiteSpace(c) || c == ',')
            {
                FlushToken();
                continue;
            }

            currentText.Append(c);
        }

        if (inQuotes)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_UNTERMINATED_QUOTE",
                null,
                "Unterminated quoted string in STAAD command; closed at end of line."));
        }

        FlushToken();

        // STAAD trailing '-' continuation check: standalone unquoted '-' at the very end of the last segment
        hasTrailingContinuation = false;
        List<StaadToken> lastSeg = segments[^1];
        if (lastSeg.Count > 0 && !lastSeg[^1].WasQuoted && lastSeg[^1].Text == "-")
        {
            lastSeg.RemoveAt(lastSeg.Count - 1);
            hasTrailingContinuation = true;
        }

        return segments;
    }
}
