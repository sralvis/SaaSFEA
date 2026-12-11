using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Identifies the engineering category of a structural material.
/// </summary>
public enum MaterialCategory
{
    /// <summary>Hot-rolled structural steel.</summary>
    Steel = 0,

    /// <summary>Structural concrete.</summary>
    Concrete = 1,

    /// <summary>Structural timber or engineered wood.</summary>
    Wood = 2,

    /// <summary>Structural aluminum alloy.</summary>
    Aluminum = 3,

    /// <summary>Cold-formed steel.</summary>
    ColdFormed = 4,

    /// <summary>User-defined or other material.</summary>
    Other = 5,
}

/// <summary>
/// Base record for immutable structural materials stored in canonical SI units.
/// </summary>
public abstract record Material
{
    /// <summary>
    /// Gets the unique identifier of the material.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the display name of the material.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the material category.
    /// </summary>
    public MaterialCategory Category { get; }

    /// <summary>
    /// Gets the mass density in kg/m³.
    /// </summary>
    public double DensityKgPerCubicMeter { get; }

    /// <summary>
    /// Gets the optional specified yield strength (<c>Fy</c>).
    /// </summary>
    public Stress? YieldStrength { get; init; }

    /// <summary>
    /// Gets the optional specified ultimate tensile strength (<c>Fu</c>).
    /// </summary>
    public Stress? UltimateStrength { get; init; }

    /// <summary>
    /// Gets the optional specified compressive strength (<c>f'c</c>).
    /// </summary>
    public Stress? CompressiveStrength { get; init; }

    /// <summary>
    /// Initializes common material metadata and validated density.
    /// </summary>
    /// <param name="id">Unique non-empty material identifier.</param>
    /// <param name="name">Non-empty material display name.</param>
    /// <param name="category">Material category.</param>
    /// <param name="densityKgPerCubicMeter">Mass density in kg/m³ (&gt;= 0).</param>
    protected Material(string id, string name, MaterialCategory category, double densityKgPerCubicMeter)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Material ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Material name cannot be null or whitespace.", nameof(name));
        }

        GeometryGuard.EnsureNonNegative(densityKgPerCubicMeter);

        Id = id;
        Name = name;
        Category = category;
        DensityKgPerCubicMeter = densityKgPerCubicMeter;
    }

    /// <summary>
    /// Gets the effective longitudinal elastic modulus (<c>E</c>) used for 1D axial/bending stiffness.
    /// </summary>
    public abstract Stress LongitudinalElasticModulus { get; }

    /// <summary>
    /// Gets the effective shear modulus (<c>G</c>) used for 1D shear/torsional stiffness.
    /// </summary>
    public abstract Stress EffectiveShearModulus { get; }

    /// <summary>
    /// Gets the effective longitudinal thermal expansion coefficient (<c>1/K</c>).
    /// </summary>
    public abstract double LongitudinalThermalExpansion { get; }
}

/// <summary>
/// Represents a linear-elastic isotropic structural material.
/// </summary>
public sealed record IsotropicMaterial : Material
{
    /// <summary>
    /// Gets the Young's modulus (<c>E</c>).
    /// </summary>
    public Stress ElasticModulus { get; }

    /// <summary>
    /// Gets Poisson's ratio (<c>ν</c>).
    /// </summary>
    public double PoissonsRatio { get; }

    /// <summary>
    /// Gets the shear modulus (<c>G</c>).
    /// </summary>
    public Stress ShearModulus { get; }

    /// <summary>
    /// Gets the coefficient of thermal expansion (<c>α</c>, in <c>1/K</c>).
    /// </summary>
    public double ThermalExpansionCoefficient { get; }

    /// <inheritdoc />
    public override Stress LongitudinalElasticModulus => ElasticModulus;

    /// <inheritdoc />
    public override Stress EffectiveShearModulus => ShearModulus;

    /// <inheritdoc />
    public override double LongitudinalThermalExpansion => ThermalExpansionCoefficient;

    /// <summary>
    /// Initializes a new <see cref="IsotropicMaterial"/>.
    /// </summary>
    /// <param name="id">Unique non-empty material identifier.</param>
    /// <param name="name">Material display name.</param>
    /// <param name="category">Material category.</param>
    /// <param name="elasticModulus">Young's modulus (&gt; 0 Pa).</param>
    /// <param name="poissonsRatio">Poisson's ratio in <c>(-1.0, 0.5)</c>.</param>
    /// <param name="densityKgPerCubicMeter">Mass density in kg/m³ (&gt;= 0).</param>
    /// <param name="thermalExpansionCoefficient">Coefficient of thermal expansion in <c>1/K</c> (&gt;= 0).</param>
    /// <param name="shearModulus">Optional explicit shear modulus; defaults to <c>E / (2 * (1 + ν))</c>.</param>
    public IsotropicMaterial(
        string id,
        string name,
        MaterialCategory category,
        Stress elasticModulus,
        double poissonsRatio,
        double densityKgPerCubicMeter,
        double thermalExpansionCoefficient = 1.17e-5,
        Stress? shearModulus = null)
        : base(id, name, category, densityKgPerCubicMeter)
    {
        GeometryGuard.EnsurePositive(elasticModulus);
        GeometryGuard.EnsureFinite(poissonsRatio);
        if (poissonsRatio <= -1.0 || poissonsRatio >= 0.5)
        {
            throw new ArgumentOutOfRangeException(
                nameof(poissonsRatio),
                poissonsRatio,
                "Poisson's ratio for an isotropic material must lie in (-1.0, 0.5).");
        }

        GeometryGuard.EnsureNonNegative(thermalExpansionCoefficient);

        Stress computedG = shearModulus ?? Stress.FromPascals(elasticModulus.Pascals / (2.0 * (1.0 + poissonsRatio)));
        GeometryGuard.EnsurePositive(computedG, nameof(shearModulus));

        ElasticModulus = elasticModulus;
        PoissonsRatio = poissonsRatio;
        ShearModulus = computedG;
        ThermalExpansionCoefficient = thermalExpansionCoefficient;
    }
}

/// <summary>
/// Represents a linear-elastic orthotropic structural material with principal axes (X, Y, Z).
/// </summary>
public sealed record OrthotropicMaterial : Material
{
    /// <summary>Gets the elastic modulus along local axis 1 (X).</summary>
    public Stress Ex { get; }

    /// <summary>Gets the elastic modulus along local axis 2 (Y).</summary>
    public Stress Ey { get; }

    /// <summary>Gets the elastic modulus along local axis 3 (Z).</summary>
    public Stress Ez { get; }

    /// <summary>Gets the in-plane Poisson's ratio <c>ν_xy</c>.</summary>
    public double Nuxy { get; }

    /// <summary>Gets the transverse Poisson's ratio <c>ν_yz</c>.</summary>
    public double Nuyz { get; }

    /// <summary>Gets the transverse Poisson's ratio <c>ν_xz</c>.</summary>
    public double Nuxz { get; }

    /// <summary>Gets the shear modulus <c>G_xy</c>.</summary>
    public Stress Gxy { get; }

    /// <summary>Gets the shear modulus <c>G_yz</c>.</summary>
    public Stress Gyz { get; }

    /// <summary>Gets the shear modulus <c>G_xz</c>.</summary>
    public Stress Gxz { get; }

    /// <summary>Gets the thermal expansion coefficient along axis X (<c>1/K</c>).</summary>
    public double AlphaX { get; }

    /// <summary>Gets the thermal expansion coefficient along axis Y (<c>1/K</c>).</summary>
    public double AlphaY { get; }

    /// <summary>Gets the thermal expansion coefficient along axis Z (<c>1/K</c>).</summary>
    public double AlphaZ { get; }

    /// <inheritdoc />
    public override Stress LongitudinalElasticModulus => Ex;

    /// <inheritdoc />
    public override Stress EffectiveShearModulus => Gxy;

    /// <inheritdoc />
    public override double LongitudinalThermalExpansion => AlphaX;

    /// <summary>
    /// Initializes a new <see cref="OrthotropicMaterial"/>.
    /// </summary>
    public OrthotropicMaterial(
        string id,
        string name,
        MaterialCategory category,
        Stress ex,
        Stress ey,
        Stress ez,
        double nuxy,
        double nuyz,
        double nuxz,
        Stress gxy,
        Stress gyz,
        Stress gxz,
        double densityKgPerCubicMeter,
        double alphaX = 4.5e-6,
        double alphaY = 3.0e-5,
        double alphaZ = 3.0e-5)
        : base(id, name, category, densityKgPerCubicMeter)
    {
        GeometryGuard.EnsurePositive(ex);
        GeometryGuard.EnsurePositive(ey);
        GeometryGuard.EnsurePositive(ez);
        GeometryGuard.EnsurePositive(gxy);
        GeometryGuard.EnsurePositive(gyz);
        GeometryGuard.EnsurePositive(gxz);

        ValidatePoisson(nuxy, nameof(nuxy));
        ValidatePoisson(nuyz, nameof(nuyz));
        ValidatePoisson(nuxz, nameof(nuxz));

        GeometryGuard.EnsureNonNegative(alphaX);
        GeometryGuard.EnsureNonNegative(alphaY);
        GeometryGuard.EnsureNonNegative(alphaZ);

        Ex = ex;
        Ey = ey;
        Ez = ez;
        Nuxy = nuxy;
        Nuyz = nuyz;
        Nuxz = nuxz;
        Gxy = gxy;
        Gyz = gyz;
        Gxz = gxz;
        AlphaX = alphaX;
        AlphaY = alphaY;
        AlphaZ = alphaZ;
    }

    private static void ValidatePoisson(double value, string paramName)
    {
        GeometryGuard.EnsureFinite(value, paramName);
        if (value <= -1.0 || value >= 0.99)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Orthotropic Poisson's ratio must lie in (-1.0, 0.99).");
        }
    }
}
