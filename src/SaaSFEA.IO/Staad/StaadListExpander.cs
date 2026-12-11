using System.Globalization;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Expands STAAD.Pro <c>TO</c>, <c>BY</c>, <c>ALL</c>, and group selection lists
/// for joints, members, and elements.
/// </summary>
internal static class StaadListExpander
{
    public static List<string> ExpandSelectionList(
        IReadOnlyList<StaadToken> tokens,
        int startIndex,
        int endExclusive,
        IReadOnlyCollection<string> orderedKnownIds,
        IReadOnlyDictionary<string, List<string>> groups,
        string entityKind,
        int lineNumber,
        string sectionName,
        List<ImportWarning> warnings)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void AddIfKnown(string id, bool warnIfMissing)
        {
            if (orderedKnownIds.Contains(id, StringComparer.Ordinal))
            {
                if (seen.Add(id))
                {
                    result.Add(id);
                }
            }
            else if (warnIfMissing)
            {
                warnings.Add(new ImportWarning(
                    lineNumber,
                    "STAAD_UNKNOWN_ENTITY_REF",
                    sectionName,
                    $"Referenced {entityKind} '{id}' has not been defined yet."));
            }
        }

        int i = startIndex;
        while (i < endExclusive)
        {
            string raw = tokens[i].Text;
            string upper = raw.ToUpperInvariant();

            if (upper is "LIST" or "MEMB" or "MEMBER" or "JOINT" or "JOINTS" or "MEMBERS")
            {
                i++;
                continue;
            }

            if (upper == "ALL")
            {
                foreach (string knownId in orderedKnownIds)
                {
                    if (seen.Add(knownId))
                    {
                        result.Add(knownId);
                    }
                }

                i++;
                continue;
            }

            if (raw.StartsWith('_') && groups.TryGetValue(raw, out List<string>? groupIds))
            {
                foreach (string gid in groupIds)
                {
                    AddIfKnown(gid, warnIfMissing: true);
                }

                i++;
                continue;
            }

            // Range: <start> TO <end> [BY <step>]
            if (i + 2 < endExclusive &&
                tokens[i + 1].Text.Equals("TO", StringComparison.OrdinalIgnoreCase) &&
                TryParseInt(raw, out int startId) &&
                TryParseInt(tokens[i + 2].Text, out int endId))
            {
                int step = startId <= endId ? 1 : -1;
                int nextIdx = i + 3;

                if (nextIdx + 1 < endExclusive &&
                    tokens[nextIdx].Text.Equals("BY", StringComparison.OrdinalIgnoreCase) &&
                    TryParseInt(tokens[nextIdx + 1].Text, out int explicitStep) &&
                    explicitStep != 0)
                {
                    step = startId <= endId ? Math.Abs(explicitStep) : -Math.Abs(explicitStep);
                    nextIdx += 2;
                }

                int matchedInRange = 0;
                if (step > 0)
                {
                    for (int id = startId; id <= endId; id += step)
                    {
                        string idStr = id.ToString(CultureInfo.InvariantCulture);
                        if (orderedKnownIds.Contains(idStr, StringComparer.Ordinal))
                        {
                            matchedInRange++;
                            if (seen.Add(idStr))
                            {
                                result.Add(idStr);
                            }
                        }
                    }
                }
                else
                {
                    for (int id = startId; id >= endId; id += step)
                    {
                        string idStr = id.ToString(CultureInfo.InvariantCulture);
                        if (orderedKnownIds.Contains(idStr, StringComparer.Ordinal))
                        {
                            matchedInRange++;
                            if (seen.Add(idStr))
                            {
                                result.Add(idStr);
                            }
                        }
                    }
                }

                if (matchedInRange == 0)
                {
                    warnings.Add(new ImportWarning(
                        lineNumber,
                        "STAAD_EMPTY_RANGE",
                        sectionName,
                        $"Range '{startId} TO {endId}' matched zero defined {entityKind}s."));
                }

                i = nextIdx;
                continue;
            }

            AddIfKnown(raw, warnIfMissing: true);
            i++;
        }

        return result;
    }

    public static bool TryParseInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    public static bool TryParseDouble(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value);
}
