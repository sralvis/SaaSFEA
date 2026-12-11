using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Provides standard engineering material presets in canonical SI units for Steel, Concrete, Wood, Aluminum, and Cold-Formed Steel.
/// </summary>
public static class MaterialPresets
{
    /// <summary>
    /// ASTM A992 structural steel (<c>E = 29,000 ksi</c>, <c>Fy = 50 ksi</c>, <c>Fu = 65 ksi</c>).
    /// </summary>
    public static IsotropicMaterial SteelA992(string id = "MAT-A992") => new(
        id: id,
        name: "ASTM A992 Steel",
        category: MaterialCategory.Steel,
        elasticModulus: Stress.FromKsi(29000.0),
        poissonsRatio: 0.30,
        densityKgPerCubicMeter: 7850.0,
        thermalExpansionCoefficient: 1.17e-5)
    {
        YieldStrength = Stress.FromKsi(50.0),
        UltimateStrength = Stress.FromKsi(65.0),
    };

    /// <summary>
    /// ASTM A36 carbon structural steel (<c>E = 29,000 ksi</c>, <c>Fy = 36 ksi</c>, <c>Fu = 58 ksi</c>).
    /// </summary>
    public static IsotropicMaterial SteelA36(string id = "MAT-A36") => new(
        id: id,
        name: "ASTM A36 Steel",
        category: MaterialCategory.Steel,
        elasticModulus: Stress.FromKsi(29000.0),
        poissonsRatio: 0.30,
        densityKgPerCubicMeter: 7850.0,
        thermalExpansionCoefficient: 1.17e-5)
    {
        YieldStrength = Stress.FromKsi(36.0),
        UltimateStrength = Stress.FromKsi(58.0),
    };

    /// <summary>
    /// Normal-weight structural concrete with <c>f'c = 4,000 psi</c> per ACI 318 (<c>Ec = 57,000 * sqrt(f'c)</c>).
    /// </summary>
    public static IsotropicMaterial Concrete4000Psi(string id = "MAT-CONC-4000")
    {
        double fcPsi = 4000.0;
        double ecPsi = 57000.0 * Math.Sqrt(fcPsi);
        return new IsotropicMaterial(
            id: id,
            name: "Concrete 4000 psi (Normal Weight)",
            category: MaterialCategory.Concrete,
            elasticModulus: Stress.FromPsi(ecPsi),
            poissonsRatio: 0.20,
            densityKgPerCubicMeter: 2400.0,
            thermalExpansionCoefficient: 9.9e-6)
        {
            CompressiveStrength = Stress.FromPsi(fcPsi),
        };
    }

    /// <summary>
    /// Normal-weight structural concrete with <c>f'c = 30 MPa</c> (<c>Ec = 4,700 * sqrt(f'c)</c> MPa).
    /// </summary>
    public static IsotropicMaterial Concrete30MPa(string id = "MAT-CONC-30MPA")
    {
        double fcMPa = 30.0;
        double ecMPa = 4700.0 * Math.Sqrt(fcMPa);
        return new IsotropicMaterial(
            id: id,
            name: "Concrete 30 MPa (Normal Weight)",
            category: MaterialCategory.Concrete,
            elasticModulus: Stress.FromMegapascals(ecMPa),
            poissonsRatio: 0.20,
            densityKgPerCubicMeter: 2400.0,
            thermalExpansionCoefficient: 1.0e-5)
        {
            CompressiveStrength = Stress.FromMegapascals(fcMPa),
        };
    }

    /// <summary>
    /// Douglas Fir-Larch No. 2 structural lumber modeled as an orthotropic wood material.
    /// </summary>
    public static OrthotropicMaterial WoodDouglasFirLarch(string id = "MAT-WOOD-DFL2") => new(
        id: id,
        name: "Douglas Fir-Larch No. 2",
        category: MaterialCategory.Wood,
        ex: Stress.FromKsi(1600.0),
        ey: Stress.FromKsi(80.0),
        ez: Stress.FromKsi(80.0),
        nuxy: 0.35,
        nuyz: 0.40,
        nuxz: 0.35,
        gxy: Stress.FromKsi(100.0),
        gyz: Stress.FromKsi(12.0),
        gxz: Stress.FromKsi(100.0),
        densityKgPerCubicMeter: 500.0,
        alphaX: 4.5e-6,
        alphaY: 3.0e-5,
        alphaZ: 3.0e-5);

    /// <summary>
    /// Aluminum alloy 6061-T6 (<c>E = 10,100 ksi</c>, <c>Fy = 35 ksi</c>, <c>Fu = 38 ksi</c>).
    /// </summary>
    public static IsotropicMaterial Aluminum6061T6(string id = "MAT-AL-6061T6") => new(
        id: id,
        name: "Aluminum 6061-T6",
        category: MaterialCategory.Aluminum,
        elasticModulus: Stress.FromKsi(10100.0),
        poissonsRatio: 0.33,
        densityKgPerCubicMeter: 2700.0,
        thermalExpansionCoefficient: 2.36e-5)
    {
        YieldStrength = Stress.FromKsi(35.0),
        UltimateStrength = Stress.FromKsi(38.0),
    };

    /// <summary>
    /// Cold-formed structural steel per AISI S100 (<c>E = 29,500 ksi</c>, <c>Fy = 50 ksi</c>, <c>Fu = 65 ksi</c>).
    /// </summary>
    public static IsotropicMaterial ColdFormedSteel50Ksi(string id = "MAT-CFS-50") => new(
        id: id,
        name: "Cold-Formed Steel (50 ksi)",
        category: MaterialCategory.ColdFormed,
        elasticModulus: Stress.FromKsi(29500.0),
        poissonsRatio: 0.30,
        densityKgPerCubicMeter: 7850.0,
        thermalExpansionCoefficient: 1.17e-5)
    {
        YieldStrength = Stress.FromKsi(50.0),
        UltimateStrength = Stress.FromKsi(65.0),
    };
}
