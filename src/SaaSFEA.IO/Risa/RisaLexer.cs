using System.Globalization;
using System.Text;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Represents a single semicolon-delimited record parsed from a RISA ASCII section.
/// </summary>
internal sealed record RisaRecord(
    int LineNumber,
    IReadOnlyList<string> Fields,
    IReadOnlyList<bool> WasQuoted);

/// <summary>
/// Represents a bracketed RISA ASCII section block (e.g. <c>[.NODES]</c>) and its records.
/// </summary>
internal sealed class RisaSectionBlock
{
    public string RawHeader { get; }
    public string NormalizedName { get; }
    public int HeaderLineNumber { get; }
    public List<RisaRecord> Records { get; } = [];

    public RisaSectionBlock(string rawHeader, string normalizedName, int headerLineNumber)
    {
        RawHeader = rawHeader;
        NormalizedName = normalizedName;
        HeaderLineNumber = headerLineNumber;
    }
}

/// <summary>
/// Holds all tokenized sections and detected format metadata from a RISA <c>.r3d</c> / <c>.r2d</c> file.
/// </summary>
internal sealed record RisaLexResult(
    RisaFileType DetectedFileType,
    List<RisaSectionBlock> Sections);

/// <summary>
/// Tokenizes RISA-3D (<c>.r3d</c>) and RISA-2D (<c>.r2d</c>) ASCII files with support for
/// bracketed section headers, semicolon-delimited fields, double-slash (<c>//</c>) comments,
/// and quoted shape/identifier strings.
/// </summary>
internal static class RisaLexer
{
    private static readonly HashSet<string> MultiColumnSections = new(StringComparer.Ordinal)
    {
        "NODES",
        "BOUNDARY_CONDITIONS",
        "MATERIALS",
        "SECTION_SETS",
        "MEMBERS",
        "PLATES",
        "BASIC_LOAD_CASES",
        "JOINT_LOADS",
        "POINT_LOADS",
        "DISTRIBUTED_LOADS",
        "LOAD_COMBINATIONS",
    };

    public static RisaLexResult Parse(TextReader reader, List<ImportWarning> warnings)
    {
        var sections = new List<RisaSectionBlock>();
        RisaSectionBlock? currentSection = null;
        RisaFileType detectedType = RisaFileType.Auto;

        int lineNumber = 0;
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            lineNumber++;
            string cleanLine = StripDoubleSlashComment(rawLine).Trim();
            if (cleanLine.Length == 0)
            {
                continue;
            }

            if (TryParseHeader(cleanLine, out string rawHeader, out string normalized))
            {
                if (normalized is "RISA3D" or "RISA-3D")
                {
                    detectedType = RisaFileType.Risa3D;
                }
                else if (normalized is "RISA2D" or "RISA-2D")
                {
                    detectedType = RisaFileType.Risa2D;
                }

                currentSection = new RisaSectionBlock(rawHeader, normalized, lineNumber);
                sections.Add(currentSection);
                continue;
            }

            if (currentSection is null)
            {
                // Pre-section preamble lines (e.g., RISA version banner without brackets)
                if (cleanLine.Contains("RISA-2D", StringComparison.OrdinalIgnoreCase))
                {
                    detectedType = RisaFileType.Risa2D;
                }
                else if (cleanLine.Contains("RISA-3D", StringComparison.OrdinalIgnoreCase))
                {
                    detectedType = RisaFileType.Risa3D;
                }

                continue;
            }

            RisaRecord record = ParseSemicolonRecord(cleanLine, lineNumber, currentSection.RawHeader, warnings);
            if (record.Fields.Count == 0)
            {
                continue;
            }

            // Skip optional RISA integer row-count line at the very start of multi-column sections (e.g., "4;")
            if (currentSection.Records.Count == 0 &&
                MultiColumnSections.Contains(currentSection.NormalizedName) &&
                record.Fields.Count == 1 &&
                !record.WasQuoted[0] &&
                int.TryParse(record.Fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            currentSection.Records.Add(record);
        }

        return new RisaLexResult(detectedType, sections);
    }

    public static string NormalizeSectionName(string rawHeader)
    {
        string inner = rawHeader.Trim();
        if (inner.StartsWith('[') && inner.EndsWith(']') && inner.Length >= 2)
        {
            inner = inner[1..^1].Trim();
        }

        if (inner.StartsWith('.'))
        {
            inner = inner[1..].Trim();
        }

        var sb = new StringBuilder(inner.Length);
        bool prevUnderscore = false;
        foreach (char c in inner)
        {
            if (char.IsWhiteSpace(c) || c == '_')
            {
                if (!prevUnderscore && sb.Length > 0)
                {
                    sb.Append('_');
                    prevUnderscore = true;
                }
            }
            else
            {
                sb.Append(char.ToUpperInvariant(c));
                prevUnderscore = false;
            }
        }

        string normalized = sb.ToString().TrimEnd('_');
        return normalized switch
        {
            "JOINTS" => "NODES",
            "BOUNDARYCONDITIONS" or "SUPPORTS" => "BOUNDARY_CONDITIONS",
            "MATERIAL_PROPERTIES" or "MATS" => "MATERIALS",
            "SECTIONSETS" or "SECTIONS" or "SHAPE_SETS" => "SECTION_SETS",
            "BEAMS" => "MEMBERS",
            "BASICLOADCASES" or "BLC" or "LOAD_CASES" => "BASIC_LOAD_CASES",
            "JOINTLOADS" or "NODAL_LOADS" => "JOINT_LOADS",
            "POINTLOADS" or "MEMBER_POINT_LOADS" => "POINT_LOADS",
            "DISTRIBUTEDLOADS" or "MEMBER_DISTRIBUTED_LOADS" => "DISTRIBUTED_LOADS",
            "LOADCOMBINATIONS" or "COMBINATIONS" => "LOAD_COMBINATIONS",
            "END_OF_FILE" or "EOF" => "END",
            _ => normalized,
        };
    }

    private static bool TryParseHeader(string line, out string rawHeader, out string normalizedName)
    {
        if (line.StartsWith('[') && line.EndsWith(']') && line.Length >= 3)
        {
            rawHeader = line;
            normalizedName = NormalizeSectionName(line);
            return true;
        }

        rawHeader = string.Empty;
        normalizedName = string.Empty;
        return false;
    }

    private static string StripDoubleSlashComment(string line)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    i++;
                    continue;
                }

                if (inQuotes && i > 0 && line[i - 1] == '\\')
                {
                    continue;
                }

                inQuotes = !inQuotes;
            }
            else if (!inQuotes && c == '/' && i + 1 < line.Length && line[i + 1] == '/')
            {
                return line[..i];
            }
        }

        return line;
    }

    private static RisaRecord ParseSemicolonRecord(
        string line,
        int lineNumber,
        string sectionHeader,
        List<ImportWarning> warnings)
    {
        var fields = new List<string>();
        var wasQuoted = new List<bool>();
        var current = new StringBuilder();

        bool inQuotes = false;
        bool fieldQuoted = false;
        bool endedWithTrailingDelimiter = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < line.Length && (line[i + 1] == '"' || line[i + 1] == '\\'))
                {
                    current.Append(line[i + 1]);
                    i++;
                }
                else if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(c);
                }

                continue;
            }

            if (c == '"')
            {
                inQuotes = true;
                fieldQuoted = true;
                endedWithTrailingDelimiter = false;
                continue;
            }

            if (c == ';')
            {
                fields.Add(fieldQuoted ? current.ToString() : current.ToString().Trim());
                wasQuoted.Add(fieldQuoted);
                current.Clear();
                fieldQuoted = false;
                endedWithTrailingDelimiter = i == line.Length - 1;
                continue;
            }

            endedWithTrailingDelimiter = false;
            current.Append(c);
        }

        if (inQuotes)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "RISA_UNTERMINATED_QUOTE",
                sectionHeader,
                "Unterminated double-quoted string in RISA record; closed at end of line."));
        }

        if (!endedWithTrailingDelimiter)
        {
            string tail = fieldQuoted ? current.ToString() : current.ToString().Trim();
            if (tail.Length > 0 || fieldQuoted || fields.Count > 0)
            {
                fields.Add(tail);
                wasQuoted.Add(fieldQuoted);
            }
        }

        return new RisaRecord(lineNumber, fields, wasQuoted);
    }
}
