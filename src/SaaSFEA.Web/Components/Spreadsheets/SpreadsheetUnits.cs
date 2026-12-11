using System.Globalization;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Identifies the physical dimension associated with a spreadsheet column for unit-aware headers
/// and live unit conversion from canonical SI values.
/// </summary>
public enum SpreadsheetUnitKind
{
    /// <summary>Dimensionless quantity or non-numeric column.</summary>
    None = 0,

    /// <summary>Length or nodal coordinate (<c>m</c> in SI).</summary>
    Length = 1,

    /// <summary>Concentrated force (<c>N</c> in SI).</summary>
    Force = 2,

    /// <summary>Bending or torsional moment (<c>N·m</c> in SI).</summary>
    Moment = 3,

    /// <summary>Stress, pressure, or elastic/shear modulus (<c>Pa</c> in SI).</summary>
    Stress = 4,

    /// <summary>Distributed line load intensity (<c>N/m</c> in SI).</summary>
    DistributedLoad = 5,

    /// <summary>Cross-sectional area (<c>m²</c> in SI).</summary>
    Area = 6,

    /// <summary>Second moment of area or torsional constant (<c>m⁴</c> in SI).</summary>
    Inertia = 7,

    /// <summary>Elastic or plastic section modulus (<c>m³</c> in SI).</summary>
    SectionModulus = 8,

    /// <summary>Planar angle or member roll angle (<c>rad</c> in SI).</summary>
    Angle = 9,

    /// <summary>Translational elastic spring stiffness (<c>N/m</c> in SI).</summary>
    TranslationalSpring = 10,

    /// <summary>Rotational elastic spring stiffness (<c>N·m/rad</c> in SI).</summary>
    RotationalSpring = 11,

    /// <summary>Mass density (<c>kg/m³</c> in SI).</summary>
    Density = 12,

    /// <summary>Uniform temperature change delta (<c>ΔK</c> in SI).</summary>
    TemperatureDelta = 13,

    /// <summary>Cross-sectional thermal gradient (<c>ΔK/m</c> in SI).</summary>
    ThermalGradient = 14,

    /// <summary>Linear coefficient of thermal expansion (<c>1/K</c> in SI).</summary>
    ThermalExpansion = 15,

    /// <summary>Warping constant (<c>m⁶</c> in SI).</summary>
    WarpingConstant = 16,

    /// <summary>Plate/shell bending moment per unit width (<c>N·m/m</c> in SI).</summary>
    MomentPerLength = 17,

    /// <summary>Surface area load pressure (<c>Pa = N/m²</c> in SI).</summary>
    SurfacePressure = 18,
}

/// <summary>
/// Represents a selectable display/input unit option for a specific physical dimension.
/// </summary>
/// <param name="Code">Stable option key used in HTML select values.</param>
/// <param name="Symbol">User-facing unit symbol rendered inline in the column header.</param>
/// <param name="ScaleToSi">Multiplicative factor converting a display value to canonical SI (<c>si = display * ScaleToSi</c>).</param>
public sealed record SpreadsheetUnitOption(
    string Code,
    string Symbol,
    double ScaleToSi)
{
    /// <summary>Converts a canonical SI value to this display unit.</summary>
    public double FromSi(double siValue) => siValue / ScaleToSi;

    /// <summary>Converts a value in this display unit to canonical SI.</summary>
    public double ToSi(double displayValue) => displayValue * ScaleToSi;
}

/// <summary>
/// Provides available unit options and preset defaults for every <see cref="SpreadsheetUnitKind"/>,
/// anchored to <see cref="SaaSFEA.Core.Units"/> canonical conversion factors.
/// </summary>
public static class SpreadsheetUnitCatalog
{
    private const double FootToMeter = 0.3048;
    private const double InchToMeter = 0.0254;
    private const double PoundMassToKg = 0.45359237;
    private const double KelvinPerFahrenheitDelta = 5.0 / 9.0;

    private static readonly IReadOnlyList<SpreadsheetUnitOption> LengthOptions =
    [
        Create("ft", UnitSystem.GetSymbol(LengthUnit.Foot), Length.From(1.0, LengthUnit.Foot).Meters),
        Create("in", UnitSystem.GetSymbol(LengthUnit.Inch), Length.From(1.0, LengthUnit.Inch).Meters),
        Create("m", UnitSystem.GetSymbol(LengthUnit.Meter), Length.From(1.0, LengthUnit.Meter).Meters),
        Create("mm", UnitSystem.GetSymbol(LengthUnit.Millimeter), Length.From(1.0, LengthUnit.Millimeter).Meters),
        Create("cm", UnitSystem.GetSymbol(LengthUnit.Centimeter), Length.From(1.0, LengthUnit.Centimeter).Meters),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> ForceOptions =
    [
        Create("kip", UnitSystem.GetSymbol(ForceUnit.Kip), Force.From(1.0, ForceUnit.Kip).Newtons),
        Create("lb", UnitSystem.GetSymbol(ForceUnit.PoundForce), Force.From(1.0, ForceUnit.PoundForce).Newtons),
        Create("kN", UnitSystem.GetSymbol(ForceUnit.Kilonewton), Force.From(1.0, ForceUnit.Kilonewton).Newtons),
        Create("N", UnitSystem.GetSymbol(ForceUnit.Newton), Force.From(1.0, ForceUnit.Newton).Newtons),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> MomentOptions =
    [
        Create("kip-ft", UnitSystem.GetSymbol(MomentUnit.KipFoot), Moment.From(1.0, MomentUnit.KipFoot).NewtonMeters),
        Create("kip-in", UnitSystem.GetSymbol(MomentUnit.KipInch), Moment.From(1.0, MomentUnit.KipInch).NewtonMeters),
        Create("lb-ft", UnitSystem.GetSymbol(MomentUnit.PoundFoot), Moment.From(1.0, MomentUnit.PoundFoot).NewtonMeters),
        Create("kN-m", UnitSystem.GetSymbol(MomentUnit.KilonewtonMeter), Moment.From(1.0, MomentUnit.KilonewtonMeter).NewtonMeters),
        Create("N-mm", UnitSystem.GetSymbol(MomentUnit.NewtonMillimeter), Moment.From(1.0, MomentUnit.NewtonMillimeter).NewtonMeters),
        Create("N-m", UnitSystem.GetSymbol(MomentUnit.NewtonMeter), Moment.From(1.0, MomentUnit.NewtonMeter).NewtonMeters),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> StressOptions =
    [
        Create("ksi", UnitSystem.GetSymbol(StressUnit.KipPerSquareInch), Stress.From(1.0, StressUnit.KipPerSquareInch).Pascals),
        Create("psi", UnitSystem.GetSymbol(StressUnit.PoundPerSquareInch), Stress.From(1.0, StressUnit.PoundPerSquareInch).Pascals),
        Create("ksf", UnitSystem.GetSymbol(StressUnit.KipPerSquareFoot), Stress.From(1.0, StressUnit.KipPerSquareFoot).Pascals),
        Create("psf", UnitSystem.GetSymbol(StressUnit.PoundPerSquareFoot), Stress.From(1.0, StressUnit.PoundPerSquareFoot).Pascals),
        Create("MPa", UnitSystem.GetSymbol(StressUnit.Megapascal), Stress.From(1.0, StressUnit.Megapascal).Pascals),
        Create("GPa", UnitSystem.GetSymbol(StressUnit.Gigapascal), Stress.From(1.0, StressUnit.Gigapascal).Pascals),
        Create("kPa", UnitSystem.GetSymbol(StressUnit.Kilopascal), Stress.From(1.0, StressUnit.Kilopascal).Pascals),
        Create("Pa", UnitSystem.GetSymbol(StressUnit.Pascal), Stress.From(1.0, StressUnit.Pascal).Pascals),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> DistributedLoadOptions =
    [
        Create("kip/ft", UnitSystem.GetSymbol(DistributedLoadUnit.KipPerFoot), DistributedLoad.From(1.0, DistributedLoadUnit.KipPerFoot).NewtonsPerMeter),
        Create("kip/in", UnitSystem.GetSymbol(DistributedLoadUnit.KipPerInch), DistributedLoad.From(1.0, DistributedLoadUnit.KipPerInch).NewtonsPerMeter),
        Create("lb/ft", UnitSystem.GetSymbol(DistributedLoadUnit.PoundPerFoot), DistributedLoad.From(1.0, DistributedLoadUnit.PoundPerFoot).NewtonsPerMeter),
        Create("kN/m", UnitSystem.GetSymbol(DistributedLoadUnit.KilonewtonPerMeter), DistributedLoad.From(1.0, DistributedLoadUnit.KilonewtonPerMeter).NewtonsPerMeter),
        Create("N/mm", UnitSystem.GetSymbol(DistributedLoadUnit.NewtonPerMillimeter), DistributedLoad.From(1.0, DistributedLoadUnit.NewtonPerMillimeter).NewtonsPerMeter),
        Create("N/m", UnitSystem.GetSymbol(DistributedLoadUnit.NewtonPerMeter), DistributedLoad.From(1.0, DistributedLoadUnit.NewtonPerMeter).NewtonsPerMeter),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> AreaOptions =
    [
        Create("in2", UnitSystem.GetSymbol(AreaUnit.SquareInch), Area.From(1.0, AreaUnit.SquareInch).SquareMeters),
        Create("ft2", UnitSystem.GetSymbol(AreaUnit.SquareFoot), Area.From(1.0, AreaUnit.SquareFoot).SquareMeters),
        Create("m2", UnitSystem.GetSymbol(AreaUnit.SquareMeter), Area.From(1.0, AreaUnit.SquareMeter).SquareMeters),
        Create("mm2", UnitSystem.GetSymbol(AreaUnit.SquareMillimeter), Area.From(1.0, AreaUnit.SquareMillimeter).SquareMeters),
        Create("cm2", UnitSystem.GetSymbol(AreaUnit.SquareCentimeter), Area.From(1.0, AreaUnit.SquareCentimeter).SquareMeters),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> InertiaOptions =
    [
        Create("in4", UnitSystem.GetSymbol(InertiaUnit.InchToFourth), Inertia.From(1.0, InertiaUnit.InchToFourth).MetersToFourth),
        Create("ft4", UnitSystem.GetSymbol(InertiaUnit.FootToFourth), Inertia.From(1.0, InertiaUnit.FootToFourth).MetersToFourth),
        Create("m4", UnitSystem.GetSymbol(InertiaUnit.MeterToFourth), Inertia.From(1.0, InertiaUnit.MeterToFourth).MetersToFourth),
        Create("mm4", UnitSystem.GetSymbol(InertiaUnit.MillimeterToFourth), Inertia.From(1.0, InertiaUnit.MillimeterToFourth).MetersToFourth),
        Create("cm4", UnitSystem.GetSymbol(InertiaUnit.CentimeterToFourth), Inertia.From(1.0, InertiaUnit.CentimeterToFourth).MetersToFourth),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> SectionModulusOptions =
    [
        Create("in3", UnitSystem.GetSymbol(SectionModulusUnit.CubicInch), SectionModulus.From(1.0, SectionModulusUnit.CubicInch).CubicMeters),
        Create("ft3", UnitSystem.GetSymbol(SectionModulusUnit.CubicFoot), SectionModulus.From(1.0, SectionModulusUnit.CubicFoot).CubicMeters),
        Create("m3", UnitSystem.GetSymbol(SectionModulusUnit.CubicMeter), SectionModulus.From(1.0, SectionModulusUnit.CubicMeter).CubicMeters),
        Create("mm3", UnitSystem.GetSymbol(SectionModulusUnit.CubicMillimeter), SectionModulus.From(1.0, SectionModulusUnit.CubicMillimeter).CubicMeters),
        Create("cm3", UnitSystem.GetSymbol(SectionModulusUnit.CubicCentimeter), SectionModulus.From(1.0, SectionModulusUnit.CubicCentimeter).CubicMeters),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> AngleOptions =
    [
        Create("deg", UnitSystem.GetSymbol(AngleUnit.Degree), Angle.From(1.0, AngleUnit.Degree).Radians),
        Create("rad", UnitSystem.GetSymbol(AngleUnit.Radian), Angle.From(1.0, AngleUnit.Radian).Radians),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> RotationalSpringOptions =
    [
        Create("kip-ft/rad", "kip·ft/rad", Moment.From(1.0, MomentUnit.KipFoot).NewtonMeters),
        Create("kip-in/rad", "kip·in/rad", Moment.From(1.0, MomentUnit.KipInch).NewtonMeters),
        Create("lb-ft/rad", "lb·ft/rad", Moment.From(1.0, MomentUnit.PoundFoot).NewtonMeters),
        Create("kN-m/rad", "kN·m/rad", Moment.From(1.0, MomentUnit.KilonewtonMeter).NewtonMeters),
        Create("N-mm/rad", "N·mm/rad", Moment.From(1.0, MomentUnit.NewtonMillimeter).NewtonMeters),
        Create("N-m/rad", "N·m/rad", Moment.From(1.0, MomentUnit.NewtonMeter).NewtonMeters),
        Create("kip-ft/deg", "kip·ft/°", Moment.From(1.0, MomentUnit.KipFoot).NewtonMeters / Angle.From(1.0, AngleUnit.Degree).Radians),
        Create("kN-m/deg", "kN·m/°", Moment.From(1.0, MomentUnit.KilonewtonMeter).NewtonMeters / Angle.From(1.0, AngleUnit.Degree).Radians),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> DensityOptions =
    [
        Create("lbm/ft3", "lbm/ft³", PoundMassToKg / (FootToMeter * FootToMeter * FootToMeter)),
        Create("kg/m3", "kg/m³", 1.0),
        Create("g/cm3", "g/cm³", 1000.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> TemperatureDeltaOptions =
    [
        Create("dF", "Δ°F", KelvinPerFahrenheitDelta),
        Create("dC", "Δ°C", 1.0),
        Create("dK", "ΔK", 1.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> ThermalGradientOptions =
    [
        Create("F/ft", "°F/ft", KelvinPerFahrenheitDelta / FootToMeter),
        Create("F/in", "°F/in", KelvinPerFahrenheitDelta / InchToMeter),
        Create("C/m", "°C/m", 1.0),
        Create("C/mm", "°C/mm", 1e3),
        Create("K/m", "K/m", 1.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> ThermalExpansionOptions =
    [
        Create("1/F", "1/°F", 1.8),
        Create("1/C", "1/°C", 1.0),
        Create("1/K", "1/K", 1.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> WarpingConstantOptions =
    [
        Create("in6", "in⁶", Math.Pow(InchToMeter, 6)),
        Create("ft6", "ft⁶", Math.Pow(FootToMeter, 6)),
        Create("mm6", "mm⁶", 1e-18),
        Create("m6", "m⁶", 1.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> MomentPerLengthOptions =
    [
        Create("kip-ft/ft", "kip·ft/ft", Moment.From(1.0, MomentUnit.KipFoot).NewtonMeters / FootToMeter),
        Create("kip-in/in", "kip·in/in", Moment.From(1.0, MomentUnit.KipInch).NewtonMeters / InchToMeter),
        Create("lb-ft/ft", "lb·ft/ft", Moment.From(1.0, MomentUnit.PoundFoot).NewtonMeters / FootToMeter),
        Create("kN-m/m", "kN·m/m", Moment.From(1.0, MomentUnit.KilonewtonMeter).NewtonMeters),
        Create("N-mm/mm", "N·mm/mm", 1.0),
        Create("N-m/m", "N·m/m", 1.0),
    ];

    private static readonly IReadOnlyList<SpreadsheetUnitOption> SurfacePressureOptions =
    [
        Create("psf", UnitSystem.GetSymbol(StressUnit.PoundPerSquareFoot), Stress.From(1.0, StressUnit.PoundPerSquareFoot).Pascals),
        Create("ksf", UnitSystem.GetSymbol(StressUnit.KipPerSquareFoot), Stress.From(1.0, StressUnit.KipPerSquareFoot).Pascals),
        Create("kPa", UnitSystem.GetSymbol(StressUnit.Kilopascal), Stress.From(1.0, StressUnit.Kilopascal).Pascals),
        Create("psi", UnitSystem.GetSymbol(StressUnit.PoundPerSquareInch), Stress.From(1.0, StressUnit.PoundPerSquareInch).Pascals),
        Create("ksi", UnitSystem.GetSymbol(StressUnit.KipPerSquareInch), Stress.From(1.0, StressUnit.KipPerSquareInch).Pascals),
        Create("MPa", UnitSystem.GetSymbol(StressUnit.Megapascal), Stress.From(1.0, StressUnit.Megapascal).Pascals),
        Create("Pa", UnitSystem.GetSymbol(StressUnit.Pascal), 1.0),
    ];

    private static readonly SpreadsheetUnitOption DimensionlessOption = new("none", string.Empty, 1.0);

    /// <summary>Gets all selectable unit options for <paramref name="kind"/>.</summary>
    public static IReadOnlyList<SpreadsheetUnitOption> GetOptions(SpreadsheetUnitKind kind) => kind switch
    {
        SpreadsheetUnitKind.None => [],
        SpreadsheetUnitKind.Length => LengthOptions,
        SpreadsheetUnitKind.Force => ForceOptions,
        SpreadsheetUnitKind.Moment => MomentOptions,
        SpreadsheetUnitKind.Stress => StressOptions,
        SpreadsheetUnitKind.DistributedLoad => DistributedLoadOptions,
        SpreadsheetUnitKind.TranslationalSpring => DistributedLoadOptions,
        SpreadsheetUnitKind.Area => AreaOptions,
        SpreadsheetUnitKind.Inertia => InertiaOptions,
        SpreadsheetUnitKind.SectionModulus => SectionModulusOptions,
        SpreadsheetUnitKind.Angle => AngleOptions,
        SpreadsheetUnitKind.RotationalSpring => RotationalSpringOptions,
        SpreadsheetUnitKind.Density => DensityOptions,
        SpreadsheetUnitKind.TemperatureDelta => TemperatureDeltaOptions,
        SpreadsheetUnitKind.ThermalGradient => ThermalGradientOptions,
        SpreadsheetUnitKind.ThermalExpansion => ThermalExpansionOptions,
        SpreadsheetUnitKind.WarpingConstant => WarpingConstantOptions,
        SpreadsheetUnitKind.MomentPerLength => MomentPerLengthOptions,
        SpreadsheetUnitKind.SurfacePressure => SurfacePressureOptions,
        _ => [],
    };

    /// <summary>
    /// Resolves the default <see cref="SpreadsheetUnitOption"/> corresponding to <paramref name="unitSystem"/>.
    /// </summary>
    public static SpreadsheetUnitOption GetDefaultOption(SpreadsheetUnitKind kind, UnitSystem unitSystem)
    {
        ArgumentNullException.ThrowIfNull(unitSystem);

        return kind switch
        {
            SpreadsheetUnitKind.None => DimensionlessOption,
            SpreadsheetUnitKind.Length => MatchSymbol(LengthOptions, unitSystem.LengthSymbol),
            SpreadsheetUnitKind.Force => MatchSymbol(ForceOptions, unitSystem.ForceSymbol),
            SpreadsheetUnitKind.Moment => MatchSymbol(MomentOptions, unitSystem.MomentSymbol),
            SpreadsheetUnitKind.Stress => MatchSymbol(StressOptions, unitSystem.StressSymbol),
            SpreadsheetUnitKind.DistributedLoad => MatchSymbol(DistributedLoadOptions, unitSystem.DistributedLoadSymbol),
            SpreadsheetUnitKind.TranslationalSpring => MatchSymbol(DistributedLoadOptions, unitSystem.DistributedLoadSymbol),
            SpreadsheetUnitKind.Area => MatchSymbol(AreaOptions, unitSystem.AreaSymbol),
            SpreadsheetUnitKind.Inertia => MatchSymbol(InertiaOptions, unitSystem.InertiaSymbol),
            SpreadsheetUnitKind.SectionModulus => MatchSymbol(SectionModulusOptions, unitSystem.SectionModulusSymbol),
            SpreadsheetUnitKind.Angle => MatchSymbol(AngleOptions, unitSystem.AngleSymbol),
            SpreadsheetUnitKind.RotationalSpring => MatchCode(RotationalSpringOptions, unitSystem.Moment switch
            {
                MomentUnit.KipFoot => "kip-ft/rad",
                MomentUnit.KipInch => "kip-in/rad",
                MomentUnit.PoundFoot => "lb-ft/rad",
                MomentUnit.KilonewtonMeter => "kN-m/rad",
                MomentUnit.NewtonMillimeter => "N-mm/rad",
                _ => "N-m/rad",
            }),
            SpreadsheetUnitKind.Density => unitSystem.Mass == MassUnit.PoundMass
                ? MatchCode(DensityOptions, "lbm/ft3")
                : MatchCode(DensityOptions, "kg/m3"),
            SpreadsheetUnitKind.TemperatureDelta => unitSystem.Temperature switch
            {
                TemperatureUnit.Fahrenheit => MatchCode(TemperatureDeltaOptions, "dF"),
                TemperatureUnit.Celsius => MatchCode(TemperatureDeltaOptions, "dC"),
                _ => MatchCode(TemperatureDeltaOptions, "dK"),
            },
            SpreadsheetUnitKind.ThermalGradient => unitSystem.Preset switch
            {
                UnitPreset.KipFt or UnitPreset.LbFt => MatchCode(ThermalGradientOptions, "F/ft"),
                UnitPreset.KipIn => MatchCode(ThermalGradientOptions, "F/in"),
                UnitPreset.KnM => MatchCode(ThermalGradientOptions, "C/m"),
                UnitPreset.NMm => MatchCode(ThermalGradientOptions, "C/mm"),
                _ => MatchCode(ThermalGradientOptions, "K/m"),
            },
            SpreadsheetUnitKind.ThermalExpansion => unitSystem.Temperature switch
            {
                TemperatureUnit.Fahrenheit => MatchCode(ThermalExpansionOptions, "1/F"),
                TemperatureUnit.Celsius => MatchCode(ThermalExpansionOptions, "1/C"),
                _ => MatchCode(ThermalExpansionOptions, "1/K"),
            },
            SpreadsheetUnitKind.WarpingConstant => unitSystem.Area switch
            {
                AreaUnit.SquareInch => MatchCode(WarpingConstantOptions, "in6"),
                AreaUnit.SquareFoot => MatchCode(WarpingConstantOptions, "ft6"),
                AreaUnit.SquareMillimeter => MatchCode(WarpingConstantOptions, "mm6"),
                _ => MatchCode(WarpingConstantOptions, "m6"),
            },
            SpreadsheetUnitKind.MomentPerLength => unitSystem.Moment switch
            {
                MomentUnit.KipFoot => MatchCode(MomentPerLengthOptions, "kip-ft/ft"),
                MomentUnit.KipInch => MatchCode(MomentPerLengthOptions, "kip-in/in"),
                MomentUnit.PoundFoot => MatchCode(MomentPerLengthOptions, "lb-ft/ft"),
                MomentUnit.KilonewtonMeter => MatchCode(MomentPerLengthOptions, "kN-m/m"),
                MomentUnit.NewtonMillimeter => MatchCode(MomentPerLengthOptions, "N-mm/mm"),
                _ => MatchCode(MomentPerLengthOptions, "N-m/m"),
            },
            SpreadsheetUnitKind.SurfacePressure => unitSystem.Force switch
            {
                ForceUnit.Kip or ForceUnit.PoundForce => MatchCode(SurfacePressureOptions, "psf"),
                ForceUnit.Kilonewton => MatchCode(SurfacePressureOptions, "kPa"),
                _ => MatchCode(SurfacePressureOptions, "Pa"),
            },
            _ => DimensionlessOption,
        };
    }

    /// <summary>Finds a unit option by <paramref name="code"/> or falls back to the preset default.</summary>
    public static SpreadsheetUnitOption ResolveOption(
        SpreadsheetUnitKind kind,
        UnitSystem unitSystem,
        string? overrideCode)
    {
        if (kind == SpreadsheetUnitKind.None)
        {
            return DimensionlessOption;
        }

        if (!string.IsNullOrWhiteSpace(overrideCode))
        {
            IReadOnlyList<SpreadsheetUnitOption> options = GetOptions(kind);
            for (int i = 0; i < options.Count; i++)
            {
                if (string.Equals(options[i].Code, overrideCode, StringComparison.Ordinal))
                {
                    return options[i];
                }
            }
        }

        return GetDefaultOption(kind, unitSystem);
    }

    /// <summary>Formats a display numeric value cleanly for spreadsheet cells.</summary>
    public static string FormatDisplayNumber(double value, int decimalPlaces = 3)
    {
        if (!double.IsFinite(value))
        {
            return "—";
        }

        // Normalize -0.0 to 0.0 to prevent ugly "-0.000" display cells.
        double normalized = Math.Abs(value) < 1e-14 ? 0.0 : value;
        if (decimalPlaces < 0)
        {
            return normalized.ToString("G6", CultureInfo.InvariantCulture);
        }

        if (normalized != 0.0 && (Math.Abs(normalized) >= 1e7 || Math.Abs(normalized) < Math.Pow(10, -Math.Max(decimalPlaces, 3))))
        {
            return normalized.ToString("G4", CultureInfo.InvariantCulture);
        }

        return normalized.ToString($"F{decimalPlaces}", CultureInfo.InvariantCulture);
    }

    private static SpreadsheetUnitOption Create(string code, string symbol, double scaleToSi) =>
        new(code, symbol, scaleToSi);

    private static SpreadsheetUnitOption MatchSymbol(IReadOnlyList<SpreadsheetUnitOption> options, string symbol)
    {
        for (int i = 0; i < options.Count; i++)
        {
            if (string.Equals(options[i].Symbol, symbol, StringComparison.Ordinal))
            {
                return options[i];
            }
        }

        return options[0];
    }

    private static SpreadsheetUnitOption MatchCode(IReadOnlyList<SpreadsheetUnitOption> options, string code)
    {
        for (int i = 0; i < options.Count; i++)
        {
            if (string.Equals(options[i].Code, code, StringComparison.Ordinal))
            {
                return options[i];
            }
        }

        return options[0];
    }
}
