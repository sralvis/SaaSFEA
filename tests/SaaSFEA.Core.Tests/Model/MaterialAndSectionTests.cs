using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Model;

public sealed class MaterialAndSectionTests
{
    [Fact]
    public void MaterialPresets_ProvideValidEngineeringProperties()
    {
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        Assert.Equal(MaterialCategory.Steel, a992.Category);
        Assert.Equal(29000.0, a992.ElasticModulus.To(StressUnit.KipPerSquareInch), 6);
        Assert.Equal(50.0, a992.YieldStrength!.Value.To(StressUnit.KipPerSquareInch), 6);
        Assert.Equal(65.0, a992.UltimateStrength!.Value.To(StressUnit.KipPerSquareInch), 6);
        Assert.True(a992.ShearModulus.Pascals > 0.0);

        IsotropicMaterial a36 = MaterialPresets.SteelA36();
        Assert.Equal(36.0, a36.YieldStrength!.Value.To(StressUnit.KipPerSquareInch), 6);

        IsotropicMaterial concPsi = MaterialPresets.Concrete4000Psi();
        Assert.Equal(MaterialCategory.Concrete, concPsi.Category);
        Assert.Equal(4000.0, concPsi.CompressiveStrength!.Value.To(StressUnit.PoundPerSquareInch), 4);
        Assert.Equal(57000.0 * Math.Sqrt(4000.0), concPsi.ElasticModulus.To(StressUnit.PoundPerSquareInch), 2);

        IsotropicMaterial concMPa = MaterialPresets.Concrete30MPa();
        Assert.Equal(30.0, concMPa.CompressiveStrength!.Value.To(StressUnit.Megapascal), 4);

        OrthotropicMaterial wood = MaterialPresets.WoodDouglasFirLarch();
        Assert.Equal(MaterialCategory.Wood, wood.Category);
        Assert.Equal(1600.0, wood.Ex.To(StressUnit.KipPerSquareInch), 6);
        Assert.True(wood.Ex.Pascals > wood.Ey.Pascals);

        IsotropicMaterial aluminum = MaterialPresets.Aluminum6061T6();
        Assert.Equal(MaterialCategory.Aluminum, aluminum.Category);
        Assert.Equal(10100.0, aluminum.ElasticModulus.To(StressUnit.KipPerSquareInch), 6);

        IsotropicMaterial cfs = MaterialPresets.ColdFormedSteel50Ksi();
        Assert.Equal(MaterialCategory.ColdFormed, cfs.Category);
        Assert.Equal(29500.0, cfs.ElasticModulus.To(StressUnit.KipPerSquareInch), 6);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(0.5)]
    [InlineData(0.75)]
    [InlineData(double.NaN)]
    public void IsotropicMaterial_InvalidPoissonsRatio_Throws(double nu)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new IsotropicMaterial("M1", "Bad", MaterialCategory.Steel, Stress.FromGigapascals(200), nu, 7850));
    }

    [Fact]
    public void RectangularSection_MatchesAnalyticalFormulas()
    {
        Length b = Length.FromMeters(0.2);
        Length h = Length.FromMeters(0.4);
        CrossSection sec = CrossSection.CreateRectangular("SEC-RECT", "200x400", b, h);

        Assert.Equal(CrossSectionShapeType.Rectangular, sec.ShapeType);
        Assert.Equal(0.08, sec.Area.SquareMeters, 10);
        Assert.Equal(0.2 * Math.Pow(0.4, 3) / 12.0, sec.InertiaZ.MetersToFourth, 12);
        Assert.Equal(0.4 * Math.Pow(0.2, 3) / 12.0, sec.InertiaY.MetersToFourth, 12);
        Assert.Equal(0.2 * Math.Pow(0.4, 2) / 6.0, sec.SectionModulusZ.CubicMeters, 12);
        Assert.Equal(0.2 * Math.Pow(0.4, 2) / 4.0, sec.PlasticModulusZ.CubicMeters, 12);
        Assert.Equal((5.0 / 6.0) * 0.08, sec.ShearAreaZ.SquareMeters, 12);
        Assert.True(sec.TorsionalConstant.MetersToFourth > 0.0);
    }

    [Fact]
    public void PipeSection_MatchesAnalyticalFormulas()
    {
        Length d = Length.FromMillimeters(200);
        Length t = Length.FromMillimeters(10);
        CrossSection pipe = CrossSection.CreatePipe("SEC-PIPE", "PIPE200x10", d, t);

        double ro = 0.1;
        double ri = 0.09;
        Assert.Equal(CrossSectionShapeType.Pipe, pipe.ShapeType);
        Assert.Equal(Math.PI * ((ro * ro) - (ri * ri)), pipe.Area.SquareMeters, 10);
        Assert.Equal(Math.PI * 0.25 * (Math.Pow(ro, 4) - Math.Pow(ri, 4)), pipe.InertiaZ.MetersToFourth, 12);
        Assert.Equal(2.0 * pipe.InertiaZ.MetersToFourth, pipe.TorsionalConstant.MetersToFourth, 12);
    }

    [Fact]
    public void TubeSection_MatchesAnalyticalFormulas()
    {
        CrossSection tube = CrossSection.CreateTube(
            "SEC-HSS",
            "HSS8x6x1/2",
            Length.FromInches(6),
            Length.FromInches(8),
            Length.FromInches(0.5));

        Assert.Equal(CrossSectionShapeType.Tube, tube.ShapeType);
        Assert.True(tube.Area.To(AreaUnit.SquareInch) > 11.0 && tube.Area.To(AreaUnit.SquareInch) < 14.0);
        Assert.True(tube.InertiaZ.To(InertiaUnit.InchToFourth) > tube.InertiaY.To(InertiaUnit.InchToFourth));
        Assert.True(tube.TorsionalConstant.To(InertiaUnit.InchToFourth) > 0.0);
    }

    [Fact]
    public void IShapeChannelAngleTee_ComputeValidPositiveProperties()
    {
        CrossSection iShape = CrossSection.CreateIShape(
            "SEC-W", "W14X90",
            Length.FromInches(14.0), Length.FromInches(14.5), Length.FromInches(0.71), Length.FromInches(0.44));
        Assert.Equal(CrossSectionShapeType.IShape, iShape.ShapeType);
        Assert.True(iShape.WarpingConstantM6 > 0.0);
        Assert.True(iShape.PlasticModulusZ.To(SectionModulusUnit.CubicInch) > iShape.SectionModulusZ.To(SectionModulusUnit.CubicInch));

        CrossSection channel = CrossSection.CreateChannel(
            "SEC-C", "C10X15.3",
            Length.FromInches(10.0), Length.FromInches(2.6), Length.FromInches(0.436), Length.FromInches(0.24));
        Assert.Equal(CrossSectionShapeType.Channel, channel.ShapeType);
        Assert.True(channel.InertiaZ.To(InertiaUnit.InchToFourth) > channel.InertiaY.To(InertiaUnit.InchToFourth));

        CrossSection angle = CrossSection.CreateAngle(
            "SEC-L", "L4x4x1/2",
            Length.FromInches(4.0), Length.FromInches(4.0), Length.FromInches(0.5));
        Assert.Equal(CrossSectionShapeType.Angle, angle.ShapeType);
        Assert.Equal(3.75, angle.Area.To(AreaUnit.SquareInch), 6);
        Assert.Equal(angle.InertiaZ.To(InertiaUnit.InchToFourth), angle.InertiaY.To(InertiaUnit.InchToFourth), 6);

        CrossSection tee = CrossSection.CreateTee(
            "SEC-WT", "WT7X45",
            Length.FromInches(7.0), Length.FromInches(14.5), Length.FromInches(0.71), Length.FromInches(0.44));
        Assert.Equal(CrossSectionShapeType.Tee, tee.ShapeType);
        Assert.True(tee.Area.To(AreaUnit.SquareInch) > 0.0);
    }

    [Fact]
    public void ParametricSections_InvalidThickness_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            CrossSection.CreatePipe("P", "Bad", Length.FromMillimeters(100), Length.FromMillimeters(50)));
        Assert.Throws<ArgumentException>(() =>
            CrossSection.CreateTube("T", "Bad", Length.FromMillimeters(100), Length.FromMillimeters(200), Length.FromMillimeters(50)));
        Assert.Throws<ArgumentException>(() =>
            CrossSection.CreateIShape("I", "Bad", Length.FromMillimeters(100), Length.FromMillimeters(100), Length.FromMillimeters(50), Length.FromMillimeters(10)));
        Assert.Throws<ArgumentException>(() =>
            CrossSection.CreateAngle("A", "Bad", Length.FromMillimeters(50), Length.FromMillimeters(100), Length.FromMillimeters(50)));
    }
}
