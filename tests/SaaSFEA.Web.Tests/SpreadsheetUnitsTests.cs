using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Spreadsheets;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies live unit conversions and preset resolution in <see cref="SpreadsheetUnitCatalog"/>.
/// </summary>
public sealed class SpreadsheetUnitsTests
{
    [Theory]
    [InlineData(UnitPreset.KipFt)]
    [InlineData(UnitPreset.KipIn)]
    [InlineData(UnitPreset.KnM)]
    [InlineData(UnitPreset.NMm)]
    [InlineData(UnitPreset.LbFt)]
    [InlineData(UnitPreset.Si)]
    public void AllUnitKinds_RoundTripAcrossAllPresets(UnitPreset preset)
    {
        UnitSystem sys = UnitSystem.FromPreset(preset);
        foreach (SpreadsheetUnitKind kind in Enum.GetValues<SpreadsheetUnitKind>())
        {
            SpreadsheetUnitOption opt = SpreadsheetUnitCatalog.GetDefaultOption(kind, sys);
            double siInput = 123.456;
            double display = opt.FromSi(siInput);
            double siRoundTrip = opt.ToSi(display);
            Assert.Equal(siInput, siRoundTrip, precision: 10);
        }
    }

    [Fact]
    public void ThermalUnits_ConvertDeltaWithoutAbsoluteOffset()
    {
        SpreadsheetUnitOption dF = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.TemperatureDelta, UnitSystem.KipFt);
        double kelvin = dF.ToSi(100.0);
        Assert.Equal(100.0 * (5.0 / 9.0), kelvin, precision: 10);
        Assert.Equal(100.0, dF.FromSi(kelvin), precision: 10);

        SpreadsheetUnitOption alphaF = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.ThermalExpansion, UnitSystem.KipFt);
        Assert.Equal(1.17e-5, alphaF.ToSi(6.5e-6), precision: 12);

        SpreadsheetUnitOption gradF = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.ThermalGradient, UnitSystem.KipFt);
        double gradKPerM = 40.0;
        double gradFPerFt = gradF.FromSi(gradKPerM);
        Assert.Equal(40.0 * 1.8 * 0.3048, gradFPerFt, precision: 8);
    }

    [Fact]
    public void Density_ConvertsSteelBetweenMetricAndUsCustomary()
    {
        SpreadsheetUnitOption kgM3 = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Density, UnitSystem.KnM);
        SpreadsheetUnitOption pcf = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Density, UnitSystem.KipFt);

        Assert.Equal("kg/m³", kgM3.Symbol);
        Assert.Equal("lbm/ft³", pcf.Symbol);

        double steelPcf = pcf.FromSi(7850.0);
        Assert.InRange(steelPcf, 489.9, 490.2);
    }
}
