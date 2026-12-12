using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Represents a standard ASTM A615 / A706 deformed reinforcing bar size with nominal diameter,
/// cross-sectional area, and linear unit weight.
/// </summary>
public sealed record Aci318RebarSize
{
    private const double PoundsPerFootToKilogramsPerMeter = 1.4881639435695542;

    /// <summary>
    /// Initializes a new <see cref="Aci318RebarSize"/>.
    /// </summary>
    /// <param name="barNumber">US customary bar number (e.g., 3 through 18).</param>
    /// <param name="metricDesignation">Equivalent ASTM metric designation (e.g., "10", "25", "57").</param>
    /// <param name="diameterInches">Nominal bar diameter in inches.</param>
    /// <param name="areaSquareInches">Nominal cross-sectional area in square inches.</param>
    /// <param name="weightPerFootLb">Nominal linear weight in pounds per foot (<c>lb/ft</c>).</param>
    public Aci318RebarSize(
        int barNumber,
        string metricDesignation,
        double diameterInches,
        double areaSquareInches,
        double weightPerFootLb)
    {
        GeometryGuard.EnsurePositive(barNumber, nameof(barNumber));
        ArgumentException.ThrowIfNullOrWhiteSpace(metricDesignation);
        GeometryGuard.EnsurePositive(diameterInches, nameof(diameterInches));
        GeometryGuard.EnsurePositive(areaSquareInches, nameof(areaSquareInches));
        GeometryGuard.EnsurePositive(weightPerFootLb, nameof(weightPerFootLb));

        BarNumber = barNumber;
        Designation = $"#{barNumber}";
        MetricDesignation = metricDesignation;
        Diameter = Length.FromInches(diameterInches);
        Area = Area.FromSquareInches(areaSquareInches);
        WeightPerFootLb = weightPerFootLb;
        MassPerMeterKg = weightPerFootLb * PoundsPerFootToKilogramsPerMeter;
        WeightPerLength = Force.FromPounds(weightPerFootLb) / Length.FromFeet(1.0);
    }

    /// <summary>Gets the US customary bar number (3, 4, 5, 6, 7, 8, 9, 10, 11, 14, or 18).</summary>
    public int BarNumber { get; }

    /// <summary>Gets the US customary bar designation (e.g., <c>#8</c>).</summary>
    public string Designation { get; }

    /// <summary>Gets the ASTM metric bar designation (e.g., <c>25</c> for <c>#8</c>).</summary>
    public string MetricDesignation { get; }

    /// <summary>Gets the nominal bar diameter (<c>d_b</c>).</summary>
    public Length Diameter { get; }

    /// <summary>Gets the nominal cross-sectional area (<c>A_b</c>).</summary>
    public Area Area { get; }

    /// <summary>Gets the nominal unit weight in pounds per foot (<c>lb/ft</c>).</summary>
    public double WeightPerFootLb { get; }

    /// <summary>Gets the nominal linear mass in kilograms per meter (<c>kg/m</c>).</summary>
    public double MassPerMeterKg { get; }

    /// <summary>Gets the nominal weight per unit length as a strongly-typed <see cref="DistributedLoad"/> (<c>N/m</c>).</summary>
    public DistributedLoad WeightPerLength { get; }

    /// <summary>Computes the total cross-sectional area for <paramref name="barCount"/> bars of this size.</summary>
    public Area TotalArea(int barCount)
    {
        GeometryGuard.EnsureNonNegative(barCount, nameof(barCount));
        return Area * barCount;
    }

    /// <summary>Computes the total linear weight in pounds per foot for <paramref name="barCount"/> bars of this size.</summary>
    public double TotalWeightPerFootLb(int barCount)
    {
        GeometryGuard.EnsureNonNegative(barCount, nameof(barCount));
        return WeightPerFootLb * barCount;
    }

    /// <inheritdoc />
    public override string ToString() => Designation;
}

/// <summary>
/// Catalog of standard ASTM A615 / A706 deformed reinforcing bar sizes (<c>#3</c> through <c>#18</c>).
/// </summary>
public static class Aci318RebarCatalog
{
    /// <summary>ASTM #3 bar (Metric 10): d_b = 0.375 in, A_b = 0.11 in², w = 0.376 lb/ft.</summary>
    public static Aci318RebarSize No3 { get; } = new(3, "10", 0.375, 0.11, 0.376);

    /// <summary>ASTM #4 bar (Metric 13): d_b = 0.500 in, A_b = 0.20 in², w = 0.668 lb/ft.</summary>
    public static Aci318RebarSize No4 { get; } = new(4, "13", 0.500, 0.20, 0.668);

    /// <summary>ASTM #5 bar (Metric 16): d_b = 0.625 in, A_b = 0.31 in², w = 1.043 lb/ft.</summary>
    public static Aci318RebarSize No5 { get; } = new(5, "16", 0.625, 0.31, 1.043);

    /// <summary>ASTM #6 bar (Metric 19): d_b = 0.750 in, A_b = 0.44 in², w = 1.502 lb/ft.</summary>
    public static Aci318RebarSize No6 { get; } = new(6, "19", 0.750, 0.44, 1.502);

    /// <summary>ASTM #7 bar (Metric 22): d_b = 0.875 in, A_b = 0.60 in², w = 2.044 lb/ft.</summary>
    public static Aci318RebarSize No7 { get; } = new(7, "22", 0.875, 0.60, 2.044);

    /// <summary>ASTM #8 bar (Metric 25): d_b = 1.000 in, A_b = 0.79 in², w = 2.670 lb/ft.</summary>
    public static Aci318RebarSize No8 { get; } = new(8, "25", 1.000, 0.79, 2.670);

    /// <summary>ASTM #9 bar (Metric 29): d_b = 1.128 in, A_b = 1.00 in², w = 3.400 lb/ft.</summary>
    public static Aci318RebarSize No9 { get; } = new(9, "29", 1.128, 1.00, 3.400);

    /// <summary>ASTM #10 bar (Metric 32): d_b = 1.270 in, A_b = 1.27 in², w = 4.303 lb/ft.</summary>
    public static Aci318RebarSize No10 { get; } = new(10, "32", 1.270, 1.27, 4.303);

    /// <summary>ASTM #11 bar (Metric 36): d_b = 1.410 in, A_b = 1.56 in², w = 5.313 lb/ft.</summary>
    public static Aci318RebarSize No11 { get; } = new(11, "36", 1.410, 1.56, 5.313);

    /// <summary>ASTM #14 bar (Metric 43): d_b = 1.693 in, A_b = 2.25 in², w = 7.650 lb/ft.</summary>
    public static Aci318RebarSize No14 { get; } = new(14, "43", 1.693, 2.25, 7.650);

    /// <summary>ASTM #18 bar (Metric 57): d_b = 2.257 in, A_b = 4.00 in², w = 13.600 lb/ft.</summary>
    public static Aci318RebarSize No18 { get; } = new(18, "57", 2.257, 4.00, 13.600);

    private static readonly Dictionary<int, Aci318RebarSize> ByNumber = new()
    {
        [3] = No3,
        [4] = No4,
        [5] = No5,
        [6] = No6,
        [7] = No7,
        [8] = No8,
        [9] = No9,
        [10] = No10,
        [11] = No11,
        [14] = No14,
        [18] = No18,
    };

    /// <summary>Gets all 11 standard ASTM A615 / A706 bar sizes ordered from <c>#3</c> to <c>#18</c>.</summary>
    public static IReadOnlyList<Aci318RebarSize> All { get; } =
    [
        No3, No4, No5, No6, No7, No8, No9, No10, No11, No14, No18,
    ];

    /// <summary>Gets common longitudinal beam flexural bar sizes (<c>#4</c> through <c>#11</c>).</summary>
    public static IReadOnlyList<Aci318RebarSize> CommonBeamBars { get; } =
    [
        No4, No5, No6, No7, No8, No9, No10, No11,
    ];

    /// <summary>Gets the standard bar size for the specified ASTM bar number.</summary>
    /// <param name="barNumber">US customary bar number (3–11, 14, or 18).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="barNumber"/> is not a standard ASTM size.</exception>
    public static Aci318RebarSize GetByNumber(int barNumber)
    {
        if (ByNumber.TryGetValue(barNumber, out Aci318RebarSize? size))
        {
            return size;
        }

        throw new ArgumentOutOfRangeException(
            nameof(barNumber),
            barNumber,
            "Bar number must be a standard ASTM A615/A706 size (#3–#11, #14, or #18).");
    }

    /// <summary>Attempts to look up a standard bar size by its ASTM bar number.</summary>
    public static bool TryGetByNumber(int barNumber, out Aci318RebarSize? size) =>
        ByNumber.TryGetValue(barNumber, out size);

    /// <summary>Gets the standard bar size for a designation string such as <c>"#8"</c> or <c>"8"</c>.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="designation"/> does not match a standard ASTM size.</exception>
    public static Aci318RebarSize GetByDesignation(string designation)
    {
        if (TryGetByDesignation(designation, out Aci318RebarSize? size) && size is not null)
        {
            return size;
        }

        throw new ArgumentException(
            $"Unknown ASTM rebar designation '{designation}'. Expected #3 through #11, #14, or #18.",
            nameof(designation));
    }

    /// <summary>Attempts to parse a designation string such as <c>"#8"</c> or <c>"8"</c> into a standard bar size.</summary>
    public static bool TryGetByDesignation(string? designation, out Aci318RebarSize? size)
    {
        size = null;
        if (string.IsNullOrWhiteSpace(designation))
        {
            return false;
        }

        ReadOnlySpan<char> span = designation.AsSpan().Trim();
        if (span.Length > 0 && span[0] == '#')
        {
            span = span[1..].Trim();
        }

        return int.TryParse(span, out int number) && ByNumber.TryGetValue(number, out size);
    }
}
