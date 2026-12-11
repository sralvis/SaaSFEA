using SaaSFEA.Core.Model;
using SaaSFEA.IO.Catalogs;

namespace SaaSFEA.IO.Tests;

public class ShapeCatalogServiceTests
{
    private readonly ShapeCatalogService _service = ShapeCatalogService.Default;

    [Fact]
    public void Catalogs_LoadAllEmbeddedShapeFamiliesAndMaterials()
    {
        Assert.NotEmpty(_service.Shapes);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.IShape);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.Tube);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.Channel);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.Angle);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.Tee);
        Assert.Contains(_service.Shapes, s => s.Catalog == "AISC_16" && s.ShapeType == CrossSectionShapeType.Pipe);
        Assert.Contains(_service.Shapes, s => s.Catalog == "CISC");
        Assert.Contains(_service.Shapes, s => s.Catalog == "EN");
        Assert.Contains(_service.Shapes, s => s.Catalog == "NDS_SAWN");
        Assert.Contains(_service.Shapes, s => s.Catalog == "NDS_GLULAM");

        Assert.True(_service.Materials.Count >= 11);
    }

    [Fact]
    public void AllCatalogShapes_ConvertToValidCoreCrossSections()
    {
        foreach (CatalogShapeEntry entry in _service.Shapes)
        {
            CrossSection section = entry.ToCrossSection();
            Assert.Equal(entry.Name, section.Name);
            Assert.Equal(entry.ShapeType, section.ShapeType);
            Assert.True(section.Area.SquareMeters > 0.0, $"Area must be positive for {entry.Name}");
            Assert.True(section.InertiaY.MetersToFourth > 0.0, $"Iy must be positive for {entry.Name}");
            Assert.True(section.InertiaZ.MetersToFourth > 0.0, $"Iz must be positive for {entry.Name}");
            Assert.NotNull(section.Dimensions);
        }
    }

    [Fact]
    public void AllCatalogMaterials_ConvertToValidCoreMaterials()
    {
        foreach (CatalogMaterialEntry entry in _service.Materials)
        {
            Material mat = entry.ToMaterial();
            Assert.Equal(entry.Id, mat.Id);
            Assert.Equal(entry.Name, mat.Name);
            Assert.Equal(entry.Category, mat.Category);
            Assert.True(mat.LongitudinalElasticModulus.Pascals > 0.0);
            Assert.True(mat.EffectiveShearModulus.Pascals > 0.0);
        }
    }

    [Theory]
    [InlineData("W14X90", "W14X90")]
    [InlineData("w14x90", "W14X90")]
    [InlineData("W12x26", "W12X26")]
    [InlineData("HSS6X6X1/4", "HSS6X6X1/4")]
    [InlineData("C10X15.3", "C10X15.3")]
    [InlineData("L4X4X1/4", "L4X4X1/4")]
    [InlineData("WT7X15", "WT7X15")]
    [InlineData("PIPE4STD", "PIPE4STD")]
    [InlineData("W200X46", "W200X46")]
    [InlineData("IPE200", "IPE200")]
    [InlineData("HEA200", "HEA200")]
    [InlineData("HEB200", "HEB200")]
    [InlineData("UPN200", "UPN200")]
    [InlineData("2X6", "2X6")]
    [InlineData("GLULAM-5.125X18", "GLULAM-5.125X18")]
    public void TryGetShape_CaseInsensitiveCanonical_ReturnsExpectedShape(string query, string expectedName)
    {
        Assert.True(_service.TryGetShape(query, out CatalogShapeEntry? entry));
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry.Name);
    }

    [Theory]
    [InlineData("TABLE ST W14X90", "W14X90")]
    [InlineData("table st w12x26", "W12X26")]
    [InlineData("ST W10X49", "W10X49")]
    [InlineData("TABLE ST HSST6X6X0.250", "HSS6X6X1/4")]
    [InlineData("TABLE ST L40404", "L4X4X1/4")]
    [InlineData("TABLE ST L60406", "L6X4X3/8")]
    [InlineData("TABLE ST L25254", "L2-1/2X2-1/2X1/4")]
    [InlineData("TABLE ST PIP40S", "PIPE4STD")]
    [InlineData("PIPESTD4", "PIPE4STD")]
    public void TryGetShape_StaadTableStLabels_ResolveCorrectly(string staadLabel, string expectedName)
    {
        Assert.True(_service.TryGetShape(staadLabel, out CatalogShapeEntry? entry));
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry.Name);
    }

    [Theory]
    [InlineData("W14x90", "W14X90")]
    [InlineData("HSS6x6x4", "HSS6X6X1/4")]
    [InlineData("HSS8x4x6", "HSS8X4X3/8")]
    [InlineData("L4x4x4", "L4X4X1/4")]
    [InlineData("L6x4x6", "L6X4X3/8")]
    [InlineData("Pipe4STD", "PIPE4STD")]
    [InlineData("Pipe4XS", "PIPE4XS")]
    [InlineData("DF_2x4", "2X4")]
    public void TryGetShape_RisaLabels_ResolveCorrectly(string risaLabel, string expectedName)
    {
        Assert.True(_service.TryGetShape(risaLabel, out CatalogShapeEntry? entry));
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry.Name);
    }

    [Theory]
    [InlineData("HSS6X6X.25", "HSS6X6X1/4")]
    [InlineData("HSS6X6X0.25", "HSS6X6X1/4")]
    [InlineData("IPE 200", "IPE200")]
    [InlineData("HE200A", "HEA200")]
    [InlineData("HE200B", "HEB200")]
    [InlineData("P4STD", "PIPE4STD")]
    [InlineData("PIPE 4 STD", "PIPE4STD")]
    [InlineData("W 14 x 90", "W14X90")]
    public void TryGetShape_Sap2000AndFormattedNames_ResolveCorrectly(string sapName, string expectedName)
    {
        Assert.True(_service.TryGetShape(sapName, out CatalogShapeEntry? entry));
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry.Name);
    }

    [Fact]
    public void TryFindShapeFuzzy_NearMatchAndUnrelatedQuery_BehaveCorrectly()
    {
        Assert.True(_service.TryFindShapeFuzzy("W14X91", out ShapeMatchResult? nearMatch));
        Assert.NotNull(nearMatch);
        Assert.Equal("W14X90", nearMatch.Shape.Name);
        Assert.InRange(nearMatch.Similarity, 0.7, 1.0);

        Assert.False(_service.TryFindShapeFuzzy("COMPLETELY_UNRELATED_XYZ_999", out ShapeMatchResult? noMatch));
        Assert.Null(noMatch);
    }

    [Fact]
    public void SearchShapes_WithCatalogAndTypeFilters_ReturnsFilteredResults()
    {
        IReadOnlyList<ShapeMatchResult> enBeams = _service.SearchShapes(
            "IPE",
            maxResults: 10,
            catalogFilter: "EN",
            shapeTypeFilter: CrossSectionShapeType.IShape);

        Assert.NotEmpty(enBeams);
        Assert.All(enBeams, r =>
        {
            Assert.Equal("EN", r.Shape.Catalog);
            Assert.Equal(CrossSectionShapeType.IShape, r.Shape.ShapeType);
        });
    }

    [Theory]
    [InlineData("ASTM A992", MaterialCategory.Steel, false)]
    [InlineData("A36", MaterialCategory.Steel, false)]
    [InlineData("A500", MaterialCategory.Steel, false)]
    [InlineData("ACI 4 ksi Concrete", MaterialCategory.Concrete, false)]
    [InlineData("5000psi", MaterialCategory.Concrete, false)]
    [InlineData("Douglas Fir-Larch", MaterialCategory.Wood, true)]
    [InlineData("Southern Pine", MaterialCategory.Wood, true)]
    [InlineData("6061-T6 Aluminum", MaterialCategory.Aluminum, false)]
    public void TryCreateMaterial_StandardMaterials_ResolveWithExpectedProperties(
        string query,
        MaterialCategory expectedCategory,
        bool expectOrthotropic)
    {
        Assert.True(_service.TryCreateMaterial(query, out Material? material));
        Assert.NotNull(material);
        Assert.Equal(expectedCategory, material.Category);
        Assert.Equal(expectOrthotropic, material is OrthotropicMaterial);
    }
}
