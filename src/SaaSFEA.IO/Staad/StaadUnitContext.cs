using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Represents the active stateful STAAD.Pro <c>UNIT</c> context (Length and Force) and provides
/// exact dimensional conversions between STAAD free-format numbers and canonical SI units.
/// </summary>
internal sealed record StaadUnitContext
{
    private const double PoundMassToKg = 0.45359237;
    private const double StandardGravity = 9.80665;
    private const double PoundForceToNewton = PoundMassToKg * StandardGravity;
    private const double KipToNewton = 1000.0 * PoundForceToNewton;
    private const double InchToMeter = 0.0254;
    private const double FootToMeter = 0.3048;

    public string LengthKey { get; init; } = "INCH";
    public string ForceKey { get; init; } = "KIP";
    public double LengthToMeters { get; init; } = InchToMeter;
    public double ForceToNewtons { get; init; } = KipToNewton;
    public bool IsMetricLength { get; init; }

    public string UnitsLabel => $"{LengthKey} {ForceKey}";
    public double AreaToSquareMeters => LengthToMeters * LengthToMeters;
    public double InertiaToMetersToFourth => LengthToMeters * LengthToMeters * LengthToMeters * LengthToMeters;
    public double MomentToNewtonMeters => ForceToNewtons * LengthToMeters;
    public double DistributedLoadToNewtonsPerMeter => ForceToNewtons / LengthToMeters;
    public double StressToPascals => ForceToNewtons / AreaToSquareMeters;
    public double UnitWeightToNewtonsPerCubicMeter => ForceToNewtons / (LengthToMeters * AreaToSquareMeters);
    public double ThermalAlphaToPerKelvin => IsMetricLength ? 1.0 : 1.8;

    public UnitPreset ClosestPreset => (ForceKey, LengthKey) switch
    {
        ("KIP", "FEET") => UnitPreset.KipFt,
        ("KIP", "INCH") => UnitPreset.KipIn,
        ("KN", "METER") => UnitPreset.KnM,
        ("NEWTON", "MMS") => UnitPreset.NMm,
        ("POUND", "FEET") => UnitPreset.LbFt,
        ("NEWTON", "METER") => UnitPreset.Si,
        ("KN", _) => UnitPreset.KnM,
        ("NEWTON", "MM") or ("NEWTON", "MMS") => UnitPreset.NMm,
        ("NEWTON", _) => UnitPreset.Si,
        ("KIP", _) => UnitPreset.KipFt,
        ("POUND", _) => UnitPreset.LbFt,
        _ => IsMetricLength ? UnitPreset.KnM : UnitPreset.KipFt,
    };

    public static StaadUnitContext Default => FromPreset(UnitPreset.KipIn);

    public static StaadUnitContext FromPreset(UnitPreset preset) => preset switch
    {
        UnitPreset.KipFt => new StaadUnitContext
        {
            LengthKey = "FEET",
            ForceKey = "KIP",
            LengthToMeters = FootToMeter,
            ForceToNewtons = KipToNewton,
            IsMetricLength = false,
        },
        UnitPreset.KipIn => new StaadUnitContext
        {
            LengthKey = "INCH",
            ForceKey = "KIP",
            LengthToMeters = InchToMeter,
            ForceToNewtons = KipToNewton,
            IsMetricLength = false,
        },
        UnitPreset.KnM => new StaadUnitContext
        {
            LengthKey = "METER",
            ForceKey = "KN",
            LengthToMeters = 1.0,
            ForceToNewtons = 1000.0,
            IsMetricLength = true,
        },
        UnitPreset.NMm => new StaadUnitContext
        {
            LengthKey = "MMS",
            ForceKey = "NEWTON",
            LengthToMeters = 0.001,
            ForceToNewtons = 1.0,
            IsMetricLength = true,
        },
        UnitPreset.LbFt => new StaadUnitContext
        {
            LengthKey = "FEET",
            ForceKey = "POUND",
            LengthToMeters = FootToMeter,
            ForceToNewtons = PoundForceToNewton,
            IsMetricLength = false,
        },
        UnitPreset.Si => new StaadUnitContext
        {
            LengthKey = "METER",
            ForceKey = "NEWTON",
            LengthToMeters = 1.0,
            ForceToNewtons = 1.0,
            IsMetricLength = true,
        },
        _ => Default,
    };

    /// <summary>
    /// Applies one or more STAAD <c>UNIT</c> keywords (e.g., <c>FEET</c>, <c>KIP</c>, <c>METER</c>, <c>KN</c>)
    /// on top of the current unit state, preserving any unspecified dimension.
    /// </summary>
    public StaadUnitContext ApplyTokens(
        IReadOnlyList<string> tokens,
        out bool recognizedAny,
        out IReadOnlyList<string> unrecognizedTokens)
    {
        StaadUnitContext updated = this;
        recognizedAny = false;
        var unknown = new List<string>();

        foreach (string raw in tokens)
        {
            string u = raw.Trim().ToUpperInvariant();
            if (u.Length == 0)
            {
                continue;
            }

            if (TryParseLengthToken(u, out string lengthKey, out double lengthToM, out bool isMetric))
            {
                updated = updated with
                {
                    LengthKey = lengthKey,
                    LengthToMeters = lengthToM,
                    IsMetricLength = isMetric,
                };
                recognizedAny = true;
            }
            else if (TryParseForceToken(u, out string forceKey, out double forceToN))
            {
                updated = updated with
                {
                    ForceKey = forceKey,
                    ForceToNewtons = forceToN,
                };
                recognizedAny = true;
            }
            else
            {
                unknown.Add(raw);
            }
        }

        unrecognizedTokens = unknown;
        return updated;
    }

    public string FormatStaadUnitLine() => $"UNIT {LengthKey} {ForceKey}";

    private static bool TryParseLengthToken(string upper, out string key, out double toMeters, out bool isMetric)
    {
        switch (upper)
        {
            case "IN" or "INCH" or "INCHES":
                key = "INCH";
                toMeters = InchToMeter;
                isMetric = false;
                return true;
            case "FT" or "FOOT" or "FEET":
                key = "FEET";
                toMeters = FootToMeter;
                isMetric = false;
                return true;
            case "M" or "METER" or "METERS" or "METRE" or "METRES":
                key = "METER";
                toMeters = 1.0;
                isMetric = true;
                return true;
            case "MM" or "MMS" or "MILLIMETER" or "MILLIMETERS" or "MILLIMETRE" or "MILLIMETRES":
                key = "MMS";
                toMeters = 1e-3;
                isMetric = true;
                return true;
            case "CM" or "CMS" or "CENTIMETER" or "CENTIMETERS" or "CENTIMETRE" or "CENTIMETRES":
                key = "CM";
                toMeters = 1e-2;
                isMetric = true;
                return true;
            case "DM" or "DMS" or "DECIMETER" or "DECIMETERS":
                key = "DM";
                toMeters = 1e-1;
                isMetric = true;
                return true;
            default:
                key = string.Empty;
                toMeters = 0.0;
                isMetric = false;
                return false;
        }
    }

    private static bool TryParseForceToken(string upper, out string key, out double toNewtons)
    {
        switch (upper)
        {
            case "K" or "KIP" or "KIPS":
                key = "KIP";
                toNewtons = KipToNewton;
                return true;
            case "LB" or "LBS" or "POUND" or "POUNDS":
                key = "POUND";
                toNewtons = PoundForceToNewton;
                return true;
            case "KN" or "KNS" or "KILONEWTON" or "KILONEWTONS":
                key = "KN";
                toNewtons = 1000.0;
                return true;
            case "N" or "NEWTON" or "NEWTONS":
                key = "NEWTON";
                toNewtons = 1.0;
                return true;
            case "KG" or "KGS" or "KGF":
                key = "KG";
                toNewtons = StandardGravity;
                return true;
            case "MT" or "MTON" or "MTONS" or "TONNE" or "TONNES":
                key = "MTONS";
                toNewtons = 1000.0 * StandardGravity;
                return true;
            case "TON" or "TONS":
                // US short ton (2 kips)
                key = "TON";
                toNewtons = 2.0 * KipToNewton;
                return true;
            default:
                key = string.Empty;
                toNewtons = 0.0;
                return false;
        }
    }
}
