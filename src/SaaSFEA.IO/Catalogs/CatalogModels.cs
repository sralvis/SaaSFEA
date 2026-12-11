using System.Text.Json.Serialization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Catalogs;

/// <summary>
/// Represents a structural cross-section entry stored in canonical SI units within an embedded catalog.
/// </summary>
public sealed record CatalogShapeEntry
{
    /// <summary>Gets the canonical designation of the shape (e.g., <c>W14X90</c>, <c>IPE200</c>).</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Gets the source catalog identifier (e.g., <c>AISC_16</c>, <c>CISC</c>, <c>EN</c>, <c>NDS_SAWN</c>, <c>NDS_GLULAM</c>).</summary>
    [JsonPropertyName("catalog")]
    public required string Catalog { get; init; }

    /// <summary>Gets the cross-section shape family.</summary>
    [JsonPropertyName("shapeType")]
    public required CrossSectionShapeType ShapeType { get; init; }

    /// <summary>Gets optional alternative designations or software-specific aliases.</summary>
    [JsonPropertyName("aliases")]
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>Gets the cross-sectional area (<c>A</c>) in <c>m^2</c>.</summary>
    [JsonPropertyName("areaM2")]
    public double AreaM2 { get; init; }

    /// <summary>Gets the minor-axis second moment of area (<c>Iy</c>) in <c>m^4</c>.</summary>
    [JsonPropertyName("inertiaYM4")]
    public double InertiaYM4 { get; init; }

    /// <summary>Gets the major-axis second moment of area (<c>Iz</c>) in <c>m^4</c>.</summary>
    [JsonPropertyName("inertiaZM4")]
    public double InertiaZM4 { get; init; }

    /// <summary>Gets the Saint-Venant torsional constant (<c>J</c>) in <c>m^4</c>.</summary>
    [JsonPropertyName("torsionalConstantM4")]
    public double TorsionalConstantM4 { get; init; }

    /// <summary>Gets the effective shear area along local Y (<c>Avy</c>) in <c>m^2</c>.</summary>
    [JsonPropertyName("shearAreaYM2")]
    public double ShearAreaYM2 { get; init; }

    /// <summary>Gets the effective shear area along local Z (<c>Avz</c>) in <c>m^2</c>.</summary>
    [JsonPropertyName("shearAreaZM2")]
    public double ShearAreaZM2 { get; init; }

    /// <summary>Gets the minor-axis elastic section modulus (<c>Sy</c>) in <c>m^3</c>.</summary>
    [JsonPropertyName("sectionModulusYM3")]
    public double SectionModulusYM3 { get; init; }

    /// <summary>Gets the major-axis elastic section modulus (<c>Sz</c>) in <c>m^3</c>.</summary>
    [JsonPropertyName("sectionModulusZM3")]
    public double SectionModulusZM3 { get; init; }

    /// <summary>Gets the minor-axis plastic section modulus (<c>Zy</c>) in <c>m^3</c>.</summary>
    [JsonPropertyName("plasticModulusYM3")]
    public double PlasticModulusYM3 { get; init; }

    /// <summary>Gets the major-axis plastic section modulus (<c>Zz</c>) in <c>m^3</c>.</summary>
    [JsonPropertyName("plasticModulusZM3")]
    public double PlasticModulusZM3 { get; init; }

    /// <summary>Gets the warping constant (<c>Cw</c>) in <c>m^6</c>.</summary>
    [JsonPropertyName("warpingConstantM6")]
    public double WarpingConstantM6 { get; init; }

    /// <summary>Gets the optional outer/flange width in meters.</summary>
    [JsonPropertyName("widthM")]
    public double? WidthM { get; init; }

    /// <summary>Gets the optional overall depth in meters.</summary>
    [JsonPropertyName("depthM")]
    public double? DepthM { get; init; }

    /// <summary>Gets the optional wall or leg thickness in meters.</summary>
    [JsonPropertyName("wallThicknessM")]
    public double? WallThicknessM { get; init; }

    /// <summary>Gets the optional flange thickness in meters.</summary>
    [JsonPropertyName("flangeThicknessM")]
    public double? FlangeThicknessM { get; init; }

    /// <summary>Gets the optional web thickness in meters.</summary>
    [JsonPropertyName("webThicknessM")]
    public double? WebThicknessM { get; init; }

    /// <summary>
    /// Converts this catalog entry into an immutable <see cref="CrossSection"/> instance.
    /// </summary>
    /// <param name="id">Optional section ID; defaults to <see cref="Name"/>.</param>
    public CrossSection ToCrossSection(string? id = null)
    {
        string sectionId = string.IsNullOrWhiteSpace(id) ? Name : id;
        CrossSectionDimensions? dims = (WidthM.HasValue || DepthM.HasValue || WallThicknessM.HasValue || FlangeThicknessM.HasValue || WebThicknessM.HasValue)
            ? new CrossSectionDimensions(
                Width: WidthM.HasValue ? Length.FromMeters(WidthM.Value) : null,
                Depth: DepthM.HasValue ? Length.FromMeters(DepthM.Value) : null,
                WallThickness: WallThicknessM.HasValue ? Length.FromMeters(WallThicknessM.Value) : null,
                FlangeThickness: FlangeThicknessM.HasValue ? Length.FromMeters(FlangeThicknessM.Value) : null,
                WebThickness: WebThicknessM.HasValue ? Length.FromMeters(WebThicknessM.Value) : null)
            : null;

        return new CrossSection(
            id: sectionId,
            name: Name,
            shapeType: ShapeType,
            area: Area.FromSquareMeters(AreaM2),
            inertiaY: Inertia.FromMetersToFourth(InertiaYM4),
            inertiaZ: Inertia.FromMetersToFourth(InertiaZM4),
            torsionalConstant: Inertia.FromMetersToFourth(TorsionalConstantM4),
            shearAreaY: Area.FromSquareMeters(ShearAreaYM2),
            shearAreaZ: Area.FromSquareMeters(ShearAreaZM2),
            sectionModulusY: SectionModulus.FromCubicMeters(SectionModulusYM3),
            sectionModulusZ: SectionModulus.FromCubicMeters(SectionModulusZM3),
            plasticModulusY: SectionModulus.FromCubicMeters(PlasticModulusYM3),
            plasticModulusZ: SectionModulus.FromCubicMeters(PlasticModulusZM3),
            warpingConstantM6: WarpingConstantM6)
        {
            Dimensions = dims,
        };
    }
}

/// <summary>
/// Represents an engineering material entry stored in canonical SI units within an embedded catalog.
/// </summary>
public sealed record CatalogMaterialEntry
{
    /// <summary>Gets the unique catalog identifier (e.g., <c>MAT-A992</c>).</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>Gets the display name (e.g., <c>ASTM A992</c>).</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Gets the governing material standard (e.g., <c>ASTM</c>, <c>ACI</c>, <c>NDS</c>, <c>AA</c>).</summary>
    [JsonPropertyName("standard")]
    public required string Standard { get; init; }

    /// <summary>Gets the engineering material category.</summary>
    [JsonPropertyName("category")]
    public required MaterialCategory Category { get; init; }

    /// <summary>Gets a value indicating whether the material is orthotropic.</summary>
    [JsonPropertyName("isOrthotropic")]
    public bool IsOrthotropic { get; init; }

    /// <summary>Gets the longitudinal elastic modulus (<c>E</c> or <c>Ex</c>) in Pascals.</summary>
    [JsonPropertyName("elasticModulusPa")]
    public double ElasticModulusPa { get; init; }

    /// <summary>Gets Poisson's ratio (<c>nu</c> or <c>nuxy</c>).</summary>
    [JsonPropertyName("poissonsRatio")]
    public double PoissonsRatio { get; init; }

    /// <summary>Gets the shear modulus (<c>G</c> or <c>Gxy</c>) in Pascals.</summary>
    [JsonPropertyName("shearModulusPa")]
    public double ShearModulusPa { get; init; }

    /// <summary>Gets the mass density in <c>kg/m^3</c>.</summary>
    [JsonPropertyName("densityKgPerM3")]
    public double DensityKgPerM3 { get; init; }

    /// <summary>Gets the longitudinal coefficient of thermal expansion in <c>1/K</c>.</summary>
    [JsonPropertyName("thermalExpansionPerK")]
    public double ThermalExpansionPerK { get; init; }

    /// <summary>Gets the optional specified yield strength (<c>Fy</c>) in Pascals.</summary>
    [JsonPropertyName("yieldStrengthPa")]
    public double? YieldStrengthPa { get; init; }

    /// <summary>Gets the optional specified ultimate tensile strength (<c>Fu</c>) in Pascals.</summary>
    [JsonPropertyName("ultimateStrengthPa")]
    public double? UltimateStrengthPa { get; init; }

    /// <summary>Gets the optional specified compressive strength (<c>f'c</c>) in Pascals.</summary>
    [JsonPropertyName("compressiveStrengthPa")]
    public double? CompressiveStrengthPa { get; init; }

    /// <summary>Gets the optional transverse elastic modulus (<c>Ey</c>) in Pascals for orthotropic materials.</summary>
    [JsonPropertyName("eyPa")]
    public double? EyPa { get; init; }

    /// <summary>Gets the optional transverse elastic modulus (<c>Ez</c>) in Pascals for orthotropic materials.</summary>
    [JsonPropertyName("ezPa")]
    public double? EzPa { get; init; }

    /// <summary>Gets the optional transverse Poisson's ratio (<c>nuyz</c>).</summary>
    [JsonPropertyName("nuyz")]
    public double? Nuyz { get; init; }

    /// <summary>Gets the optional transverse Poisson's ratio (<c>nuxz</c>).</summary>
    [JsonPropertyName("nuxz")]
    public double? Nuxz { get; init; }

    /// <summary>Gets the optional transverse shear modulus (<c>Gyz</c>) in Pascals.</summary>
    [JsonPropertyName("gyzPa")]
    public double? GyzPa { get; init; }

    /// <summary>Gets the optional transverse shear modulus (<c>Gxz</c>) in Pascals.</summary>
    [JsonPropertyName("gxzPa")]
    public double? GxzPa { get; init; }

    /// <summary>Gets the optional thermal expansion coefficient along local Y in <c>1/K</c>.</summary>
    [JsonPropertyName("alphaY")]
    public double? AlphaY { get; init; }

    /// <summary>Gets the optional thermal expansion coefficient along local Z in <c>1/K</c>.</summary>
    [JsonPropertyName("alphaZ")]
    public double? AlphaZ { get; init; }

    /// <summary>Gets optional alternative names or software aliases.</summary>
    [JsonPropertyName("aliases")]
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>
    /// Converts this catalog entry into an immutable <see cref="Material"/> instance.
    /// </summary>
    /// <param name="id">Optional material ID; defaults to <see cref="Id"/>.</param>
    public Material ToMaterial(string? id = null)
    {
        string materialId = string.IsNullOrWhiteSpace(id) ? Id : id;
        Stress? fy = YieldStrengthPa.HasValue ? Stress.FromPascals(YieldStrengthPa.Value) : null;
        Stress? fu = UltimateStrengthPa.HasValue ? Stress.FromPascals(UltimateStrengthPa.Value) : null;
        Stress? fc = CompressiveStrengthPa.HasValue ? Stress.FromPascals(CompressiveStrengthPa.Value) : null;

        if (IsOrthotropic)
        {
            return new OrthotropicMaterial(
                id: materialId,
                name: Name,
                category: Category,
                ex: Stress.FromPascals(ElasticModulusPa),
                ey: Stress.FromPascals(EyPa ?? ElasticModulusPa),
                ez: Stress.FromPascals(EzPa ?? ElasticModulusPa),
                nuxy: PoissonsRatio,
                nuyz: Nuyz ?? PoissonsRatio,
                nuxz: Nuxz ?? PoissonsRatio,
                gxy: Stress.FromPascals(ShearModulusPa),
                gyz: Stress.FromPascals(GyzPa ?? ShearModulusPa),
                gxz: Stress.FromPascals(GxzPa ?? ShearModulusPa),
                densityKgPerCubicMeter: DensityKgPerM3,
                alphaX: ThermalExpansionPerK,
                alphaY: AlphaY ?? ThermalExpansionPerK,
                alphaZ: AlphaZ ?? ThermalExpansionPerK)
            {
                YieldStrength = fy,
                UltimateStrength = fu,
                CompressiveStrength = fc,
            };
        }

        return new IsotropicMaterial(
            id: materialId,
            name: Name,
            category: Category,
            elasticModulus: Stress.FromPascals(ElasticModulusPa),
            poissonsRatio: PoissonsRatio,
            densityKgPerCubicMeter: DensityKgPerM3,
            thermalExpansionCoefficient: ThermalExpansionPerK,
            shearModulus: Stress.FromPascals(ShearModulusPa))
        {
            YieldStrength = fy,
            UltimateStrength = fu,
            CompressiveStrength = fc,
        };
    }
}

/// <summary>
/// Represents the result of a fuzzy shape lookup with similarity score in <c>[0, 1]</c>.
/// </summary>
/// <param name="Shape">The matched catalog shape entry.</param>
/// <param name="Similarity">Normalized similarity score (<c>1.0</c> indicates an exact or normalized alias match).</param>
public sealed record ShapeMatchResult(CatalogShapeEntry Shape, double Similarity);
