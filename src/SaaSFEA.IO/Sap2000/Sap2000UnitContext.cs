using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Represents an active SAP2000 <c>CurrUnits</c> tuple (Force, Length, Temperature) and provides
/// exact dimensional conversions between SAP2000 text tables and canonical SI units.
/// </summary>
/// <remarks>
/// Unlike UI display presets where section properties may use mixed units (e.g., <c>in^4</c> alongside <c>ft</c>),
/// SAP2000 <c>.s2k</c> / <c>$2k</c> tables derive all composite quantities strictly from the single active
/// Force and Length units in <c>CurrUnits</c> (e.g., <c>Kip, ft, F</c> uses <c>ft^2</c>, <c>ft^4</c>, and <c>kip/ft^2</c>).
/// </remarks>
internal sealed class Sap2000UnitContext
{
    private const double PoundMassToKg = 0.45359237;
    private const double StandardGravity = 9.80665;
    private const double PoundForceToNewton = PoundMassToKg * StandardGravity;
    private const double KipToNewton = 1000.0 * PoundForceToNewton;
    private const double InchToMeter = 0.0254;
    private const double FootToMeter = 0.3048;

    public string CurrUnitsLabel { get; }
    public double ForceToNewtons { get; }
    public double LengthToMeters { get; }
    public TemperatureUnit TemperatureUnit { get; }
    public UnitPreset ClosestPreset { get; }

    public double MomentToNewtonMeters => ForceToNewtons * LengthToMeters;
    public double StressToPascals => ForceToNewtons / (LengthToMeters * LengthToMeters);
    public double DistributedLoadToNewtonsPerMeter => ForceToNewtons / LengthToMeters;
    public double AreaToSquareMeters => LengthToMeters * LengthToMeters;
    public double InertiaToMetersToFourth => LengthToMeters * LengthToMeters * LengthToMeters * LengthToMeters;
    public double SectionModulusToCubicMeters => LengthToMeters * LengthToMeters * LengthToMeters;
    public double WarpingToMetersToSixth => InertiaToMetersToFourth * AreaToSquareMeters;
    public double UnitWeightToNewtonsPerCubicMeter => ForceToNewtons / SectionModulusToCubicMeters;
    public double UnitMassToKgPerCubicMeter => ForceToNewtons / InertiaToMetersToFourth;
    public double ThermalAlphaToPerKelvin => TemperatureUnit == TemperatureUnit.Fahrenheit ? 1.8 : 1.0;

    private Sap2000UnitContext(
        string currUnitsLabel,
        double forceToNewtons,
        double lengthToMeters,
        TemperatureUnit temperatureUnit,
        UnitPreset closestPreset)
    {
        CurrUnitsLabel = currUnitsLabel;
        ForceToNewtons = forceToNewtons;
        LengthToMeters = lengthToMeters;
        TemperatureUnit = temperatureUnit;
        ClosestPreset = closestPreset;
    }

    public static Sap2000UnitContext Default => FromPreset(UnitPreset.KipIn);

    public static Sap2000UnitContext FromPreset(UnitPreset preset) => preset switch
    {
        UnitPreset.KipFt => new Sap2000UnitContext("Kip, ft, F", KipToNewton, FootToMeter, TemperatureUnit.Fahrenheit, UnitPreset.KipFt),
        UnitPreset.KipIn => new Sap2000UnitContext("Kip, in, F", KipToNewton, InchToMeter, TemperatureUnit.Fahrenheit, UnitPreset.KipIn),
        UnitPreset.KnM => new Sap2000UnitContext("KN, m, C", 1000.0, 1.0, TemperatureUnit.Celsius, UnitPreset.KnM),
        UnitPreset.NMm => new Sap2000UnitContext("N, mm, C", 1.0, 0.001, TemperatureUnit.Celsius, UnitPreset.NMm),
        UnitPreset.LbFt => new Sap2000UnitContext("lb, ft, F", PoundForceToNewton, FootToMeter, TemperatureUnit.Fahrenheit, UnitPreset.LbFt),
        UnitPreset.Si => new Sap2000UnitContext("N, m, C", 1.0, 1.0, TemperatureUnit.Celsius, UnitPreset.Si),
        _ => new Sap2000UnitContext("Kip, in, F", KipToNewton, InchToMeter, TemperatureUnit.Fahrenheit, UnitPreset.KipIn),
    };

    public static bool TryParse(string? currUnits, out Sap2000UnitContext context)
    {
        if (string.IsNullOrWhiteSpace(currUnits))
        {
            context = Default;
            return false;
        }

        string[] parts = currUnits.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            context = Default;
            return false;
        }

        if (!TryParseForce(parts[0], out double forceFactor, out string forceKey) ||
            !TryParseLength(parts[1], out double lengthFactor, out string lengthKey))
        {
            context = Default;
            return false;
        }

        TemperatureUnit tempUnit = parts.Length >= 3 && TryParseTemperature(parts[2], out TemperatureUnit parsedTemp)
            ? parsedTemp
            : (forceKey is "kip" or "lb" ? TemperatureUnit.Fahrenheit : TemperatureUnit.Celsius);

        UnitPreset preset = (forceKey, lengthKey) switch
        {
            ("kip", "ft") => UnitPreset.KipFt,
            ("kip", "in") => UnitPreset.KipIn,
            ("kn", "m") => UnitPreset.KnM,
            ("n", "mm") => UnitPreset.NMm,
            ("lb", "ft") => UnitPreset.LbFt,
            ("n", "m") => UnitPreset.Si,
            ("kn", _) => UnitPreset.KnM,
            ("n", _) => UnitPreset.NMm,
            ("kip", _) => UnitPreset.KipIn,
            ("lb", _) => UnitPreset.LbFt,
            _ => UnitPreset.KnM,
        };

        context = new Sap2000UnitContext(currUnits.Trim(), forceFactor, lengthFactor, tempUnit, preset);
        return true;
    }

    private static bool TryParseForce(string token, out double factorToNewtons, out string normalizedKey)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "KIP":
            case "KIPS":
                factorToNewtons = KipToNewton;
                normalizedKey = "kip";
                return true;
            case "KN":
                factorToNewtons = 1000.0;
                normalizedKey = "kn";
                return true;
            case "N":
                factorToNewtons = 1.0;
                normalizedKey = "n";
                return true;
            case "LB":
            case "LBF":
                factorToNewtons = PoundForceToNewton;
                normalizedKey = "lb";
                return true;
            case "KGF":
                factorToNewtons = StandardGravity;
                normalizedKey = "kgf";
                return true;
            case "TON":
            case "TONF":
                factorToNewtons = 1000.0 * StandardGravity;
                normalizedKey = "tonf";
                return true;
            default:
                factorToNewtons = 0.0;
                normalizedKey = string.Empty;
                return false;
        }
    }

    private static bool TryParseLength(string token, out double factorToMeters, out string normalizedKey)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "IN":
                factorToMeters = InchToMeter;
                normalizedKey = "in";
                return true;
            case "FT":
                factorToMeters = FootToMeter;
                normalizedKey = "ft";
                return true;
            case "M":
                factorToMeters = 1.0;
                normalizedKey = "m";
                return true;
            case "MM":
                factorToMeters = 1e-3;
                normalizedKey = "mm";
                return true;
            case "CM":
                factorToMeters = 1e-2;
                normalizedKey = "cm";
                return true;
            case "MICRON":
            case "UM":
                factorToMeters = 1e-6;
                normalizedKey = "um";
                return true;
            default:
                factorToMeters = 0.0;
                normalizedKey = string.Empty;
                return false;
        }
    }

    private static bool TryParseTemperature(string token, out TemperatureUnit unit)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "F":
            case "°F":
                unit = TemperatureUnit.Fahrenheit;
                return true;
            case "C":
            case "°C":
                unit = TemperatureUnit.Celsius;
                return true;
            case "K":
                unit = TemperatureUnit.Kelvin;
                return true;
            default:
                unit = TemperatureUnit.Celsius;
                return false;
        }
    }
}
