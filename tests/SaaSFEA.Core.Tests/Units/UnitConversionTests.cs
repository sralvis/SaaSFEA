using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Units;

public sealed class UnitConversionTests
{
    private const double RelativeTolerance = 1e-12;

    [Theory]
    [InlineData(LengthUnit.Meter, 12.5, 12.5)]
    [InlineData(LengthUnit.Millimeter, 254.0, 0.254)]
    [InlineData(LengthUnit.Centimeter, 100.0, 1.0)]
    [InlineData(LengthUnit.Foot, 10.0, 3.048)]
    [InlineData(LengthUnit.Inch, 12.0, 0.3048)]
    public void Length_ConvertsToSiAndRoundTrips(LengthUnit unit, double input, double expectedMeters)
    {
        Length quantity = Length.From(input, unit);

        Assert.Equal(expectedMeters, quantity.Meters, 12);
        Assert.Equal(input, quantity.To(unit), 12);
    }

    [Theory]
    [InlineData(ForceUnit.Newton, 1500.0, 1500.0)]
    [InlineData(ForceUnit.Kilonewton, 25.0, 25_000.0)]
    [InlineData(ForceUnit.PoundForce, 1000.0, 4448.2216152605)]
    [InlineData(ForceUnit.Kip, 10.0, 44_482.216152605)]
    public void Force_ConvertsToSiAndRoundTrips(ForceUnit unit, double input, double expectedNewtons)
    {
        Force quantity = Force.From(input, unit);

        Assert.Equal(expectedNewtons, quantity.Newtons, 9);
        Assert.Equal(input, quantity.To(unit), 12);
    }

    [Theory]
    [InlineData(MomentUnit.NewtonMeter, 500.0, 500.0)]
    [InlineData(MomentUnit.NewtonMillimeter, 500_000.0, 500.0)]
    [InlineData(MomentUnit.KilonewtonMeter, 12.0, 12_000.0)]
    [InlineData(MomentUnit.PoundFoot, 1000.0, 1355.8179483314004)]
    [InlineData(MomentUnit.KipFoot, 1.0, 1355.8179483314004)]
    [InlineData(MomentUnit.KipInch, 12.0, 1355.8179483314004)]
    public void Moment_ConvertsToSiAndRoundTrips(MomentUnit unit, double input, double expectedNewtonMeters)
    {
        Moment quantity = Moment.From(input, unit);

        Assert.Equal(expectedNewtonMeters, quantity.NewtonMeters, 9);
        Assert.Equal(input, quantity.To(unit), 12);
    }

    [Theory]
    [InlineData(StressUnit.Pascal, 1000.0, 1000.0)]
    [InlineData(StressUnit.Kilopascal, 50.0, 50_000.0)]
    [InlineData(StressUnit.Megapascal, 250.0, 250_000_000.0)]
    [InlineData(StressUnit.Gigapascal, 200.0, 200_000_000_000.0)]
    [InlineData(StressUnit.PoundPerSquareInch, 1000.0, 6_894_757.293168361)]
    [InlineData(StressUnit.KipPerSquareInch, 29_000.0, 199_947_961_501.88248)]
    [InlineData(StressUnit.PoundPerSquareFoot, 144.0, 6894.757293168361)]
    [InlineData(StressUnit.KipPerSquareFoot, 1.0, 47_880.25898033584)]
    public void Stress_ConvertsToSiAndRoundTrips(StressUnit unit, double input, double expectedPascals)
    {
        Stress quantity = Stress.From(input, unit);

        AssertRelativeEqual(expectedPascals, quantity.Pascals, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(DistributedLoadUnit.NewtonPerMeter, 1000.0, 1000.0)]
    [InlineData(DistributedLoadUnit.NewtonPerMillimeter, 1.0, 1000.0)]
    [InlineData(DistributedLoadUnit.KilonewtonPerMeter, 15.0, 15_000.0)]
    [InlineData(DistributedLoadUnit.PoundPerFoot, 1000.0, 14_593.902937206365)]
    [InlineData(DistributedLoadUnit.KipPerFoot, 1.0, 14_593.902937206365)]
    [InlineData(DistributedLoadUnit.KipPerInch, 1.0, 175_126.83524647638)]
    public void DistributedLoad_ConvertsToSiAndRoundTrips(DistributedLoadUnit unit, double input, double expectedNewtonsPerMeter)
    {
        DistributedLoad quantity = DistributedLoad.From(input, unit);

        AssertRelativeEqual(expectedNewtonsPerMeter, quantity.NewtonsPerMeter, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(AreaUnit.SquareMeter, 2.5, 2.5)]
    [InlineData(AreaUnit.SquareMillimeter, 1_000_000.0, 1.0)]
    [InlineData(AreaUnit.SquareCentimeter, 10_000.0, 1.0)]
    [InlineData(AreaUnit.SquareFoot, 1.0, 0.09290304)]
    [InlineData(AreaUnit.SquareInch, 144.0, 0.09290304)]
    public void Area_ConvertsToSiAndRoundTrips(AreaUnit unit, double input, double expectedSquareMeters)
    {
        Area quantity = Area.From(input, unit);

        AssertRelativeEqual(expectedSquareMeters, quantity.SquareMeters, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(InertiaUnit.MeterToFourth, 0.001, 0.001)]
    [InlineData(InertiaUnit.MillimeterToFourth, 1e12, 1.0)]
    [InlineData(InertiaUnit.CentimeterToFourth, 1e8, 1.0)]
    [InlineData(InertiaUnit.FootToFourth, 1.0, 0.0086309748412416)]
    [InlineData(InertiaUnit.InchToFourth, 20_736.0, 0.0086309748412416)]
    public void Inertia_ConvertsToSiAndRoundTrips(InertiaUnit unit, double input, double expectedMetersToFourth)
    {
        Inertia quantity = Inertia.From(input, unit);

        AssertRelativeEqual(expectedMetersToFourth, quantity.MetersToFourth, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(SectionModulusUnit.CubicMeter, 0.05, 0.05)]
    [InlineData(SectionModulusUnit.CubicMillimeter, 1e9, 1.0)]
    [InlineData(SectionModulusUnit.CubicCentimeter, 1e6, 1.0)]
    [InlineData(SectionModulusUnit.CubicFoot, 1.0, 0.028316846592)]
    [InlineData(SectionModulusUnit.CubicInch, 1728.0, 0.028316846592)]
    public void SectionModulus_ConvertsToSiAndRoundTrips(SectionModulusUnit unit, double input, double expectedCubicMeters)
    {
        SectionModulus quantity = SectionModulus.From(input, unit);

        AssertRelativeEqual(expectedCubicMeters, quantity.CubicMeters, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(MassUnit.Kilogram, 500.0, 500.0)]
    [InlineData(MassUnit.MetricTon, 2.5, 2500.0)]
    [InlineData(MassUnit.PoundMass, 100.0, 45.359237)]
    [InlineData(MassUnit.Slug, 1.0, 14.593902937206365)]
    public void Mass_ConvertsToSiAndRoundTrips(MassUnit unit, double input, double expectedKilograms)
    {
        Mass quantity = Mass.From(input, unit);

        AssertRelativeEqual(expectedKilograms, quantity.Kilograms, RelativeTolerance);
        AssertRelativeEqual(input, quantity.To(unit), RelativeTolerance);
    }

    [Theory]
    [InlineData(TemperatureUnit.Kelvin, 273.15, 273.15)]
    [InlineData(TemperatureUnit.Celsius, 0.0, 273.15)]
    [InlineData(TemperatureUnit.Celsius, 100.0, 373.15)]
    [InlineData(TemperatureUnit.Fahrenheit, 32.0, 273.15)]
    [InlineData(TemperatureUnit.Fahrenheit, 212.0, 373.15)]
    [InlineData(TemperatureUnit.Fahrenheit, -40.0, 233.15)]
    public void Temperature_ConvertsToSiAndRoundTrips(TemperatureUnit unit, double input, double expectedKelvins)
    {
        Temperature quantity = Temperature.From(input, unit);

        Assert.Equal(expectedKelvins, quantity.Kelvins, 10);
        Assert.Equal(input, quantity.To(unit), 10);
    }

    [Theory]
    [InlineData(AngleUnit.Radian, Math.PI, Math.PI)]
    [InlineData(AngleUnit.Degree, 180.0, Math.PI)]
    [InlineData(AngleUnit.Degree, 90.0, Math.PI / 2.0)]
    public void Angle_ConvertsToSiAndRoundTrips(AngleUnit unit, double input, double expectedRadians)
    {
        Angle quantity = Angle.From(input, unit);

        Assert.Equal(expectedRadians, quantity.Radians, 12);
        Assert.Equal(input, quantity.To(unit), 12);
    }

    [Theory]
    [InlineData(UnitPreset.Si)]
    [InlineData(UnitPreset.KipFt)]
    [InlineData(UnitPreset.KipIn)]
    [InlineData(UnitPreset.KnM)]
    [InlineData(UnitPreset.NMm)]
    [InlineData(UnitPreset.LbFt)]
    public void UnitSystem_AllQuantitiesRoundTripThroughEveryPreset(UnitPreset preset)
    {
        UnitSystem system = UnitSystem.FromPreset(preset);
        const double input = 42.375;

        AssertRelativeEqual(input, system.ToDisplay(system.LengthFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.ForceFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.MomentFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.StressFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.DistributedLoadFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.AreaFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.InertiaFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.SectionModulusFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.MassFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.TemperatureFromDisplay(input)), RelativeTolerance);
        AssertRelativeEqual(input, system.ToDisplay(system.AngleFromDisplay(input)), RelativeTolerance);
    }

    [Theory]
    [InlineData("kip-ft", UnitPreset.KipFt)]
    [InlineData("KIP-IN", UnitPreset.KipIn)]
    [InlineData("kN-m", UnitPreset.KnM)]
    [InlineData("N-mm", UnitPreset.NMm)]
    [InlineData("lb-ft", UnitPreset.LbFt)]
    [InlineData("si", UnitPreset.Si)]
    public void UnitSystem_ParsePreset_RecognizesAllPresetNames(string name, UnitPreset expectedPreset)
    {
        UnitSystem parsed = UnitSystem.ParsePreset(name);
        Assert.Equal(expectedPreset, parsed.Preset);
    }

    [Fact]
    public void UnitSystem_ParsePreset_RejectsUnknownName()
    {
        Assert.Throws<ArgumentException>(() => UnitSystem.ParsePreset("ton-yd"));
        Assert.Throws<ArgumentException>(() => UnitSystem.ParsePreset("   "));
    }

    [Fact]
    public void UnitSystem_FormatAndSymbols_MatchPresetDefinitions()
    {
        UnitSystem kipFt = UnitSystem.KipFt;
        Length span = Length.FromFeet(24.5);

        Assert.Equal("ft", kipFt.LengthSymbol);
        Assert.Equal("kip", kipFt.ForceSymbol);
        Assert.Equal("kip·ft", kipFt.MomentSymbol);
        Assert.Equal("ksi", kipFt.StressSymbol);
        Assert.Equal("kip/ft", kipFt.DistributedLoadSymbol);
        Assert.Equal("24.500 ft", kipFt.Format(span));
    }

    [Fact]
    public void DimensionalOperators_ProduceConsistentSiQuantities()
    {
        Force p = Force.FromKips(10.0);
        Length l = Length.FromFeet(12.0);
        Moment m = p * l;
        Assert.Equal(120.0, m.ToKipFeet(), 10);

        DistributedLoad w = DistributedLoad.FromKipsPerFoot(2.0);
        Force totalLoad = w * l;
        Assert.Equal(24.0, totalLoad.ToKips(), 10);
        Assert.Equal(2.0, (totalLoad / l).ToKipsPerFoot(), 10);

        Area a = Length.FromInches(10.0) * Length.FromInches(2.0);
        Assert.Equal(20.0, a.ToSquareInches(), 10);

        Stress sigma = p / a;
        Assert.Equal(0.5, sigma.ToKsi(), 10);
        Assert.Equal(10.0, (sigma * a).ToKips(), 10);

        SectionModulus s = SectionModulus.FromCubicInches(60.0);
        Stress bendingStress = m / s;
        Assert.Equal(24.0, bendingStress.ToKsi(), 10);
    }

    private static void AssertRelativeEqual(double expected, double actual, double tolerance)
    {
        double scale = Math.Max(1.0, Math.Abs(expected));
        Assert.True(
            Math.Abs(expected - actual) <= tolerance * scale,
            $"Expected {expected:G17}, actual {actual:G17} (diff {Math.Abs(expected - actual):E3}).");
    }
}
