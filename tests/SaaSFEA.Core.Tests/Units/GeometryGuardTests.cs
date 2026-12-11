using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Units;

public sealed class GeometryGuardTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(42.5)]
    [InlineData(-10.0)]
    public void EnsureFinite_AcceptsFiniteValues(double value)
    {
        Assert.Equal(value, GeometryGuard.EnsureFinite(value));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EnsureFinite_RejectsNonFiniteValues(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureFinite(value));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1e-12)]
    [InlineData(100.0)]
    public void EnsureNonNegative_Double_AcceptsZeroAndPositive(double value)
    {
        Assert.Equal(value, GeometryGuard.EnsureNonNegative(value));
    }

    [Theory]
    [InlineData(-1e-12)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EnsureNonNegative_Double_RejectsNegativeAndNonFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(value));
    }

    [Theory]
    [InlineData(1e-12)]
    [InlineData(25.0)]
    public void EnsurePositive_Double_AcceptsStrictlyPositive(double value)
    {
        Assert.Equal(value, GeometryGuard.EnsurePositive(value));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EnsurePositive_Double_RejectsZeroNegativeAndNonFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(value));
    }

    [Fact]
    public void StronglyTypedGuards_AcceptValidQuantitiesAndRejectInvalid()
    {
        Assert.Equal(Length.Zero, GeometryGuard.EnsureNonNegative(Length.Zero));
        Assert.Equal(Length.FromMeters(3.0), GeometryGuard.EnsurePositive(Length.FromMeters(3.0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(Length.FromMeters(-0.1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(Length.Zero));

        Assert.Equal(Area.Zero, GeometryGuard.EnsureNonNegative(Area.Zero));
        Assert.Equal(Area.FromSquareMeters(0.02), GeometryGuard.EnsurePositive(Area.FromSquareMeters(0.02)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(Area.FromSquareMeters(-1.0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(Area.Zero));

        Assert.Equal(Inertia.Zero, GeometryGuard.EnsureNonNegative(Inertia.Zero));
        Assert.Equal(Inertia.FromMetersToFourth(1e-4), GeometryGuard.EnsurePositive(Inertia.FromMetersToFourth(1e-4)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(Inertia.FromMetersToFourth(-1e-6)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(Inertia.Zero));

        Assert.Equal(SectionModulus.Zero, GeometryGuard.EnsureNonNegative(SectionModulus.Zero));
        Assert.Equal(SectionModulus.FromCubicMeters(1e-3), GeometryGuard.EnsurePositive(SectionModulus.FromCubicMeters(1e-3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(SectionModulus.FromCubicMeters(-1e-5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(SectionModulus.Zero));

        Assert.Equal(Mass.Zero, GeometryGuard.EnsureNonNegative(Mass.Zero));
        Assert.Equal(Mass.FromKilograms(78.5), GeometryGuard.EnsurePositive(Mass.FromKilograms(78.5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(Mass.FromKilograms(-1.0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(Mass.Zero));

        Assert.Equal(Stress.Zero, GeometryGuard.EnsureNonNegative(Stress.Zero));
        Assert.Equal(Stress.FromMegapascals(200_000.0), GeometryGuard.EnsurePositive(Stress.FromMegapascals(200_000.0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureNonNegative(Stress.FromPascals(-1.0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsurePositive(Stress.Zero));

        Assert.Equal(Temperature.AbsoluteZero, GeometryGuard.EnsureValidAbsoluteTemperature(Temperature.AbsoluteZero));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GeometryGuard.EnsureValidAbsoluteTemperature(Temperature.FromKelvins(-0.01)));
    }

    [Fact]
    public void EnsureValidCoordinates_RejectsNonFiniteComponents()
    {
        GeometryGuard.EnsureValidCoordinates(1.0, -2.5, 3.0);

        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureValidCoordinates(double.NaN, 0.0, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureValidCoordinates(0.0, double.PositiveInfinity, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeometryGuard.EnsureValidCoordinates(0.0, 0.0, double.NegativeInfinity));
    }

    [Fact]
    public void EnsureDistinctPoints_ComputesDistanceAndRejectsCoincidentPoints()
    {
        Length distance = GeometryGuard.EnsureDistinctPoints(1.0, 2.0, 0.0, 4.0, 6.0, 0.0);
        Assert.Equal(5.0, distance.Meters, 12);

        Assert.Throws<ArgumentException>(() =>
            GeometryGuard.EnsureDistinctPoints(1.0, 2.0, 3.0, 1.0, 2.0, 3.0));

        Assert.Throws<ArgumentException>(() =>
            GeometryGuard.EnsureDistinctPoints(0.0, 0.0, 0.0, 1e-10, 0.0, 0.0));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GeometryGuard.EnsureDistinctPoints(0.0, 0.0, 0.0, 1.0, 0.0, 0.0, toleranceMeters: -1e-6));
    }
}
