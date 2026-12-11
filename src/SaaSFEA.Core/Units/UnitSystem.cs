using System.Globalization;

namespace SaaSFEA.Core.Units;

/// <summary>
/// Defines a complete display and input unit system for converting between user-facing units
/// and the canonical SI internal representation (<c>N</c>, <c>m</c>, <c>rad</c>, <c>Pa</c>, <c>kg</c>, <c>K</c>).
/// </summary>
public sealed record UnitSystem
{
    /// <summary>
    /// Initializes a new <see cref="UnitSystem"/> with explicit units for each physical quantity.
    /// </summary>
    public UnitSystem(
        UnitPreset preset,
        string name,
        LengthUnit length,
        ForceUnit force,
        MomentUnit moment,
        StressUnit stress,
        DistributedLoadUnit distributedLoad,
        AreaUnit area,
        InertiaUnit inertia,
        SectionModulusUnit sectionModulus,
        MassUnit mass,
        TemperatureUnit temperature,
        AngleUnit angle)
    {
        Preset = preset;
        Name = name;
        Length = length;
        Force = force;
        Moment = moment;
        Stress = stress;
        DistributedLoad = distributedLoad;
        Area = area;
        Inertia = inertia;
        SectionModulus = sectionModulus;
        Mass = mass;
        Temperature = temperature;
        Angle = angle;
    }

    /// <summary>Gets the preset identifier for this unit system.</summary>
    public UnitPreset Preset { get; }

    /// <summary>Gets the display name of this unit system (e.g., <c>kip-ft</c>).</summary>
    public string Name { get; }

    /// <summary>Gets the display/input unit for <see cref="Units.Length"/>.</summary>
    public LengthUnit Length { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Force"/>.</summary>
    public ForceUnit Force { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Moment"/>.</summary>
    public MomentUnit Moment { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Stress"/>.</summary>
    public StressUnit Stress { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.DistributedLoad"/>.</summary>
    public DistributedLoadUnit DistributedLoad { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Area"/>.</summary>
    public AreaUnit Area { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Inertia"/>.</summary>
    public InertiaUnit Inertia { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.SectionModulus"/>.</summary>
    public SectionModulusUnit SectionModulus { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Mass"/>.</summary>
    public MassUnit Mass { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Temperature"/>.</summary>
    public TemperatureUnit Temperature { get; init; }

    /// <summary>Gets the display/input unit for <see cref="Units.Angle"/>.</summary>
    public AngleUnit Angle { get; init; }

    /// <summary>
    /// Gets the canonical SI internal unit system (<c>m</c>, <c>N</c>, <c>N·m</c>, <c>Pa</c>, <c>N/m</c>, <c>m²</c>, <c>m⁴</c>, <c>m³</c>, <c>kg</c>, <c>K</c>, <c>rad</c>).
    /// </summary>
    public static UnitSystem Si { get; } = new(
        UnitPreset.Si,
        "SI",
        LengthUnit.Meter,
        ForceUnit.Newton,
        MomentUnit.NewtonMeter,
        StressUnit.Pascal,
        DistributedLoadUnit.NewtonPerMeter,
        AreaUnit.SquareMeter,
        InertiaUnit.MeterToFourth,
        SectionModulusUnit.CubicMeter,
        MassUnit.Kilogram,
        TemperatureUnit.Kelvin,
        AngleUnit.Radian);

    /// <summary>
    /// Gets the US Customary <c>kip-ft</c> preset (<c>ft</c>, <c>kip</c>, <c>kip·ft</c>, <c>ksi</c>, <c>kip/ft</c>, <c>in²</c>, <c>in⁴</c>, <c>in³</c>, <c>lbm</c>, <c>°F</c>, <c>deg</c>).
    /// </summary>
    public static UnitSystem KipFt { get; } = new(
        UnitPreset.KipFt,
        "kip-ft",
        LengthUnit.Foot,
        ForceUnit.Kip,
        MomentUnit.KipFoot,
        StressUnit.KipPerSquareInch,
        DistributedLoadUnit.KipPerFoot,
        AreaUnit.SquareInch,
        InertiaUnit.InchToFourth,
        SectionModulusUnit.CubicInch,
        MassUnit.PoundMass,
        TemperatureUnit.Fahrenheit,
        AngleUnit.Degree);

    /// <summary>
    /// Gets the US Customary <c>kip-in</c> preset (<c>in</c>, <c>kip</c>, <c>kip·in</c>, <c>ksi</c>, <c>kip/in</c>, <c>in²</c>, <c>in⁴</c>, <c>in³</c>, <c>lbm</c>, <c>°F</c>, <c>deg</c>).
    /// </summary>
    public static UnitSystem KipIn { get; } = new(
        UnitPreset.KipIn,
        "kip-in",
        LengthUnit.Inch,
        ForceUnit.Kip,
        MomentUnit.KipInch,
        StressUnit.KipPerSquareInch,
        DistributedLoadUnit.KipPerInch,
        AreaUnit.SquareInch,
        InertiaUnit.InchToFourth,
        SectionModulusUnit.CubicInch,
        MassUnit.PoundMass,
        TemperatureUnit.Fahrenheit,
        AngleUnit.Degree);

    /// <summary>
    /// Gets the Metric <c>kN-m</c> preset (<c>m</c>, <c>kN</c>, <c>kN·m</c>, <c>MPa</c>, <c>kN/m</c>, <c>m²</c>, <c>m⁴</c>, <c>m³</c>, <c>kg</c>, <c>°C</c>, <c>deg</c>).
    /// </summary>
    public static UnitSystem KnM { get; } = new(
        UnitPreset.KnM,
        "kN-m",
        LengthUnit.Meter,
        ForceUnit.Kilonewton,
        MomentUnit.KilonewtonMeter,
        StressUnit.Megapascal,
        DistributedLoadUnit.KilonewtonPerMeter,
        AreaUnit.SquareMeter,
        InertiaUnit.MeterToFourth,
        SectionModulusUnit.CubicMeter,
        MassUnit.Kilogram,
        TemperatureUnit.Celsius,
        AngleUnit.Degree);

    /// <summary>
    /// Gets the Metric <c>N-mm</c> preset (<c>mm</c>, <c>N</c>, <c>N·mm</c>, <c>MPa</c>, <c>N/mm</c>, <c>mm²</c>, <c>mm⁴</c>, <c>mm³</c>, <c>kg</c>, <c>°C</c>, <c>deg</c>).
    /// </summary>
    public static UnitSystem NMm { get; } = new(
        UnitPreset.NMm,
        "N-mm",
        LengthUnit.Millimeter,
        ForceUnit.Newton,
        MomentUnit.NewtonMillimeter,
        StressUnit.Megapascal,
        DistributedLoadUnit.NewtonPerMillimeter,
        AreaUnit.SquareMillimeter,
        InertiaUnit.MillimeterToFourth,
        SectionModulusUnit.CubicMillimeter,
        MassUnit.Kilogram,
        TemperatureUnit.Celsius,
        AngleUnit.Degree);

    /// <summary>
    /// Gets the US Customary <c>lb-ft</c> preset (<c>ft</c>, <c>lb</c>, <c>lb·ft</c>, <c>psi</c>, <c>lb/ft</c>, <c>in²</c>, <c>in⁴</c>, <c>in³</c>, <c>lbm</c>, <c>°F</c>, <c>deg</c>).
    /// </summary>
    public static UnitSystem LbFt { get; } = new(
        UnitPreset.LbFt,
        "lb-ft",
        LengthUnit.Foot,
        ForceUnit.PoundForce,
        MomentUnit.PoundFoot,
        StressUnit.PoundPerSquareInch,
        DistributedLoadUnit.PoundPerFoot,
        AreaUnit.SquareInch,
        InertiaUnit.InchToFourth,
        SectionModulusUnit.CubicInch,
        MassUnit.PoundMass,
        TemperatureUnit.Fahrenheit,
        AngleUnit.Degree);

    /// <summary>Gets all built-in display/input unit presets.</summary>
    public static IReadOnlyList<UnitSystem> AllPresets { get; } = [KipFt, KipIn, KnM, NMm, LbFt, Si];

    /// <summary>Gets the <see cref="UnitSystem"/> corresponding to <paramref name="preset"/>.</summary>
    public static UnitSystem FromPreset(UnitPreset preset) => preset switch
    {
        UnitPreset.Si => Si,
        UnitPreset.KipFt => KipFt,
        UnitPreset.KipIn => KipIn,
        UnitPreset.KnM => KnM,
        UnitPreset.NMm => NMm,
        UnitPreset.LbFt => LbFt,
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unsupported unit preset."),
    };

    /// <summary>
    /// Parses a preset name such as <c>kip-ft</c>, <c>kip-in</c>, <c>kN-m</c>, <c>N-mm</c>, <c>lb-ft</c>, or <c>SI</c>.
    /// </summary>
    /// <param name="presetName">The preset name to parse (case-insensitive).</param>
    /// <returns>The matching <see cref="UnitSystem"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="presetName"/> is not recognized.</exception>
    public static UnitSystem ParsePreset(string presetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(presetName);

        return presetName.Trim().ToUpperInvariant() switch
        {
            "SI" => Si,
            "KIP-FT" => KipFt,
            "KIP-IN" => KipIn,
            "KN-M" => KnM,
            "N-MM" => NMm,
            "LB-FT" => LbFt,
            _ => throw new ArgumentException($"Unknown unit preset '{presetName}'.", nameof(presetName)),
        };
    }

    /// <summary>Converts a <see cref="Units.Length"/> from SI to the active display unit.</summary>
    public double ToDisplay(Length value) => value.To(Length);

    /// <summary>Converts a <see cref="Units.Force"/> from SI to the active display unit.</summary>
    public double ToDisplay(Force value) => value.To(Force);

    /// <summary>Converts a <see cref="Units.Moment"/> from SI to the active display unit.</summary>
    public double ToDisplay(Moment value) => value.To(Moment);

    /// <summary>Converts a <see cref="Units.Stress"/> from SI to the active display unit.</summary>
    public double ToDisplay(Stress value) => value.To(Stress);

    /// <summary>Converts a <see cref="Units.DistributedLoad"/> from SI to the active display unit.</summary>
    public double ToDisplay(DistributedLoad value) => value.To(DistributedLoad);

    /// <summary>Converts an <see cref="Units.Area"/> from SI to the active display unit.</summary>
    public double ToDisplay(Area value) => value.To(Area);

    /// <summary>Converts an <see cref="Units.Inertia"/> from SI to the active display unit.</summary>
    public double ToDisplay(Inertia value) => value.To(Inertia);

    /// <summary>Converts a <see cref="Units.SectionModulus"/> from SI to the active display unit.</summary>
    public double ToDisplay(SectionModulus value) => value.To(SectionModulus);

    /// <summary>Converts a <see cref="Units.Mass"/> from SI to the active display unit.</summary>
    public double ToDisplay(Mass value) => value.To(Mass);

    /// <summary>Converts a <see cref="Units.Temperature"/> from SI to the active display unit.</summary>
    public double ToDisplay(Temperature value) => value.To(Temperature);

    /// <summary>Converts an <see cref="Units.Angle"/> from SI to the active display unit.</summary>
    public double ToDisplay(Angle value) => value.To(Angle);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Length"/>.</summary>
    public Length LengthFromDisplay(double displayValue) => Units.Length.From(displayValue, Length);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Force"/>.</summary>
    public Force ForceFromDisplay(double displayValue) => Units.Force.From(displayValue, Force);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Moment"/>.</summary>
    public Moment MomentFromDisplay(double displayValue) => Units.Moment.From(displayValue, Moment);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Stress"/>.</summary>
    public Stress StressFromDisplay(double displayValue) => Units.Stress.From(displayValue, Stress);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.DistributedLoad"/>.</summary>
    public DistributedLoad DistributedLoadFromDisplay(double displayValue) =>
        Units.DistributedLoad.From(displayValue, DistributedLoad);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Area"/>.</summary>
    public Area AreaFromDisplay(double displayValue) => Units.Area.From(displayValue, Area);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Inertia"/>.</summary>
    public Inertia InertiaFromDisplay(double displayValue) => Units.Inertia.From(displayValue, Inertia);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.SectionModulus"/>.</summary>
    public SectionModulus SectionModulusFromDisplay(double displayValue) =>
        Units.SectionModulus.From(displayValue, SectionModulus);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Mass"/>.</summary>
    public Mass MassFromDisplay(double displayValue) => Units.Mass.From(displayValue, Mass);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Temperature"/>.</summary>
    public Temperature TemperatureFromDisplay(double displayValue) => Units.Temperature.From(displayValue, Temperature);

    /// <summary>Converts a display/input value to a canonical SI <see cref="Units.Angle"/>.</summary>
    public Angle AngleFromDisplay(double displayValue) => Units.Angle.From(displayValue, Angle);

    /// <summary>Gets the display symbol for the active <see cref="Length"/> unit.</summary>
    public string LengthSymbol => GetSymbol(Length);

    /// <summary>Gets the display symbol for the active <see cref="Force"/> unit.</summary>
    public string ForceSymbol => GetSymbol(Force);

    /// <summary>Gets the display symbol for the active <see cref="Moment"/> unit.</summary>
    public string MomentSymbol => GetSymbol(Moment);

    /// <summary>Gets the display symbol for the active <see cref="Stress"/> unit.</summary>
    public string StressSymbol => GetSymbol(Stress);

    /// <summary>Gets the display symbol for the active <see cref="DistributedLoad"/> unit.</summary>
    public string DistributedLoadSymbol => GetSymbol(DistributedLoad);

    /// <summary>Gets the display symbol for the active <see cref="Area"/> unit.</summary>
    public string AreaSymbol => GetSymbol(Area);

    /// <summary>Gets the display symbol for the active <see cref="Inertia"/> unit.</summary>
    public string InertiaSymbol => GetSymbol(Inertia);

    /// <summary>Gets the display symbol for the active <see cref="SectionModulus"/> unit.</summary>
    public string SectionModulusSymbol => GetSymbol(SectionModulus);

    /// <summary>Gets the display symbol for the active <see cref="Mass"/> unit.</summary>
    public string MassSymbol => GetSymbol(Mass);

    /// <summary>Gets the display symbol for the active <see cref="Temperature"/> unit.</summary>
    public string TemperatureSymbol => GetSymbol(Temperature);

    /// <summary>Gets the display symbol for the active <see cref="Angle"/> unit.</summary>
    public string AngleSymbol => GetSymbol(Angle);

    /// <summary>Formats a <see cref="Units.Length"/> in the active display unit.</summary>
    public string Format(Length value, int decimals = 3) => FormatValue(ToDisplay(value), LengthSymbol, decimals);

    /// <summary>Formats a <see cref="Units.Force"/> in the active display unit.</summary>
    public string Format(Force value, int decimals = 3) => FormatValue(ToDisplay(value), ForceSymbol, decimals);

    /// <summary>Formats a <see cref="Units.Moment"/> in the active display unit.</summary>
    public string Format(Moment value, int decimals = 3) => FormatValue(ToDisplay(value), MomentSymbol, decimals);

    /// <summary>Formats a <see cref="Units.Stress"/> in the active display unit.</summary>
    public string Format(Stress value, int decimals = 3) => FormatValue(ToDisplay(value), StressSymbol, decimals);

    /// <summary>Formats a <see cref="Units.DistributedLoad"/> in the active display unit.</summary>
    public string Format(DistributedLoad value, int decimals = 3) =>
        FormatValue(ToDisplay(value), DistributedLoadSymbol, decimals);

    /// <summary>Formats an <see cref="Units.Area"/> in the active display unit.</summary>
    public string Format(Area value, int decimals = 3) => FormatValue(ToDisplay(value), AreaSymbol, decimals);

    /// <summary>Formats an <see cref="Units.Inertia"/> in the active display unit.</summary>
    public string Format(Inertia value, int decimals = 3) => FormatValue(ToDisplay(value), InertiaSymbol, decimals);

    /// <summary>Formats a <see cref="Units.SectionModulus"/> in the active display unit.</summary>
    public string Format(SectionModulus value, int decimals = 3) =>
        FormatValue(ToDisplay(value), SectionModulusSymbol, decimals);

    /// <summary>Formats a <see cref="Units.Mass"/> in the active display unit.</summary>
    public string Format(Mass value, int decimals = 3) => FormatValue(ToDisplay(value), MassSymbol, decimals);

    /// <summary>Formats a <see cref="Units.Temperature"/> in the active display unit.</summary>
    public string Format(Temperature value, int decimals = 2) =>
        FormatValue(ToDisplay(value), TemperatureSymbol, decimals);

    /// <summary>Formats an <see cref="Units.Angle"/> in the active display unit.</summary>
    public string Format(Angle value, int decimals = 2) => FormatValue(ToDisplay(value), AngleSymbol, decimals);

    /// <summary>Gets the display symbol for a <see cref="LengthUnit"/>.</summary>
    public static string GetSymbol(LengthUnit unit) => unit switch
    {
        LengthUnit.Meter => "m",
        LengthUnit.Millimeter => "mm",
        LengthUnit.Centimeter => "cm",
        LengthUnit.Foot => "ft",
        LengthUnit.Inch => "in",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="ForceUnit"/>.</summary>
    public static string GetSymbol(ForceUnit unit) => unit switch
    {
        ForceUnit.Newton => "N",
        ForceUnit.Kilonewton => "kN",
        ForceUnit.PoundForce => "lb",
        ForceUnit.Kip => "kip",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported force unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="MomentUnit"/>.</summary>
    public static string GetSymbol(MomentUnit unit) => unit switch
    {
        MomentUnit.NewtonMeter => "N·m",
        MomentUnit.NewtonMillimeter => "N·mm",
        MomentUnit.KilonewtonMeter => "kN·m",
        MomentUnit.PoundFoot => "lb·ft",
        MomentUnit.KipFoot => "kip·ft",
        MomentUnit.KipInch => "kip·in",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported moment unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="StressUnit"/>.</summary>
    public static string GetSymbol(StressUnit unit) => unit switch
    {
        StressUnit.Pascal => "Pa",
        StressUnit.Kilopascal => "kPa",
        StressUnit.Megapascal => "MPa",
        StressUnit.Gigapascal => "GPa",
        StressUnit.PoundPerSquareInch => "psi",
        StressUnit.KipPerSquareInch => "ksi",
        StressUnit.PoundPerSquareFoot => "psf",
        StressUnit.KipPerSquareFoot => "ksf",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported stress unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="DistributedLoadUnit"/>.</summary>
    public static string GetSymbol(DistributedLoadUnit unit) => unit switch
    {
        DistributedLoadUnit.NewtonPerMeter => "N/m",
        DistributedLoadUnit.NewtonPerMillimeter => "N/mm",
        DistributedLoadUnit.KilonewtonPerMeter => "kN/m",
        DistributedLoadUnit.PoundPerFoot => "lb/ft",
        DistributedLoadUnit.KipPerFoot => "kip/ft",
        DistributedLoadUnit.KipPerInch => "kip/in",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported distributed load unit."),
    };

    /// <summary>Gets the display symbol for an <see cref="AreaUnit"/>.</summary>
    public static string GetSymbol(AreaUnit unit) => unit switch
    {
        AreaUnit.SquareMeter => "m²",
        AreaUnit.SquareMillimeter => "mm²",
        AreaUnit.SquareCentimeter => "cm²",
        AreaUnit.SquareFoot => "ft²",
        AreaUnit.SquareInch => "in²",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported area unit."),
    };

    /// <summary>Gets the display symbol for an <see cref="InertiaUnit"/>.</summary>
    public static string GetSymbol(InertiaUnit unit) => unit switch
    {
        InertiaUnit.MeterToFourth => "m⁴",
        InertiaUnit.MillimeterToFourth => "mm⁴",
        InertiaUnit.CentimeterToFourth => "cm⁴",
        InertiaUnit.FootToFourth => "ft⁴",
        InertiaUnit.InchToFourth => "in⁴",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported inertia unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="SectionModulusUnit"/>.</summary>
    public static string GetSymbol(SectionModulusUnit unit) => unit switch
    {
        SectionModulusUnit.CubicMeter => "m³",
        SectionModulusUnit.CubicMillimeter => "mm³",
        SectionModulusUnit.CubicCentimeter => "cm³",
        SectionModulusUnit.CubicFoot => "ft³",
        SectionModulusUnit.CubicInch => "in³",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported section modulus unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="MassUnit"/>.</summary>
    public static string GetSymbol(MassUnit unit) => unit switch
    {
        MassUnit.Kilogram => "kg",
        MassUnit.MetricTon => "t",
        MassUnit.PoundMass => "lbm",
        MassUnit.Slug => "slug",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported mass unit."),
    };

    /// <summary>Gets the display symbol for a <see cref="TemperatureUnit"/>.</summary>
    public static string GetSymbol(TemperatureUnit unit) => unit switch
    {
        TemperatureUnit.Kelvin => "K",
        TemperatureUnit.Celsius => "°C",
        TemperatureUnit.Fahrenheit => "°F",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported temperature unit."),
    };

    /// <summary>Gets the display symbol for an <see cref="AngleUnit"/>.</summary>
    public static string GetSymbol(AngleUnit unit) => unit switch
    {
        AngleUnit.Radian => "rad",
        AngleUnit.Degree => "°",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported angle unit."),
    };

    private static string FormatValue(double value, string symbol, int decimals)
    {
        string format = decimals <= 0 ? "F0" : $"F{decimals}";
        return string.Create(CultureInfo.InvariantCulture, $"{value.ToString(format, CultureInfo.InvariantCulture)} {symbol}");
    }
}
