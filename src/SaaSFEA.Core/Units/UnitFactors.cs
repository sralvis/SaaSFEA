namespace SaaSFEA.Core.Units;

/// <summary>
/// Provides exact NIST / ISO 80000 conversion factors to canonical SI units (m, N, rad, Pa, kg).
/// </summary>
internal static class UnitFactors
{
    internal const double InchToMeter = 0.0254;
    internal const double FootToMeter = 0.3048;
    internal const double PoundMassToKilogram = 0.45359237;
    internal const double StandardGravity = 9.80665;
    internal const double PoundForceToNewton = PoundMassToKilogram * StandardGravity; // 4.4482216152605
    internal const double KipToNewton = 1000.0 * PoundForceToNewton;
    internal const double CelsiusOffset = 273.15;

    internal static double ToMetersFactor(LengthUnit unit) => unit switch
    {
        LengthUnit.Meter => 1.0,
        LengthUnit.Millimeter => 1e-3,
        LengthUnit.Centimeter => 1e-2,
        LengthUnit.Foot => FootToMeter,
        LengthUnit.Inch => InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit."),
    };

    internal static double ToNewtonsFactor(ForceUnit unit) => unit switch
    {
        ForceUnit.Newton => 1.0,
        ForceUnit.Kilonewton => 1e3,
        ForceUnit.PoundForce => PoundForceToNewton,
        ForceUnit.Kip => KipToNewton,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported force unit."),
    };

    internal static double ToNewtonMetersFactor(MomentUnit unit) => unit switch
    {
        MomentUnit.NewtonMeter => 1.0,
        MomentUnit.NewtonMillimeter => 1e-3,
        MomentUnit.KilonewtonMeter => 1e3,
        MomentUnit.PoundFoot => PoundForceToNewton * FootToMeter,
        MomentUnit.KipFoot => KipToNewton * FootToMeter,
        MomentUnit.KipInch => KipToNewton * InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported moment unit."),
    };

    internal static double ToPascalsFactor(StressUnit unit) => unit switch
    {
        StressUnit.Pascal => 1.0,
        StressUnit.Kilopascal => 1e3,
        StressUnit.Megapascal => 1e6,
        StressUnit.Gigapascal => 1e9,
        StressUnit.PoundPerSquareInch => PoundForceToNewton / (InchToMeter * InchToMeter),
        StressUnit.KipPerSquareInch => KipToNewton / (InchToMeter * InchToMeter),
        StressUnit.PoundPerSquareFoot => PoundForceToNewton / (FootToMeter * FootToMeter),
        StressUnit.KipPerSquareFoot => KipToNewton / (FootToMeter * FootToMeter),
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported stress unit."),
    };

    internal static double ToNewtonsPerMeterFactor(DistributedLoadUnit unit) => unit switch
    {
        DistributedLoadUnit.NewtonPerMeter => 1.0,
        DistributedLoadUnit.NewtonPerMillimeter => 1e3,
        DistributedLoadUnit.KilonewtonPerMeter => 1e3,
        DistributedLoadUnit.PoundPerFoot => PoundForceToNewton / FootToMeter,
        DistributedLoadUnit.KipPerFoot => KipToNewton / FootToMeter,
        DistributedLoadUnit.KipPerInch => KipToNewton / InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported distributed load unit."),
    };

    internal static double ToSquareMetersFactor(AreaUnit unit) => unit switch
    {
        AreaUnit.SquareMeter => 1.0,
        AreaUnit.SquareMillimeter => 1e-6,
        AreaUnit.SquareCentimeter => 1e-4,
        AreaUnit.SquareFoot => FootToMeter * FootToMeter,
        AreaUnit.SquareInch => InchToMeter * InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported area unit."),
    };

    internal static double ToMetersToFourthFactor(InertiaUnit unit) => unit switch
    {
        InertiaUnit.MeterToFourth => 1.0,
        InertiaUnit.MillimeterToFourth => 1e-12,
        InertiaUnit.CentimeterToFourth => 1e-8,
        InertiaUnit.FootToFourth => FootToMeter * FootToMeter * FootToMeter * FootToMeter,
        InertiaUnit.InchToFourth => InchToMeter * InchToMeter * InchToMeter * InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported inertia unit."),
    };

    internal static double ToCubicMetersFactor(SectionModulusUnit unit) => unit switch
    {
        SectionModulusUnit.CubicMeter => 1.0,
        SectionModulusUnit.CubicMillimeter => 1e-9,
        SectionModulusUnit.CubicCentimeter => 1e-6,
        SectionModulusUnit.CubicFoot => FootToMeter * FootToMeter * FootToMeter,
        SectionModulusUnit.CubicInch => InchToMeter * InchToMeter * InchToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported section modulus unit."),
    };

    internal static double ToKilogramsFactor(MassUnit unit) => unit switch
    {
        MassUnit.Kilogram => 1.0,
        MassUnit.MetricTon => 1000.0,
        MassUnit.PoundMass => PoundMassToKilogram,
        MassUnit.Slug => PoundForceToNewton / FootToMeter,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported mass unit."),
    };

    internal static double ToRadiansFactor(AngleUnit unit) => unit switch
    {
        AngleUnit.Radian => 1.0,
        AngleUnit.Degree => Math.PI / 180.0,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported angle unit."),
    };
}
