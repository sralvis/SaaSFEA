using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Tests;

public class Sap2000ParserAndExporterTests
{
    private static string LoadTestData(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
        Assert.True(File.Exists(path), $"Test data file not found: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Import_GoldenS2kPortalFrame_MapsAllTablesAndSolvesAccurately()
    {
        string s2k = LoadTestData("portal_frame_ex1001.s2k");
        Sap2000ImportResult result = Sap2000Serializer.Import(s2k);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.False(report.HasWarnings, string.Join("; ", report.Warnings.Select(w => $"L{w.LineNumber}:{w.Code}:{w.Message}")));
        Assert.Equal("SAP2000 (.s2k/$2k)", report.SourceFormat);
        Assert.Equal("Kip, in, F", report.DetectedUnits);
        Assert.Equal(UnitPreset.KipIn, report.MappedUnitPreset);
        Assert.Equal("2D Steel Portal Frame Golden Benchmark", model.Metadata.Title);

        Assert.Equal(4, report.EntityCounts.Nodes);
        Assert.Equal(1, report.EntityCounts.Materials);
        Assert.Equal(2, report.EntityCounts.CrossSections);
        Assert.Equal(3, report.EntityCounts.Members);
        Assert.Equal(2, report.EntityCounts.Supports);
        Assert.Equal(3, report.EntityCounts.LoadCases);
        Assert.Equal(1, report.EntityCounts.NodalLoads);
        Assert.Equal(1, report.EntityCounts.MemberPointLoads);
        Assert.Equal(2, report.EntityCounts.MemberDistributedLoads);
        Assert.Equal(2, report.EntityCounts.LoadCombinations);
        Assert.Equal(0, report.EntityCounts.AreaElementsSkipped);
        Assert.Equal(21, report.EntityCounts.TotalMappedEntities);

        // Verify Z-up -> Y-up coordinate mapping (20 ft x 12 ft portal frame in X-Y plane)
        Assert.Equal(0.0, model.Nodes["1"].X.ToInches(), 10);
        Assert.Equal(0.0, model.Nodes["1"].Y.ToInches(), 10);
        Assert.Equal(144.0, model.Nodes["2"].Y.ToInches(), 10);
        Assert.Equal(240.0, model.Nodes["3"].X.ToInches(), 10);
        Assert.Equal(144.0, model.Nodes["3"].Y.ToInches(), 10);
        Assert.Equal(0.0, model.Nodes["3"].Z.ToInches(), 10);

        // Material checks (29,000 ksi, Fy=50 ksi, Fu=65 ksi, ~7850 kg/m^3, alpha=1.17e-5 /K)
        var steel = Assert.IsType<IsotropicMaterial>(model.Materials["A992Fy50"]);
        Assert.Equal(29_000.0, steel.ElasticModulus.ToKsi(), 6);
        Assert.Equal(0.3, steel.PoissonsRatio, 9);
        Assert.Equal(50.0, steel.YieldStrength!.Value.ToKsi(), 6);
        Assert.Equal(65.0, steel.UltimateStrength!.Value.ToKsi(), 6);
        Assert.InRange(steel.DensityKgPerCubicMeter, 7840.0, 7860.0);
        Assert.Equal(1.17e-5, steel.ThermalExpansionCoefficient, 10);

        // Section checks (I33 -> Iz, I22 -> Iy, AS2 -> Avy, AS3 -> Avz)
        CrossSection w14 = model.CrossSections["W14X90"];
        Assert.Equal(CrossSectionShapeType.IShape, w14.ShapeType);
        Assert.Equal(26.5, w14.Area.ToSquareInches(), 9);
        Assert.Equal(999.0, w14.InertiaZ.ToInchesToFourth(), 9);
        Assert.Equal(362.0, w14.InertiaY.ToInchesToFourth(), 9);
        Assert.Equal(4.06, w14.TorsionalConstant.ToInchesToFourth(), 9);
        Assert.Equal(6.17, w14.ShearAreaY.ToSquareInches(), 9);
        Assert.Equal(17.2, w14.ShearAreaZ.ToSquareInches(), 9);
        Assert.Equal(14.02, w14.Dimensions!.Depth!.Value.ToInches(), 9);
        Assert.Equal(14.52, w14.Dimensions!.Width!.Value.ToInches(), 9);

        // Frame releases check (M3J -> EndReleases.ReleaseMz)
        FrameMember beam = model.Members["BEAM"];
        Assert.False(beam.StartReleases.HasAnyRelease);
        Assert.True(beam.EndReleases.ReleaseMz);
        Assert.False(beam.EndReleases.ReleaseMy);
        Assert.Equal("A992Fy50", model.Members["COL_L"].MaterialId);

        // Loads check (Dir=Gravity acts downward along -GlobalY)
        MemberDistributedLoad dlDead = model.MemberDistributedLoads.Values.Single(l => l.LoadCaseId == "DEAD");
        Assert.Equal(LoadDirection.GlobalY, dlDead.Direction);
        Assert.Equal(-0.1, dlDead.StartIntensity.To(DistributedLoadUnit.KipPerInch), 9);

        MemberDistributedLoad dlLive = model.MemberDistributedLoads.Values.Single(l => l.LoadCaseId == "LIVE");
        Assert.Equal(0.25, dlLive.StartRelativePosition, 9);
        Assert.Equal(0.75, dlLive.EndRelativePosition, 9);
        Assert.Equal(-0.15, dlLive.StartIntensity.To(DistributedLoadUnit.KipPerInch), 9);
        Assert.Equal(-0.30, dlLive.EndIntensity.To(DistributedLoadUnit.KipPerInch), 9);

        MemberPointLoad ptLive = model.MemberPointLoads.Values.Single();
        Assert.Equal(LoadDirection.GlobalY, ptLive.Direction);
        Assert.Equal(-20.0, ptLive.ForceMagnitude.ToKips(), 9);
        Assert.Equal(0.5, ptLive.RelativePosition, 9);

        // Model validates & solves cleanly with exact equilibrium and zero hinge moment at J-end
        Assert.True(model.Validate().IsValid);
        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(analysis.IsSuccess);

        LoadCaseResult liveRes = analysis.LoadCaseResults["LIVE"];
        Assert.Equal(0.0, liveRes.MemberResults["BEAM"].EndForces.MzJ.ToKipInches(), 5);
        double totalLiveVerticalApplied = (0.5 * (0.15 + 0.30) * 120.0) + 20.0; // 27 + 20 = 47 kips downward
        double totalLiveVerticalReaction = liveRes.Reactions["1"].Fy.ToKips() + liveRes.Reactions["4"].Fy.ToKips();
        Assert.Equal(totalLiveVerticalApplied, totalLiveVerticalReaction, 4);

        LoadCaseResult windRes = analysis.LoadCaseResults["WIND"];
        Assert.Equal(-10.0, windRes.Reactions["1"].Fx.ToKips() + windRes.Reactions["4"].Fx.ToKips(), 5);
        Assert.True(analysis.LoadCombinationResults.ContainsKey("COMB1_LRFD"));
        Assert.True(analysis.LoadCombinationResults.ContainsKey("COMB2_LRFD"));
    }

    [Fact]
    public void Import_Golden2kCylindricalAndArea_HandlesCylindricalCoordsCatalogAndLineWarnings()
    {
        string dollar2k = LoadTestData("cylindrical_tank_frame.$2k");
        Sap2000ImportResult result = Sap2000Serializer.Import(dollar2k);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.Equal("KN, m, C", report.DetectedUnits);
        Assert.Equal(UnitPreset.KnM, report.MappedUnitPreset);
        Assert.Equal(8, report.EntityCounts.Nodes);
        Assert.Equal(2, report.EntityCounts.Materials);
        Assert.Equal(1, report.EntityCounts.CrossSections);
        Assert.Equal(8, report.EntityCounts.Members);
        Assert.Equal(4, report.EntityCounts.Supports);
        Assert.Equal(2, report.EntityCounts.AreaElementsSkipped);
        Assert.Single(report.UnrecognizedTables, "CUSTOM DESIGN SETTINGS");

        // Cylindrical coords: (R=5, Theta=90 deg, Z=4) -> X_sap=0, Y_sap=5, Z_sap=4 -> SaaSFEA (0, 4, -5)
        StructuralNode t2 = model.Nodes["T2"];
        Assert.Equal(0.0, t2.X.Meters, 9);
        Assert.Equal(4.0, t2.Y.Meters, 9);
        Assert.Equal(-5.0, t2.Z.Meters, 9);

        // Orthotropic material imported accurately
        var wood = Assert.IsType<OrthotropicMaterial>(model.Materials["TIMBER_ORTHO"]);
        Assert.Equal(MaterialCategory.Wood, wood.Category);
        Assert.Equal(12.0, wood.Ex.To(StressUnit.Gigapascal), 9);
        Assert.Equal(1.0, wood.Ey.To(StressUnit.Gigapascal), 9);
        Assert.Equal(0.8, wood.Ez.To(StressUnit.Gigapascal), 9);
        Assert.Equal(550.0, wood.DensityKgPerCubicMeter, 9);

        // Catalog fallback resolved IPE200
        CrossSection ipe200 = model.CrossSections["IPE200"];
        Assert.Equal(CrossSectionShapeType.IShape, ipe200.ShapeType);
        Assert.True(ipe200.Area.SquareMeters > 0.0);

        // Local axis roll angle 45 deg preserved
        Assert.Equal(45.0, model.Members["C1"].RollAngle.ToDegrees(), 9);

        // AbsDist loads on chord of length 5*sqrt(2) = 7.071067811865475 m
        double chordLen = 5.0 * Math.Sqrt(2.0);
        MemberDistributedLoad dist = model.MemberDistributedLoads.Values.Single();
        Assert.Equal(LoadDirection.LocalY, dist.Direction);
        Assert.Equal(1.0 / chordLen, dist.StartRelativePosition, 6);
        Assert.Equal(6.0 / chordLen, dist.EndRelativePosition, 6);
        Assert.Equal(-12.0, dist.StartIntensity.ToKilonewtonsPerMeter(), 9);

        MemberPointLoad pt = model.MemberPointLoads.Values.Single();
        Assert.Equal(0.5, pt.RelativePosition, 6);
        Assert.Equal(-25.0, pt.ForceMagnitude.ToKilonewtons(), 9);

        // Verify line-level warnings for CONNECTIVITY - AREA, distributed moment, and unrecognized table
        List<ImportWarning> areaWarnings = report.Warnings.Where(w => w.Code == "SAP_UNSUPPORTED_AREA_ELEMENT").ToList();
        Assert.Equal(2, areaWarnings.Count);
        Assert.All(areaWarnings, w =>
        {
            Assert.True(w.LineNumber > 0);
            Assert.Equal("CONNECTIVITY - AREA", w.TableName);
        });
        Assert.NotEqual(areaWarnings[0].LineNumber, areaWarnings[1].LineNumber);
        Assert.Contains(report.Warnings, w => w.Code == "SAP_UNSUPPORTED_DISTRIBUTED_MOMENT" && w.LineNumber > 0);
        Assert.Contains(report.Warnings, w => w.Code == "SAP_UNSUPPORTED_TABLE" && w.LineNumber > 0);

        // Imported 3D model solves cleanly
        Assert.True(model.Validate().IsValid);
        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        Assert.True(solve.IsSuccess);
    }

    [Theory]
    [InlineData(UnitPreset.KipFt)]
    [InlineData(UnitPreset.KipIn)]
    [InlineData(UnitPreset.KnM)]
    [InlineData(UnitPreset.NMm)]
    [InlineData(UnitPreset.LbFt)]
    [InlineData(UnitPreset.Si)]
    public void ExportThenImport_RoundTripAcrossAllUnitPresets_PreservesModelAndSolverResults(UnitPreset preset)
    {
        StructuralModel original = BuildComplex3DModel(preset);

        string exported = Sap2000Serializer.Export(original);
        Sap2000ImportResult reimported = Sap2000Serializer.Import(exported);

        Assert.False(
            reimported.Report.HasWarnings,
            string.Join("; ", reimported.Report.Warnings.Select(w => $"L{w.LineNumber}:{w.Code}:{w.Message}")));

        StructuralModel actual = reimported.Model;
        Assert.Equal(original.Metadata.Title, actual.Metadata.Title);
        Assert.Equal(original.Nodes.Count, actual.Nodes.Count);
        Assert.Equal(original.Materials.Count, actual.Materials.Count);
        Assert.Equal(original.CrossSections.Count, actual.CrossSections.Count);
        Assert.Equal(original.Members.Count, actual.Members.Count);
        Assert.Equal(original.Supports.Count, actual.Supports.Count);
        Assert.Equal(original.LoadCases.Count, actual.LoadCases.Count);
        Assert.Equal(original.NodalLoads.Count, actual.NodalLoads.Count);
        Assert.Equal(original.MemberPointLoads.Count, actual.MemberPointLoads.Count);
        Assert.Equal(original.MemberDistributedLoads.Count, actual.MemberDistributedLoads.Count);
        Assert.Equal(original.LoadCombinations.Count, actual.LoadCombinations.Count);

        foreach ((string nodeId, StructuralNode expectedNode) in original.Nodes)
        {
            StructuralNode actualNode = actual.Nodes[nodeId];
            Assert.Equal(expectedNode.X.Meters, actualNode.X.Meters, 9);
            Assert.Equal(expectedNode.Y.Meters, actualNode.Y.Meters, 9);
            Assert.Equal(expectedNode.Z.Meters, actualNode.Z.Meters, 9);
        }

        foreach ((string matId, Material expectedMat) in original.Materials)
        {
            Material actualMat = actual.Materials[matId];
            Assert.Equal(expectedMat.Category, actualMat.Category);
            Assert.Equal(expectedMat.DensityKgPerCubicMeter, actualMat.DensityKgPerCubicMeter, 6);
            Assert.Equal(expectedMat.LongitudinalElasticModulus.Pascals, actualMat.LongitudinalElasticModulus.Pascals, 3);
            Assert.Equal(expectedMat.EffectiveShearModulus.Pascals, actualMat.EffectiveShearModulus.Pascals, 3);
            Assert.Equal(expectedMat.LongitudinalThermalExpansion, actualMat.LongitudinalThermalExpansion, 10);
            if (expectedMat.YieldStrength.HasValue)
            {
                Assert.Equal(expectedMat.YieldStrength.Value.Pascals, actualMat.YieldStrength!.Value.Pascals, 3);
            }

            if (expectedMat.CompressiveStrength.HasValue)
            {
                Assert.Equal(expectedMat.CompressiveStrength.Value.Pascals, actualMat.CompressiveStrength!.Value.Pascals, 3);
            }
        }

        foreach ((string secId, CrossSection expectedSec) in original.CrossSections)
        {
            CrossSection actualSec = actual.CrossSections[secId];
            Assert.Equal(expectedSec.ShapeType, actualSec.ShapeType);
            Assert.Equal(expectedSec.Area.SquareMeters, actualSec.Area.SquareMeters, 9);
            Assert.Equal(expectedSec.InertiaY.MetersToFourth, actualSec.InertiaY.MetersToFourth, 9);
            Assert.Equal(expectedSec.InertiaZ.MetersToFourth, actualSec.InertiaZ.MetersToFourth, 9);
            Assert.Equal(expectedSec.TorsionalConstant.MetersToFourth, actualSec.TorsionalConstant.MetersToFourth, 9);
            Assert.Equal(expectedSec.ShearAreaY.SquareMeters, actualSec.ShearAreaY.SquareMeters, 9);
            Assert.Equal(expectedSec.ShearAreaZ.SquareMeters, actualSec.ShearAreaZ.SquareMeters, 9);
            Assert.Equal(expectedSec.SectionModulusY.CubicMeters, actualSec.SectionModulusY.CubicMeters, 9);
            Assert.Equal(expectedSec.SectionModulusZ.CubicMeters, actualSec.SectionModulusZ.CubicMeters, 9);
        }

        foreach ((string memId, FrameMember expectedMem) in original.Members)
        {
            FrameMember actualMem = actual.Members[memId];
            Assert.Equal(expectedMem.StartNodeId, actualMem.StartNodeId);
            Assert.Equal(expectedMem.EndNodeId, actualMem.EndNodeId);
            Assert.Equal(expectedMem.MaterialId, actualMem.MaterialId);
            Assert.Equal(expectedMem.CrossSectionId, actualMem.CrossSectionId);
            Assert.Equal(expectedMem.RollAngle.Radians, actualMem.RollAngle.Radians, 9);
            Assert.Equal(expectedMem.StartReleases, actualMem.StartReleases);
            Assert.Equal(expectedMem.EndReleases, actualMem.EndReleases);
        }

        // Solver equivalence check
        LinearStaticAnalysisResult solOriginal = LinearStaticSolver.Solve(
            original, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        LinearStaticAnalysisResult solRoundTrip = LinearStaticSolver.Solve(
            actual, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });

        Assert.True(solOriginal.IsSuccess, string.Join("; ", solOriginal.ValidationResult.Errors.Select(e => e.Message).Concat(solOriginal.FactorizationDiagnostics.Select(d => d.Message))));
        Assert.True(solRoundTrip.IsSuccess, string.Join("; ", solRoundTrip.ValidationResult.Errors.Select(e => e.Message).Concat(solRoundTrip.FactorizationDiagnostics.Select(d => d.Message))));

        foreach (string caseId in original.LoadCases.Keys)
        {
            LoadCaseResult origCase = solOriginal.LoadCaseResults[caseId];
            LoadCaseResult rtCase = solRoundTrip.LoadCaseResults[caseId];

            foreach (string nodeId in original.Nodes.Keys)
            {
                NodalDisplacement d1 = origCase.Displacements[nodeId];
                NodalDisplacement d2 = rtCase.Displacements[nodeId];
                Assert.Equal(d1.Dx.Meters, d2.Dx.Meters, 9);
                Assert.Equal(d1.Dy.Meters, d2.Dy.Meters, 9);
                Assert.Equal(d1.Dz.Meters, d2.Dz.Meters, 9);
                Assert.Equal(d1.Rx.Radians, d2.Rx.Radians, 9);
                Assert.Equal(d1.Ry.Radians, d2.Ry.Radians, 9);
                Assert.Equal(d1.Rz.Radians, d2.Rz.Radians, 9);
            }
        }
    }

    [Fact]
    public void DoubleRoundTrip_FromGoldenS2k_ProducesStableCanonicalExportAndModel()
    {
        string golden = LoadTestData("portal_frame_ex1001.s2k");
        StructuralModel firstModel = Sap2000Serializer.Import(golden).Model;

        string firstExport = Sap2000Serializer.Export(firstModel);
        Sap2000ImportResult secondImport = Sap2000Serializer.Import(firstExport);
        Assert.False(secondImport.Report.HasWarnings);

        string secondExport = Sap2000Serializer.Export(secondImport.Model);
        Assert.Equal(firstExport, secondExport);
    }

    [Fact]
    public void Import_DiagnosticsAndEdgeCases_ReportsAccurateLineLevelWarnings()
    {
        const string input = """
            ; Missing PROGRAM CONTROL triggers default units warning
            TABLE:  "JOINT COORDINATES"
               Joint=N1   CoordSys=LOCAL_CS   CoordType=Cartesian   XorR=0   Y=0   Z=0
               Joint=N2   CoordSys=GLOBAL     CoordType=Cartesian   XorR=120 Z=0

            TABLE:  "MATERIAL PROPERTIES 02"
               Material=M1   Type=Steel   E1=29000   U12=0.55

            TABLE:  "FRAME SECTION PROPERTIES 01"
               SectionName=RECT1   Shape=Rectangular   t3=12   t2=6
               SectionName=BADSEC  Shape=General

            TABLE:  "CONNECTIVITY - FRAME"
               Frame=F1   JointI=N1   JointJ=N2   AnalSect=RECT1   IsCurved=Yes
               Frame=F2   JointI=N1   JointJ=N99  AnalSect=RECT1
               Frame=F3   JointI=N1   JointJ=N1   AnalSect=RECT1

            TABLE:  "COMBINATION DEFINITIONS"
               ComboName=ENV1   ComboType=Envelope   CaseName=DEAD   ScaleFactor=1.0
               ComboName=ENV1   CaseName=MISSING_LC   ScaleFactor=1.0
            """;

        Sap2000ImportResult res = Sap2000Serializer.Import(input);

        Assert.True(res.Report.HasWarnings);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_DEFAULT_UNITS_ASSUMED" && w.LineNumber == 0);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_NONGLOBAL_COORDSYS" && w.LineNumber == 3);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_INVALID_POISSON" && w.LineNumber == 7);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_INCOMPLETE_SECTION" && w.LineNumber == 11);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_CURVED_FRAME_STRAIGHTENED" && w.LineNumber == 14);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_MISSING_JOINT" && w.LineNumber == 15);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_ZERO_LENGTH_MEMBER" && w.LineNumber == 16);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_NONLINEAR_COMBO_TYPE" && w.LineNumber == 19);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_UNKNOWN_COMBO_CASE" && w.LineNumber == 20);
        Assert.Contains(res.Report.Warnings, w => w.Code == "SAP_EMPTY_COMBINATION" && w.LineNumber == 19);

        // Parametric Rectangular section created accurately
        CrossSection rect = res.Model.CrossSections["RECT1"];
        Assert.Equal(CrossSectionShapeType.Rectangular, rect.ShapeType);
        Assert.Equal(72.0, rect.Area.ToSquareInches(), 9);
    }

    [Fact]
    public void ExportThenImport_CombinedPointForceAndMoment_AndQuotedTitle_PreserveSolverEquivalence()
    {
        var steel = new IsotropicMaterial(
            "MAT1", "MAT1", MaterialCategory.Steel,
            Stress.FromGigapascals(200.0), 0.3, 7850.0);
        CrossSection sec = CrossSection.CreateRectangular(
            "SEC 1", "SEC 1", Length.FromMeters(0.3), Length.FromMeters(0.5));

        StructuralModel model = (StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = "Cantilever \"Quoted\" Test",
                DisplayUnitPreset = UnitPreset.KnM,
            },
        })
        .WithMaterial(steel)
        .WithCrossSection(sec)
        .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
        .WithNode(new StructuralNode("N2", Length.FromMeters(5.0), Length.Zero, Length.Zero))
        .WithSupport(NodalSupport.Fixed("S1", "N1"))
        .WithMember(new FrameMember("M1", "N1", "N2", steel.Id, sec.Id))
        .WithLoadCase(new LoadCase("LC1", "LC1", LoadCaseCategory.Live))
        .WithMemberPointLoad(new MemberPointLoad(
            "PL1", "LC1", "M1", LoadDirection.LocalY,
            Force.FromKilonewtons(-12.0), 0.6,
            Moment.FromKilonewtonMeters(8.0)));

        var exportOpts = new Sap2000ExportOptions { CoordinateMapping = Sap2000CoordinateMapping.Identity };
        var importOpts = new Sap2000ImportOptions { CoordinateMapping = Sap2000CoordinateMapping.Identity };

        string s2k = Sap2000Serializer.Export(model, exportOpts);
        Sap2000ImportResult imported = Sap2000Serializer.Import(s2k, importOpts);

        Assert.False(imported.Report.HasWarnings);
        Assert.Equal("Cantilever \"Quoted\" Test", imported.Model.Metadata.Title);
        Assert.Equal(2, imported.Model.MemberPointLoads.Count);

        LinearStaticAnalysisResult r1 = LinearStaticSolver.Solve(model);
        LinearStaticAnalysisResult r2 = LinearStaticSolver.Solve(imported.Model);
        Assert.True(r1.IsSuccess && r2.IsSuccess);
        Assert.Equal(
            r1.LoadCaseResults["LC1"].Displacements["N2"].Dy.Meters,
            r2.LoadCaseResults["LC1"].Displacements["N2"].Dy.Meters,
            10);
        Assert.Equal(
            r1.LoadCaseResults["LC1"].Displacements["N2"].Rz.Radians,
            r2.LoadCaseResults["LC1"].Displacements["N2"].Rz.Radians,
            10);
    }

    private static StructuralModel BuildComplex3DModel(UnitPreset preset)
    {
        var steel = new IsotropicMaterial(
            "STEEL_A992", "STEEL_A992", MaterialCategory.Steel,
            Stress.FromGigapascals(200.0), 0.3, 7850.0, 1.17e-5)
        {
            YieldStrength = Stress.FromMegapascals(345.0),
            UltimateStrength = Stress.FromMegapascals(450.0),
        };

        var conc = new IsotropicMaterial(
            "CONC_4KSI", "CONC_4KSI", MaterialCategory.Concrete,
            Stress.FromGigapascals(25.0), 0.2, 2400.0, 1.0e-5)
        {
            CompressiveStrength = Stress.FromMegapascals(28.0),
        };

        var ortho = new OrthotropicMaterial(
            "TIMBER_GL", "TIMBER_GL", MaterialCategory.Wood,
            Stress.FromGigapascals(12.4), Stress.FromGigapascals(0.9), Stress.FromGigapascals(0.8),
            0.35, 0.4, 0.35,
            Stress.FromGigapascals(0.75), Stress.FromGigapascals(0.1), Stress.FromGigapascals(0.7),
            560.0, 4.5e-6, 3.0e-5, 3.0e-5);

        CrossSection secI = CrossSection.CreateIShape(
            "SEC_I", "SEC_I",
            Length.FromMillimeters(350.0), Length.FromMillimeters(175.0),
            Length.FromMillimeters(14.0), Length.FromMillimeters(9.0));

        CrossSection secRect = CrossSection.CreateRectangular(
            "SEC_RECT", "SEC_RECT",
            Length.FromMillimeters(300.0), Length.FromMillimeters(450.0));

        CrossSection secPipe = CrossSection.CreatePipe(
            "SEC_PIPE", "SEC_PIPE",
            Length.FromMillimeters(200.0), Length.FromMillimeters(10.0));

        return (StructuralModel.Empty
            with
            {
                Metadata = new StructuralModelMetadata
                {
                    Title = "Complex 3D Round-Trip Frame",
                    DisplayUnitPreset = preset,
                },
            })
            .WithMaterial(steel)
            .WithMaterial(conc)
            .WithMaterial(ortho)
            .WithCrossSection(secI)
            .WithCrossSection(secRect)
            .WithCrossSection(secPipe)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromMeters(4.0), Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(6.0), Length.FromMeters(4.0), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(6.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N5", Length.FromMeters(6.0), Length.FromMeters(4.0), Length.FromMeters(5.0)))
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S4", "N4"))
            .WithSupport(NodalSupport.Pinned("S5", "N5"))
            .WithMember(new FrameMember("C1", "N1", "N2", conc.Id, secRect.Id) { RollAngle = Angle.FromDegrees(15.0) })
            .WithMember(new FrameMember("B1", "N2", "N3", steel.Id, secI.Id)
            {
                StartReleases = new EndReleases(ReleaseMz: true),
                EndReleases = new EndReleases(ReleaseMy: true, ReleaseMz: true),
            })
            .WithMember(new FrameMember("C2", "N4", "N3", steel.Id, secPipe.Id))
            .WithMember(new FrameMember("B2", "N3", "N5", ortho.Id, secRect.Id))
            .WithLoadCase(new LoadCase("DEAD", "DEAD", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LIVE", "LIVE", LoadCaseCategory.Live))
            .WithLoadCase(new LoadCase("WIND", "WIND", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad(
                "NL1", "WIND", "N2",
                fx: Force.FromKilonewtons(25.0),
                fy: Force.FromKilonewtons(-5.0),
                fz: Force.FromKilonewtons(12.0),
                mx: Moment.FromKilonewtonMeters(3.0),
                my: Moment.FromKilonewtonMeters(-2.0),
                mz: Moment.FromKilonewtonMeters(4.5)))
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "MDL1", "DEAD", "B1", LoadDirection.GlobalY,
                DistributedLoad.FromKilonewtonsPerMeter(-10.0),
                DistributedLoad.FromKilonewtonsPerMeter(-22.0),
                0.1, 0.9, isProjected: true))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "MDL2", "WIND", "B2", LoadDirection.GlobalZ,
                DistributedLoad.FromKilonewtonsPerMeter(8.0)))
            .WithMemberPointLoad(new MemberPointLoad(
                "MPL_FORCE", "LIVE", "B1", LoadDirection.LocalY,
                Force.FromKilonewtons(-30.0), 0.35))
            .WithMemberPointLoad(new MemberPointLoad(
                "MPL_MOMENT", "LIVE", "B1", LoadDirection.LocalY,
                Force.Zero, 0.35,
                Moment.FromKilonewtonMeters(15.0)))
            .WithLoadCombination(new LoadCombination(
                "COMB_LRFD", "COMB_LRFD", LoadCombinationType.Lrfd,
                [
                    new LoadCaseFactor("DEAD", 1.2),
                    new LoadCaseFactor("LIVE", 1.6),
                    new LoadCaseFactor("WIND", 0.5),
                ]));
    }
}
