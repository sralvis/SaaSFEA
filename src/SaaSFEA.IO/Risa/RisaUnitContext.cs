using System.Globalization;
using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Represents the active RISA unit tuple and provides exact dimensional conversions
/// between RISA ASCII records (<c>.r3d</c> / <c>.r2d</c>) and canonical SI units.
/// </summary>
internal sealed class RisaUnitContext
{
    private const double PoundMassToKg = 0.45359237;
    private const double StandardGravity = 9.80665;
    private const double PoundForceToNewton = PoundMassToKg * StandardGravity;
    private const double KipToNewton = 1000.0 * PoundForceToNewton;
    private const double InchToMeter = 0.0254;
    private const double FootToMeter = 0.3048;

    public string UnitsLabel { get; }
    public UnitPreset ClosestPreset { get; }
    public double CoordLengthToMeters { get; }
    public double SectionDimToMeters { get; }
    public double AreaToSquareMeters { get; }
    public double InertiaToMetersToFourth { get; }
    public double SectionModulusToCubicMeters { get; }
    public double ForceToNewtons { get; }
    public double DistributedLoadToNewtonsPerMeter { get; }
    public double MomentToNewtonMeters { get; }
    public double StressToPascals { get; }
    public double UnitWeightToNewtonsPerCubicMeter { get; }
    public TemperatureUnit TemperatureUnit { get; }

    public double WarpingToMetersToSixth => InertiaToMetersToFourth * SectionDimToMeters * SectionDimToMeters;
    public double ThermalAlphaToPerKelvin => TemperatureUnit == TemperatureUnit.Fahrenheit ? 1.8 : 1.0;

    private RisaUnitContext(
        string unitsLabel,
        UnitPreset closestPreset,
        double coordLengthToMeters,
        double sectionDimToMeters,
        double areaToSquareMeters,
        double inertiaToMetersToFourth,
        double sectionModulusToCubicMeters,
        double forceToNewtons,
        double distributedLoadToNewtonsPerMeter,
        double momentToNewtonMeters,
        double stressToPascals,
        double unitWeightToNewtonsPerCubicMeter,
        TemperatureUnit temperatureUnit)
    {
        UnitsLabel = unitsLabel;
        ClosestPreset = closestPreset;
        CoordLengthToMeters = coordLengthToMeters;
        SectionDimToMeters = sectionDimToMeters;
        AreaToSquareMeters = areaToSquareMeters;
        InertiaToMetersToFourth = inertiaToMetersToFourth;
        SectionModulusToCubicMeters = sectionModulusToCubicMeters;
        ForceToNewtons = forceToNewtons;
        DistributedLoadToNewtonsPerMeter = distributedLoadToNewtonsPerMeter;
        MomentToNewtonMeters = momentToNewtonMeters;
        StressToPascals = stressToPascals;
        UnitWeightToNewtonsPerCubicMeter = unitWeightToNewtonsPerCubicMeter;
        TemperatureUnit = temperatureUnit;
    }

    public static RisaUnitContext Default => FromPreset(UnitPreset.KipFt);

    public static RisaUnitContext FromPreset(UnitPreset preset) => preset switch
    {
        UnitPreset.KipFt => new RisaUnitContext(
            "FT; IN; IN2; IN4; KIP; KIP/FT; KIP-FT; KSI; F",
            UnitPreset.KipFt,
            coordLengthToMeters: FootToMeter,
            sectionDimToMeters: InchToMeter,
            areaToSquareMeters: InchToMeter * InchToMeter,
            inertiaToMetersToFourth: Math.Pow(InchToMeter, 4),
            sectionModulusToCubicMeters: Math.Pow(InchToMeter, 3),
            forceToNewtons: KipToNewton,
            distributedLoadToNewtonsPerMeter: KipToNewton / FootToMeter,
            momentToNewtonMeters: KipToNewton * FootToMeter,
            stressToPascals: KipToNewton / (InchToMeter * InchToMeter),
            unitWeightToNewtonsPerCubicMeter: KipToNewton / Math.Pow(FootToMeter, 3),
            temperatureUnit: TemperatureUnit.Fahrenheit),
        UnitPreset.KipIn => new RisaUnitContext(
            "IN; IN; IN2; IN4; KIP; KIP/IN; KIP-IN; KSI; F",
            UnitPreset.KipIn,
            coordLengthToMeters: InchToMeter,
            sectionDimToMeters: InchToMeter,
            areaToSquareMeters: InchToMeter * InchToMeter,
            inertiaToMetersToFourth: Math.Pow(InchToMeter, 4),
            sectionModulusToCubicMeters: Math.Pow(InchToMeter, 3),
            forceToNewtons: KipToNewton,
            distributedLoadToNewtonsPerMeter: KipToNewton / InchToMeter,
            momentToNewtonMeters: KipToNewton * InchToMeter,
            stressToPascals: KipToNewton / (InchToMeter * InchToMeter),
            unitWeightToNewtonsPerCubicMeter: KipToNewton / Math.Pow(InchToMeter, 3),
            temperatureUnit: TemperatureUnit.Fahrenheit),
        UnitPreset.KnM => new RisaUnitContext(
            "M; M; M2; M4; KN; KN/M; KN-M; MPA; C",
            UnitPreset.KnM,
            coordLengthToMeters: 1.0,
            sectionDimToMeters: 1.0,
            areaToSquareMeters: 1.0,
            inertiaToMetersToFourth: 1.0,
            sectionModulusToCubicMeters: 1.0,
            forceToNewtons: 1000.0,
            distributedLoadToNewtonsPerMeter: 1000.0,
            momentToNewtonMeters: 1000.0,
            stressToPascals: 1_000_000.0,
            unitWeightToNewtonsPerCubicMeter: 1000.0,
            temperatureUnit: TemperatureUnit.Celsius),
        UnitPreset.NMm => new RisaUnitContext(
            "MM; MM; MM2; MM4; N; N/MM; N-MM; MPA; C",
            UnitPreset.NMm,
            coordLengthToMeters: 1e-3,
            sectionDimToMeters: 1e-3,
            areaToSquareMeters: 1e-6,
            inertiaToMetersToFourth: 1e-12,
            sectionModulusToCubicMeters: 1e-9,
            forceToNewtons: 1.0,
            distributedLoadToNewtonsPerMeter: 1000.0,
            momentToNewtonMeters: 1e-3,
            stressToPascals: 1_000_000.0,
            unitWeightToNewtonsPerCubicMeter: 1e9,
            temperatureUnit: TemperatureUnit.Celsius),
        UnitPreset.LbFt => new RisaUnitContext(
            "FT; IN; IN2; IN4; LB; LB/FT; LB-FT; PSI; F",
            UnitPreset.LbFt,
            coordLengthToMeters: FootToMeter,
            sectionDimToMeters: InchToMeter,
            areaToSquareMeters: InchToMeter * InchToMeter,
            inertiaToMetersToFourth: Math.Pow(InchToMeter, 4),
            sectionModulusToCubicMeters: Math.Pow(InchToMeter, 3),
            forceToNewtons: PoundForceToNewton,
            distributedLoadToNewtonsPerMeter: PoundForceToNewton / FootToMeter,
            momentToNewtonMeters: PoundForceToNewton * FootToMeter,
            stressToPascals: PoundForceToNewton / (InchToMeter * InchToMeter),
            unitWeightToNewtonsPerCubicMeter: PoundForceToNewton / Math.Pow(FootToMeter, 3),
            temperatureUnit: TemperatureUnit.Fahrenheit),
        UnitPreset.Si => new RisaUnitContext(
            "M; M; M2; M4; N; N/M; N-M; PA; K",
            UnitPreset.Si,
            coordLengthToMeters: 1.0,
            sectionDimToMeters: 1.0,
            areaToSquareMeters: 1.0,
            inertiaToMetersToFourth: 1.0,
            sectionModulusToCubicMeters: 1.0,
            forceToNewtons: 1.0,
            distributedLoadToNewtonsPerMeter: 1.0,
            momentToNewtonMeters: 1.0,
            stressToPascals: 1.0,
            unitWeightToNewtonsPerCubicMeter: 1.0,
            temperatureUnit: TemperatureUnit.Kelvin),
        _ => Default,
    };

    public static bool TryParseSection(IReadOnlyList<RisaRecord> records, out RisaUnitContext context)
    {
        if (records.Count == 0)
        {
            context = Default;
            return false;
        }

        double? coordLength = null;
        string? coordLengthKey = null;
        double? secDim = null;
        double? area = null;
        double? inertia = null;
        double? secMod = null;
        double? force = null;
        string? forceKey = null;
        double? distLoad = null;
        double? moment = null;
        double? stress = null;
        double? unitWeight = null;
        TemperatureUnit? temp = null;

        var rawTokens = new List<string>();

        foreach (RisaRecord record in records)
        {
            // Handle 2-field Key; Value rows like "Length; ft;" or "Force; kip;"
            if (record.Fields.Count == 2 &&
                TryAssignKeyValue(
                    record.Fields[0], record.Fields[1],
                    ref coordLength, ref coordLengthKey, ref secDim, ref area, ref inertia, ref secMod,
                    ref force, ref forceKey, ref distLoad, ref moment, ref stress, ref unitWeight, ref temp))
            {
                rawTokens.Add($"{record.Fields[0]}={record.Fields[1]}");
                continue;
            }

            foreach (string field in record.Fields)
            {
                if (string.IsNullOrWhiteSpace(field))
                {
                    continue;
                }

                string trimmed = field.Trim();
                rawTokens.Add(trimmed);

                int eqIdx = trimmed.IndexOf('=', StringComparison.Ordinal);
                if (eqIdx > 0 && eqIdx < trimmed.Length - 1)
                {
                    string key = trimmed[..eqIdx].Trim();
                    string val = trimmed[(eqIdx + 1)..].Trim();
                    TryAssignKeyValue(
                        key, val,
                        ref coordLength, ref coordLengthKey, ref secDim, ref area, ref inertia, ref secMod,
                        ref force, ref forceKey, ref distLoad, ref moment, ref stress, ref unitWeight, ref temp);
                    continue;
                }

                // Handle preset names or numeric RISA unit flags
                if (TryParsePresetToken(trimmed, out UnitPreset presetMatch))
                {
                    context = FromPreset(presetMatch);
                    return true;
                }

                // Classify positional unit token
                if (TryParseLength(trimmed, out double lVal, out string lKey))
                {
                    if (!coordLength.HasValue)
                    {
                        coordLength = lVal;
                        coordLengthKey = lKey;
                    }
                    else if (!secDim.HasValue)
                    {
                        secDim = lVal;
                    }
                }
                else if (TryParseArea(trimmed, out double aVal))
                {
                    area ??= aVal;
                }
                else if (TryParseInertia(trimmed, out double iVal))
                {
                    inertia ??= iVal;
                }
                else if (TryParseSectionModulus(trimmed, out double sVal))
                {
                    secMod ??= sVal;
                }
                else if (TryParseForce(trimmed, out double fVal, out string fKey))
                {
                    force ??= fVal;
                    forceKey ??= fKey;
                }
                else if (TryParseDistLoad(trimmed, out double wVal))
                {
                    distLoad ??= wVal;
                }
                else if (TryParseMoment(trimmed, out double mVal))
                {
                    moment ??= mVal;
                }
                else if (TryParseStress(trimmed, out double sigVal))
                {
                    stress ??= sigVal;
                }
                else if (TryParseUnitWeight(trimmed, out double gammaVal))
                {
                    unitWeight ??= gammaVal;
                }
                else if (TryParseTemperature(trimmed, out TemperatureUnit tVal))
                {
                    temp ??= tVal;
                }
            }
        }

        if (!coordLength.HasValue && !force.HasValue && !stress.HasValue && !moment.HasValue && !distLoad.HasValue)
        {
            context = Default;
            return false;
        }

        double effCoord = coordLength ?? FootToMeter;
        string effCoordKey = coordLengthKey ?? (Math.Abs(effCoord - FootToMeter) < 1e-6 ? "ft" : "m");
        double effForce = force ?? KipToNewton;
        string effForceKey = forceKey ?? (Math.Abs(effForce - KipToNewton) < 1.0 ? "kip" : "kn");

        bool isUs = effForceKey is "kip" or "lb" || effCoordKey is "ft" or "in";
        double effSecDim = secDim ?? (effCoordKey switch
        {
            "ft" => InchToMeter,
            "in" => InchToMeter,
            _ => effCoord,
        });

        double effArea = area ?? (effSecDim * effSecDim);
        double effInertia = inertia ?? Math.Pow(effSecDim, 4);
        double effSecMod = secMod ?? Math.Pow(effSecDim, 3);
        double effDist = distLoad ?? (effForce / effCoord);
        double effMoment = moment ?? (effForce * effCoord);
        double effStress = stress ?? (effForce / (effSecDim * effSecDim));
        double effUnitWeight = unitWeight ?? (effForce / Math.Pow(effCoord, 3));
        TemperatureUnit effTemp = temp ?? (isUs ? TemperatureUnit.Fahrenheit : TemperatureUnit.Celsius);

        UnitPreset closest = (effForceKey, effCoordKey) switch
        {
            ("kip", "ft") => UnitPreset.KipFt,
            ("kip", "in") => UnitPreset.KipIn,
            ("kn", "m") => UnitPreset.KnM,
            ("n", "mm") => UnitPreset.NMm,
            ("lb", "ft") => UnitPreset.LbFt,
            ("n", "m") => UnitPreset.Si,
            ("kn", _) => UnitPreset.KnM,
            ("n", _) => UnitPreset.NMm,
            ("kip", _) => UnitPreset.KipFt,
            ("lb", _) => UnitPreset.LbFt,
            _ => UnitPreset.KnM,
        };

        string label = string.Join("; ", rawTokens);
        context = new RisaUnitContext(
            label,
            closest,
            effCoord,
            effSecDim,
            effArea,
            effInertia,
            effSecMod,
            effForce,
            effDist,
            effMoment,
            effStress,
            effUnitWeight,
            effTemp);
        return true;
    }

    private static bool TryAssignKeyValue(
        string rawKey,
        string rawVal,
        ref double? coordLength,
        ref string? coordLengthKey,
        ref double? secDim,
        ref double? area,
        ref double? inertia,
        ref double? secMod,
        ref double? force,
        ref string? forceKey,
        ref double? distLoad,
        ref double? moment,
        ref double? stress,
        ref double? unitWeight,
        ref TemperatureUnit? temp)
    {
        string k = rawKey.Trim().ToUpperInvariant().Replace("_", string.Empty, StringComparison.Ordinal);
        switch (k)
        {
            case "LENGTH" or "COORDLENGTH" or "COORDS":
                if (TryParseLength(rawVal, out double lVal, out string lKey))
                {
                    coordLength = lVal;
                    coordLengthKey = lKey;
                    return true;
                }

                return false;
            case "SECTIONDIM" or "SECTIONLENGTH" or "SECDIM" or "DIM":
                if (TryParseLength(rawVal, out double sdVal, out _))
                {
                    secDim = sdVal;
                    return true;
                }

                return false;
            case "AREA":
                if (TryParseArea(rawVal, out double aVal))
                {
                    area = aVal;
                    return true;
                }

                return false;
            case "INERTIA" or "MOMENTOFINERTIA":
                if (TryParseInertia(rawVal, out double iVal))
                {
                    inertia = iVal;
                    return true;
                }

                return false;
            case "SECTIONMODULUS" or "MODULUS":
                if (TryParseSectionModulus(rawVal, out double sVal))
                {
                    secMod = sVal;
                    return true;
                }

                return false;
            case "FORCE":
                if (TryParseForce(rawVal, out double fVal, out string fKey))
                {
                    force = fVal;
                    forceKey = fKey;
                    return true;
                }

                return false;
            case "DISTLOAD" or "DISTRIBUTEDFORCE" or "LINEARFORCE":
                if (TryParseDistLoad(rawVal, out double wVal))
                {
                    distLoad = wVal;
                    return true;
                }

                return false;
            case "MOMENT":
                if (TryParseMoment(rawVal, out double mVal))
                {
                    moment = mVal;
                    return true;
                }

                return false;
            case "STRESS":
                if (TryParseStress(rawVal, out double sigVal))
                {
                    stress = sigVal;
                    return true;
                }

                return false;
            case "UNITWEIGHT" or "DENSITY":
                if (TryParseUnitWeight(rawVal, out double gVal))
                {
                    unitWeight = gVal;
                    return true;
                }

                return false;
            case "TEMP" or "TEMPERATURE":
                if (TryParseTemperature(rawVal, out TemperatureUnit tVal))
                {
                    temp = tVal;
                    return true;
                }

                return false;
            default:
                return false;
        }
    }

    private static bool TryParsePresetToken(string token, out UnitPreset preset)
    {
        switch (token.Trim().ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal))
        {
            case "KIPFT" or "STANDARDIMPERIAL" or "IMPERIAL" or "US" or "0":
                preset = UnitPreset.KipFt;
                return true;
            case "KIPIN":
                preset = UnitPreset.KipIn;
                return true;
            case "KNM" or "STANDARDMETRIC" or "METRIC" or "1":
                preset = UnitPreset.KnM;
                return true;
            case "NMM":
                preset = UnitPreset.NMm;
                return true;
            case "LBFT":
                preset = UnitPreset.LbFt;
                return true;
            case "SI":
                preset = UnitPreset.Si;
                return true;
            default:
                preset = UnitPreset.KipFt;
                return false;
        }
    }

    private static bool TryParseLength(string token, out double toMeters, out string key)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "FT" or "FEET" or "FOOT":
                toMeters = FootToMeter;
                key = "ft";
                return true;
            case "IN" or "INCH" or "INCHES":
                toMeters = InchToMeter;
                key = "in";
                return true;
            case "M" or "METER" or "METERS":
                toMeters = 1.0;
                key = "m";
                return true;
            case "MM":
                toMeters = 1e-3;
                key = "mm";
                return true;
            case "CM":
                toMeters = 1e-2;
                key = "cm";
                return true;
            default:
                toMeters = 0.0;
                key = string.Empty;
                return false;
        }
    }

    private static bool TryParseArea(string token, out double toM2)
    {
        string u = token.Trim().ToUpperInvariant().Replace("^", string.Empty, StringComparison.Ordinal);
        switch (u)
        {
            case "IN2":
                toM2 = InchToMeter * InchToMeter;
                return true;
            case "FT2":
                toM2 = FootToMeter * FootToMeter;
                return true;
            case "M2":
                toM2 = 1.0;
                return true;
            case "MM2":
                toM2 = 1e-6;
                return true;
            case "CM2":
                toM2 = 1e-4;
                return true;
            default:
                toM2 = 0.0;
                return false;
        }
    }

    private static bool TryParseInertia(string token, out double toM4)
    {
        string u = token.Trim().ToUpperInvariant().Replace("^", string.Empty, StringComparison.Ordinal);
        switch (u)
        {
            case "IN4":
                toM4 = Math.Pow(InchToMeter, 4);
                return true;
            case "FT4":
                toM4 = Math.Pow(FootToMeter, 4);
                return true;
            case "M4":
                toM4 = 1.0;
                return true;
            case "MM4":
                toM4 = 1e-12;
                return true;
            case "CM4":
                toM4 = 1e-8;
                return true;
            default:
                toM4 = 0.0;
                return false;
        }
    }

    private static bool TryParseSectionModulus(string token, out double toM3)
    {
        string u = token.Trim().ToUpperInvariant().Replace("^", string.Empty, StringComparison.Ordinal);
        switch (u)
        {
            case "IN3":
                toM3 = Math.Pow(InchToMeter, 3);
                return true;
            case "FT3":
                toM3 = Math.Pow(FootToMeter, 3);
                return true;
            case "M3":
                toM3 = 1.0;
                return true;
            case "MM3":
                toM3 = 1e-9;
                return true;
            case "CM3":
                toM3 = 1e-6;
                return true;
            default:
                toM3 = 0.0;
                return false;
        }
    }

    private static bool TryParseForce(string token, out double toNewtons, out string key)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "K" or "KIP" or "KIPS":
                toNewtons = KipToNewton;
                key = "kip";
                return true;
            case "LB" or "LBF" or "LBS":
                toNewtons = PoundForceToNewton;
                key = "lb";
                return true;
            case "KN":
                toNewtons = 1000.0;
                key = "kn";
                return true;
            case "N":
                toNewtons = 1.0;
                key = "n";
                return true;
            case "KGF":
                toNewtons = StandardGravity;
                key = "kgf";
                return true;
            case "TON" or "TONF":
                toNewtons = 1000.0 * StandardGravity;
                key = "tonf";
                return true;
            default:
                toNewtons = 0.0;
                key = string.Empty;
                return false;
        }
    }

    private static bool TryParseDistLoad(string token, out double toNPerM)
    {
        string u = token.Trim().ToUpperInvariant();
        int slashIdx = u.IndexOf('/', StringComparison.Ordinal);
        if (slashIdx <= 0 || slashIdx >= u.Length - 1)
        {
            if (u is "KLF")
            {
                toNPerM = KipToNewton / FootToMeter;
                return true;
            }

            if (u is "PLF")
            {
                toNPerM = PoundForceToNewton / FootToMeter;
                return true;
            }

            toNPerM = 0.0;
            return false;
        }

        string num = u[..slashIdx].Trim();
        string den = u[(slashIdx + 1)..].Trim();
        if (TryParseForce(num, out double fVal, out _) && TryParseLength(den, out double lVal, out _))
        {
            toNPerM = fVal / lVal;
            return true;
        }

        toNPerM = 0.0;
        return false;
    }

    private static bool TryParseMoment(string token, out double toNm)
    {
        string u = token.Trim().ToUpperInvariant();
        foreach (char sep in (ReadOnlySpan<char>)['-', '*'])
        {
            int idx = u.IndexOf(sep);
            if (idx > 0 && idx < u.Length - 1)
            {
                string left = u[..idx].Trim();
                string right = u[(idx + 1)..].Trim();
                if (TryParseForce(left, out double fVal, out _) && TryParseLength(right, out double lVal, out _))
                {
                    toNm = fVal * lVal;
                    return true;
                }
            }
        }

        toNm = 0.0;
        return false;
    }

    private static bool TryParseStress(string token, out double toPa)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "KSI":
                toPa = KipToNewton / (InchToMeter * InchToMeter);
                return true;
            case "PSI":
                toPa = PoundForceToNewton / (InchToMeter * InchToMeter);
                return true;
            case "KSF":
                toPa = KipToNewton / (FootToMeter * FootToMeter);
                return true;
            case "PSF":
                toPa = PoundForceToNewton / (FootToMeter * FootToMeter);
                return true;
            case "MPA" or "N/MM2" or "N/MM^2":
                toPa = 1_000_000.0;
                return true;
            case "KPA" or "KN/M2" or "KN/M^2":
                toPa = 1000.0;
                return true;
            case "GPA":
                toPa = 1_000_000_000.0;
                return true;
            case "PA" or "N/M2" or "N/M^2":
                toPa = 1.0;
                return true;
            default:
                toPa = 0.0;
                return false;
        }
    }

    private static bool TryParseUnitWeight(string token, out double toNPerM3)
    {
        string u = token.Trim().ToUpperInvariant().Replace("^", string.Empty, StringComparison.Ordinal);
        switch (u)
        {
            case "KCF" or "K/FT3" or "KIP/FT3":
                toNPerM3 = KipToNewton / Math.Pow(FootToMeter, 3);
                return true;
            case "PCF" or "LB/FT3":
                toNPerM3 = PoundForceToNewton / Math.Pow(FootToMeter, 3);
                return true;
            case "KN/M3":
                toNPerM3 = 1000.0;
                return true;
            case "N/M3":
                toNPerM3 = 1.0;
                return true;
            case "N/MM3":
                toNPerM3 = 1e9;
                return true;
            case "KG/M3":
                toNPerM3 = StandardGravity;
                return true;
            default:
                toNPerM3 = 0.0;
                return false;
        }
    }

    private static bool TryParseTemperature(string token, out TemperatureUnit unit)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "F" or "°F" or "FAHRENHEIT":
                unit = TemperatureUnit.Fahrenheit;
                return true;
            case "C" or "°C" or "CELSIUS":
                unit = TemperatureUnit.Celsius;
                return true;
            case "K" or "KELVIN":
                unit = TemperatureUnit.Kelvin;
                return true;
            default:
                unit = TemperatureUnit.Celsius;
                return false;
        }
    }
}
