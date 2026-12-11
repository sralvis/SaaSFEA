using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SaaSFEA.Core.Model;

namespace SaaSFEA.IO.Catalogs;

/// <summary>
/// Provides fast case-insensitive and fuzzy lookup over embedded structural shape and material catalogs
/// (AISC v16.0, CISC/EN, NDS timber, and standard engineering materials).
/// </summary>
public sealed partial class ShapeCatalogService
{
    private static readonly Lazy<ShapeCatalogService> LazyDefault = new(() => new ShapeCatalogService());

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly string[] ShapeResourceNames =
    [
        "SaaSFEA.IO.Catalogs.aisc-v16-shapes.json.gz",
        "SaaSFEA.IO.Catalogs.cisc-en-shapes.json.gz",
        "SaaSFEA.IO.Catalogs.nds-timber-shapes.json.gz",
    ];

    private const string MaterialResourceName = "SaaSFEA.IO.Catalogs.standard-materials.json.gz";

    private readonly IReadOnlyList<CatalogShapeEntry> _shapes;
    private readonly IReadOnlyList<CatalogMaterialEntry> _materials;
    private readonly Dictionary<string, CatalogShapeEntry> _shapeExactIndex;
    private readonly Dictionary<string, CatalogShapeEntry> _shapeCompactIndex;
    private readonly Dictionary<string, CatalogMaterialEntry> _materialExactIndex;
    private readonly Dictionary<string, CatalogMaterialEntry> _materialCompactIndex;

    /// <summary>
    /// Gets the shared default <see cref="ShapeCatalogService"/> instance loaded from embedded catalogs.
    /// </summary>
    public static ShapeCatalogService Default => LazyDefault.Value;

    /// <summary>
    /// Gets all loaded structural shape entries across all embedded catalogs.
    /// </summary>
    public IReadOnlyList<CatalogShapeEntry> Shapes => _shapes;

    /// <summary>
    /// Gets all loaded engineering material entries from the embedded catalog.
    /// </summary>
    public IReadOnlyList<CatalogMaterialEntry> Materials => _materials;

    /// <summary>
    /// Initializes a new <see cref="ShapeCatalogService"/> by loading and indexing the embedded compressed JSON catalogs.
    /// </summary>
    public ShapeCatalogService()
    {
        Assembly assembly = typeof(ShapeCatalogService).Assembly;
        List<CatalogShapeEntry> shapes = [];
        foreach (string resourceName in ShapeResourceNames)
        {
            List<CatalogShapeEntry>? loaded = LoadGzipResource<List<CatalogShapeEntry>>(assembly, resourceName);
            if (loaded is not null)
            {
                shapes.AddRange(loaded);
            }
        }

        List<CatalogMaterialEntry> materials =
            LoadGzipResource<List<CatalogMaterialEntry>>(assembly, MaterialResourceName) ?? [];

        _shapes = shapes;
        _materials = materials;

        _shapeExactIndex = new Dictionary<string, CatalogShapeEntry>(shapes.Count * 3, StringComparer.OrdinalIgnoreCase);
        _shapeCompactIndex = new Dictionary<string, CatalogShapeEntry>(shapes.Count * 3, StringComparer.OrdinalIgnoreCase);

        foreach (CatalogShapeEntry shape in shapes)
        {
            IndexShapeKey(shape.Name, shape);
            foreach (string alias in shape.Aliases)
            {
                IndexShapeKey(alias, shape);
            }
        }

        _materialExactIndex = new Dictionary<string, CatalogMaterialEntry>(materials.Count * 4, StringComparer.OrdinalIgnoreCase);
        _materialCompactIndex = new Dictionary<string, CatalogMaterialEntry>(materials.Count * 4, StringComparer.OrdinalIgnoreCase);

        foreach (CatalogMaterialEntry material in materials)
        {
            IndexMaterialKey(material.Id, material);
            IndexMaterialKey(material.Name, material);
            foreach (string alias in material.Aliases)
            {
                IndexMaterialKey(alias, material);
            }
        }
    }

    /// <summary>
    /// Attempts an O(1) case-insensitive lookup (including normalized STAAD/RISA/SAP2000 aliases) for a shape.
    /// </summary>
    /// <param name="query">Section label (e.g., <c>W14X90</c>, <c>TABLE ST W14X90</c>, <c>HSS6x6x4</c>, <c>IPE 200</c>).</param>
    /// <param name="entry">The matched catalog entry when found.</param>
    /// <returns><c>true</c> if a match was found; otherwise <c>false</c>.</returns>
    public bool TryGetShape(string query, out CatalogShapeEntry? entry)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            entry = null;
            return false;
        }

        foreach (string candidate in GenerateNormalizedCandidates(query))
        {
            if (_shapeExactIndex.TryGetValue(candidate, out CatalogShapeEntry? found))
            {
                entry = found;
                return true;
            }
        }

        string compact = ToCompactAlphanumeric(NormalizeSoftwareLabel(query));
        if (compact.Length > 0 && _shapeCompactIndex.TryGetValue(compact, out CatalogShapeEntry? compactFound))
        {
            entry = compactFound;
            return true;
        }

        entry = null;
        return false;
    }

    /// <summary>
    /// Looks up a shape by name or software alias, throwing <see cref="KeyNotFoundException"/> if not found.
    /// </summary>
    /// <param name="query">Section label.</param>
    public CatalogShapeEntry GetShapeOrThrow(string query)
    {
        if (TryGetShape(query, out CatalogShapeEntry? entry) && entry is not null)
        {
            return entry;
        }

        throw new KeyNotFoundException($"Shape '{query}' was not found in the embedded structural catalogs.");
    }

    /// <summary>
    /// Attempts to resolve a shape by name or alias and convert it directly into a <see cref="CrossSection"/>.
    /// </summary>
    /// <param name="query">Section label.</param>
    /// <param name="section">The created <see cref="CrossSection"/> when found.</param>
    /// <param name="sectionId">Optional section ID override.</param>
    public bool TryCreateCrossSection(string query, out CrossSection? section, string? sectionId = null)
    {
        if (TryGetShape(query, out CatalogShapeEntry? entry) && entry is not null)
        {
            section = entry.ToCrossSection(sectionId);
            return true;
        }

        section = null;
        return false;
    }

    /// <summary>
    /// Attempts a fuzzy lookup for a structural shape, falling back to edit-distance similarity when exact/alias lookup misses.
    /// </summary>
    /// <param name="query">Input section name or label.</param>
    /// <param name="match">The best matching shape and similarity score in <c>[0, 1]</c>.</param>
    /// <param name="minSimilarity">Minimum normalized similarity required (default <c>0.65</c>).</param>
    public bool TryFindShapeFuzzy(string query, out ShapeMatchResult? match, double minSimilarity = 0.65)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            match = null;
            return false;
        }

        if (TryGetShape(query, out CatalogShapeEntry? exact) && exact is not null)
        {
            match = new ShapeMatchResult(exact, 1.0);
            return true;
        }

        string normalizedQuery = NormalizeSoftwareLabel(query);
        string compactQuery = ToCompactAlphanumeric(normalizedQuery);
        if (compactQuery.Length == 0)
        {
            match = null;
            return false;
        }

        CatalogShapeEntry? bestShape = null;
        double bestScore = 0.0;

        foreach (CatalogShapeEntry shape in _shapes)
        {
            double score = ComputeShapeSimilarity(normalizedQuery, compactQuery, shape);
            if (score > bestScore)
            {
                bestScore = score;
                bestShape = shape;
            }
        }

        if (bestShape is not null && bestScore >= minSimilarity)
        {
            match = new ShapeMatchResult(bestShape, bestScore);
            return true;
        }

        match = null;
        return false;
    }

    /// <summary>
    /// Searches shapes by substring/prefix and fuzzy similarity for UI autocomplete and filtering.
    /// </summary>
    /// <param name="query">Search text (empty returns the first <paramref name="maxResults"/> matching filters).</param>
    /// <param name="maxResults">Maximum number of results to return.</param>
    /// <param name="catalogFilter">Optional catalog filter (e.g., <c>AISC_16</c>, <c>EN</c>, <c>NDS_SAWN</c>).</param>
    /// <param name="shapeTypeFilter">Optional <see cref="CrossSectionShapeType"/> filter.</param>
    public IReadOnlyList<ShapeMatchResult> SearchShapes(
        string? query,
        int maxResults = 20,
        string? catalogFilter = null,
        CrossSectionShapeType? shapeTypeFilter = null)
    {
        if (maxResults <= 0)
        {
            return [];
        }

        IEnumerable<CatalogShapeEntry> filtered = _shapes;
        if (!string.IsNullOrWhiteSpace(catalogFilter))
        {
            filtered = filtered.Where(s => string.Equals(s.Catalog, catalogFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (shapeTypeFilter.HasValue)
        {
            filtered = filtered.Where(s => s.ShapeType == shapeTypeFilter.Value);
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return filtered
                .Take(maxResults)
                .Select(s => new ShapeMatchResult(s, 1.0))
                .ToList();
        }

        string normalizedQuery = NormalizeSoftwareLabel(query);
        string compactQuery = ToCompactAlphanumeric(normalizedQuery);

        List<ShapeMatchResult> scored = [];
        foreach (CatalogShapeEntry shape in filtered)
        {
            double score = ComputeShapeSimilarity(normalizedQuery, compactQuery, shape);
            if (score >= 0.45)
            {
                scored.Add(new ShapeMatchResult(shape, score));
            }
        }

        return scored
            .OrderByDescending(r => r.Similarity)
            .ThenBy(r => r.Shape.Name.Length)
            .ThenBy(r => r.Shape.Name, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }

    /// <summary>
    /// Attempts a case-insensitive lookup for an engineering material by ID, name, or alias.
    /// </summary>
    /// <param name="query">Material name or ID (e.g., <c>ASTM A992</c>, <c>A36</c>, <c>4000psi</c>, <c>6061-T6</c>).</param>
    /// <param name="entry">The matched material entry when found.</param>
    public bool TryGetMaterial(string query, out CatalogMaterialEntry? entry)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            entry = null;
            return false;
        }

        string normalized = query.Trim();
        if (_materialExactIndex.TryGetValue(normalized, out CatalogMaterialEntry? found))
        {
            entry = found;
            return true;
        }

        string compact = ToCompactAlphanumeric(normalized);
        if (compact.Length > 0 && _materialCompactIndex.TryGetValue(compact, out CatalogMaterialEntry? compactFound))
        {
            entry = compactFound;
            return true;
        }

        entry = null;
        return false;
    }

    /// <summary>
    /// Looks up a material by name, ID, or alias, throwing <see cref="KeyNotFoundException"/> if not found.
    /// </summary>
    /// <param name="query">Material name or ID.</param>
    public CatalogMaterialEntry GetMaterialOrThrow(string query)
    {
        if (TryGetMaterial(query, out CatalogMaterialEntry? entry) && entry is not null)
        {
            return entry;
        }

        throw new KeyNotFoundException($"Material '{query}' was not found in the embedded material catalog.");
    }

    /// <summary>
    /// Attempts to resolve a material by name or alias and convert it into a <see cref="Material"/>.
    /// </summary>
    /// <param name="query">Material name or ID.</param>
    /// <param name="material">The created <see cref="Material"/> when found.</param>
    /// <param name="materialId">Optional material ID override.</param>
    public bool TryCreateMaterial(string query, out Material? material, string? materialId = null)
    {
        if (TryGetMaterial(query, out CatalogMaterialEntry? entry) && entry is not null)
        {
            material = entry.ToMaterial(materialId);
            return true;
        }

        material = null;
        return false;
    }

    private void IndexShapeKey(string key, CatalogShapeEntry shape)
    {
        string normalized = NormalizeSoftwareLabel(key);
        _shapeExactIndex.TryAdd(normalized, shape);

        string compact = ToCompactAlphanumeric(normalized);
        if (compact.Length > 0)
        {
            _shapeCompactIndex.TryAdd(compact, shape);
        }
    }

    private void IndexMaterialKey(string key, CatalogMaterialEntry material)
    {
        string trimmed = key.Trim();
        _materialExactIndex.TryAdd(trimmed, material);

        string compact = ToCompactAlphanumeric(trimmed);
        if (compact.Length > 0)
        {
            _materialCompactIndex.TryAdd(compact, material);
        }
    }

    private static IEnumerable<string> GenerateNormalizedCandidates(string rawQuery)
    {
        string normalized = NormalizeSoftwareLabel(rawQuery);
        yield return normalized;

        // Normalize decimal thicknesses to fractions for HSS / L (e.g. 0.25, .25, 0.250 -> 1/4)
        string fractionized = NormalizeDecimalThicknessToFraction(normalized);
        if (!string.Equals(fractionized, normalized, StringComparison.Ordinal))
        {
            yield return fractionized;
        }

        // Handle STAAD compact angle notation e.g. L40404 -> L4X4X1/4, L60406 -> L6X4X3/8, L25254 -> L2-1/2X2-1/2X1/4
        Match staadAngle = StaadAngleRegex().Match(normalized);
        if (staadAngle.Success)
        {
            string leg1 = DecodeStaadAngleLeg(staadAngle.Groups[1].Value);
            string leg2 = DecodeStaadAngleLeg(staadAngle.Groups[2].Value);
            string thk = DecodeSixteenthsToFraction(staadAngle.Groups[3].Value);
            yield return $"L{leg1}X{leg2}X{thk}";
        }

        // Handle RISA/STAAD 16ths suffix on HSS or L (e.g., HSS6X6X4 -> HSS6X6X1/4, L4X4X4 -> L4X4X1/4)
        Match sixteenths = SixteenthsSuffixRegex().Match(normalized);
        if (sixteenths.Success)
        {
            string prefix = sixteenths.Groups[1].Value;
            string fraction = DecodeSixteenthsToFraction(sixteenths.Groups[2].Value);
            yield return $"{prefix}X{fraction}";
        }

        // Handle EN HE200A / HE200B -> HEA200 / HEB200
        Match enHe = EnHeRegex().Match(normalized);
        if (enHe.Success)
        {
            yield return $"HE{enHe.Groups[2].Value}{enHe.Groups[1].Value}";
        }
    }

    private static string NormalizeSoftwareLabel(string raw)
    {
        string s = raw.Trim().ToUpperInvariant();

        // Strip STAAD TABLE ST / TABLE / ST prefixes
        if (s.StartsWith("TABLE ST ", StringComparison.Ordinal))
        {
            s = s[9..].TrimStart();
        }
        else if (s.StartsWith("TABLE ", StringComparison.Ordinal))
        {
            s = s[6..].TrimStart();
        }
        else if (s.StartsWith("ST ", StringComparison.Ordinal))
        {
            s = s[3..].TrimStart();
        }

        // Replace Unicode multiplication sign and asterisk with X, underscores with empty/space
        s = s.Replace('\u00D7', 'X').Replace('*', 'X').Replace("_", string.Empty);

        // Collapse whitespace around X and remove internal spaces
        s = WhitespaceRegex().Replace(s, string.Empty);

        // STAAD HSST -> HSS
        if (s.StartsWith("HSST", StringComparison.Ordinal))
        {
            s = "HSS" + s[4..];
        }

        return s;
    }

    private static string NormalizeDecimalThicknessToFraction(string s)
    {
        return s
            .Replace("X0.125", "X1/8", StringComparison.Ordinal)
            .Replace("X.125", "X1/8", StringComparison.Ordinal)
            .Replace("X0.1875", "X3/16", StringComparison.Ordinal)
            .Replace("X0.188", "X3/16", StringComparison.Ordinal)
            .Replace("X.188", "X3/16", StringComparison.Ordinal)
            .Replace("X0.250", "X1/4", StringComparison.Ordinal)
            .Replace("X0.25", "X1/4", StringComparison.Ordinal)
            .Replace("X.25", "X1/4", StringComparison.Ordinal)
            .Replace("X0.375", "X3/8", StringComparison.Ordinal)
            .Replace("X.375", "X3/8", StringComparison.Ordinal)
            .Replace("X0.500", "X1/2", StringComparison.Ordinal)
            .Replace("X0.50", "X1/2", StringComparison.Ordinal)
            .Replace("X0.5", "X1/2", StringComparison.Ordinal)
            .Replace("X.5", "X1/2", StringComparison.Ordinal)
            .Replace("X0.750", "X3/4", StringComparison.Ordinal)
            .Replace("X0.75", "X3/4", StringComparison.Ordinal)
            .Replace("X.75", "X3/4", StringComparison.Ordinal);
    }

    private static string DecodeStaadAngleLeg(string twoDigits)
    {
        int tenths = int.Parse(twoDigits, System.Globalization.CultureInfo.InvariantCulture);
        return tenths switch
        {
            25 => "2-1/2",
            35 => "3-1/2",
            _ => (tenths / 10).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    private static string DecodeSixteenthsToFraction(string value)
    {
        return value switch
        {
            "2" or "02" => "1/8",
            "3" or "03" => "3/16",
            "4" or "04" => "1/4",
            "5" or "05" => "5/16",
            "6" or "06" => "3/8",
            "8" or "08" => "1/2",
            "10" => "5/8",
            "12" => "3/4",
            _ => value,
        };
    }

    private static string ToCompactAlphanumeric(string s)
    {
        StringBuilder sb = new(s.Length);
        foreach (char c in s)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToUpperInvariant(c));
            }
        }

        return sb.ToString();
    }

    private static double ComputeShapeSimilarity(string normalizedQuery, string compactQuery, CatalogShapeEntry shape)
    {
        string target = shape.Name;
        string compactTarget = ToCompactAlphanumeric(target);

        if (string.Equals(normalizedQuery, target, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(compactQuery, compactTarget, StringComparison.OrdinalIgnoreCase))
        {
            return 1.0;
        }

        double best = ScorePair(compactQuery, compactTarget);
        foreach (string alias in shape.Aliases)
        {
            string compactAlias = ToCompactAlphanumeric(alias);
            double aliasScore = ScorePair(compactQuery, compactAlias);
            if (aliasScore > best)
            {
                best = aliasScore;
            }
        }

        return best;
    }

    private static double ScorePair(string query, string target)
    {
        if (query.Length == 0 || target.Length == 0)
        {
            return 0.0;
        }

        if (string.Equals(query, target, StringComparison.OrdinalIgnoreCase))
        {
            return 1.0;
        }

        if (target.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 0.88 + (0.10 * query.Length / target.Length);
        }

        if (target.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return 0.78 + (0.10 * query.Length / target.Length);
        }

        int maxLen = Math.Max(query.Length, target.Length);
        int dist = LevenshteinDistance(query, target);
        int commonPrefix = 0;
        int minLen = Math.Min(query.Length, target.Length);
        while (commonPrefix < minLen && char.ToUpperInvariant(query[commonPrefix]) == char.ToUpperInvariant(target[commonPrefix]))
        {
            commonPrefix++;
        }

        double baseScore = Math.Max(0.0, 1.0 - ((double)dist / maxLen));
        double prefixTieBreaker = 0.01 * commonPrefix / maxLen;
        return Math.Min(0.99, baseScore + prefixTieBreaker);
    }

    private static int LevenshteinDistance(string a, string b)
    {
        int n = a.Length;
        int m = b.Length;
        if (n == 0)
        {
            return m;
        }

        if (m == 0)
        {
            return n;
        }

        int[] prev = new int[m + 1];
        int[] curr = new int[m + 1];
        for (int j = 0; j <= m; j++)
        {
            prev[j] = j;
        }

        for (int i = 1; i <= n; i++)
        {
            curr[0] = i;
            char ca = char.ToUpperInvariant(a[i - 1]);
            for (int j = 1; j <= m; j++)
            {
                char cb = char.ToUpperInvariant(b[j - 1]);
                int cost = ca == cb ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[m];
    }

    private static T? LoadGzipResource<T>(Assembly assembly, string resourceName)
    {
        using Stream? stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded catalog resource '{resourceName}' was not found.");
        using GZipStream gzip = new(stream, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<T>(gzip, JsonOptions);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"^L(\d{2})(\d{2})(\d{1,2})$")]
    private static partial Regex StaadAngleRegex();

    [GeneratedRegex(@"^((?:HSS|L)[^X]+X[^X]+)X(\d{1,2})$")]
    private static partial Regex SixteenthsSuffixRegex();

    [GeneratedRegex(@"^HE(\d+)([AB])$")]
    private static partial Regex EnHeRegex();
}
