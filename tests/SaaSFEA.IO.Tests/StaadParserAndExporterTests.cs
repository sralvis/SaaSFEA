using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Sap2000;
using SaaSFEA.IO.Staad;

namespace SaaSFEA.IO.Tests;

public class StaadParserAndExporterTests
{
    private static string LoadTestData(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
        Assert.True(File.Exists(path), $"Test data file not found: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Import_GoldenPortalFrameWithStatefulUnitsAndGenerators_ParsesAndSolvesAccurately()
    {
        string std = LoadTestData("portal_frame_units_repeat.std");
        StaadImportResult result = StaadSerializer.Import(std);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.False(report.HasWarnings, string.Join("; ", report.Warnings.Select(w => $"L{w.LineNumber}:{w.Code}:{w.Message}")));
        Assert.Equal(StaadStructureType.Plane, result.StructureType);
        Assert.Equal(AnalysisDimension.PlaneXY2D, result.SuggestedDimension);
        Assert.Equal(["FEET KIP", "INCH KIP", "FEET KIP"], result.UnitHistory);
        Assert.Equal(UnitPreset.KipFt, report.MappedUnitPreset);
        Assert.Equal("Two-Bay Portal Frame Benchmark", model.Metadata.Title);

        Assert.Equal(6, report.EntityCounts.Nodes);
        Assert.Equal(1, report.EntityCounts.Materials);
        Assert.Equal(2, report.EntityCounts.CrossSections);
        Assert.Equal(5, report.EntityCounts.Members);
        Assert.Equal(3, report.EntityCounts.Supports);
        Assert.Equal(3, report.EntityCounts.LoadCases);
        Assert.Equal(1, report.EntityCounts.NodalLoads);
        Assert.Equal(2, report.EntityCounts.MemberPointLoads);
        Assert.Equal(3, report.EntityCounts.MemberDistributedLoads);
        Assert.Equal(2, report.EntityCounts.LoadCombinations);
        Assert.Equal(0, report.EntityCounts.AreaElementsSkipped);

        // Verify REPEAT node generation (0,0), (0,15), (20,0), (20,15), (40,0), (40,15) ft
        Assert.Equal(0.0, model.Nodes["1"].X.ToFeet(), 9);
        Assert.Equal(15.0, model.Nodes["2"].Y.ToFeet(), 9);
        Assert.Equal(20.0, model.Nodes["3"].X.ToFeet(), 9);
        Assert.Equal(40.0, model.Nodes["6"].X.ToFeet(), 9);
        Assert.Equal(15.0, model.Nodes["6"].Y.ToFeet(), 9);

        // Verify TO/BY & REPEAT member incidences
        Assert.Equal(("1", "2"), (model.Members["1"].StartNodeId, model.Members["1"].EndNodeId));
        Assert.Equal(("3", "4"), (model.Members["2"].StartNodeId, model.Members["2"].EndNodeId));
        Assert.Equal(("5", "6"), (model.Members["3"].StartNodeId, model.Members["3"].EndNodeId));
        Assert.Equal(("2", "4"), (model.Members["4"].StartNodeId, model.Members["4"].EndNodeId));
        Assert.Equal(("4", "6"), (model.Members["5"].StartNodeId, model.Members["5"].EndNodeId));

        // Verify TABLE ST W14X90 and PRIS sections parsed under INCH KIP
        Catalogs.CatalogShapeEntry expectedW14 = Catalogs.ShapeCatalogService.Default.GetShapeOrThrow("W14X90");
        CrossSection w14 = model.CrossSections["W14X90"];
        Assert.Equal(CrossSectionShapeType.IShape, w14.ShapeType);
        Assert.Equal(expectedW14.AreaM2, w14.Area.SquareMeters, 12);
        Assert.Equal(expectedW14.InertiaZM4, w14.InertiaZ.MetersToFourth, 12);

        CrossSection pris = model.CrossSections[model.Members["4"].CrossSectionId];
        Assert.Equal(CrossSectionShapeType.General, pris.ShapeType);
        Assert.Equal(14.7, pris.Area.ToSquareInches(), 8);
        Assert.Equal(800.0, pris.InertiaZ.ToInchesToFourth(), 8);
        Assert.Equal(40.1, pris.InertiaY.ToInchesToFourth(), 8);
        Assert.Equal(18.0, pris.Dimensions!.Depth!.Value.ToInches(), 8);
        Assert.Equal(7.5, pris.Dimensions!.Width!.Value.ToInches(), 8);

        // Verify CONSTANTS (E, POISSON, DENSITY, ALPHA, BETA)
        var mat = Assert.IsType<IsotropicMaterial>(model.Materials[model.Members["1"].MaterialId]);
        Assert.Equal(29000.0, mat.ElasticModulus.ToKsi(), 6);
        Assert.Equal(0.3, mat.PoissonsRatio, 9);
        Assert.InRange(mat.DensityKgPerCubicMeter, 7840.0, 7860.0);
        Assert.Equal(1.17e-5, mat.ThermalExpansionCoefficient, 9);
        Assert.Equal(90.0, model.Members["1"].RollAngle.ToDegrees(), 9);
        Assert.Equal(90.0, model.Members["3"].RollAngle.ToDegrees(), 9);
        Assert.Equal(0.0, model.Members["2"].RollAngle.ToDegrees(), 9);

        // Verify SUPPORTS (FIXED, PINNED, FIXED BUT ... KFY 1000 kip/ft)
        NodalSupport sup5 = model.Supports["SUP_5"];
        Assert.True(sup5.RestrainDx);
        Assert.False(sup5.RestrainDy);
        Assert.True(sup5.RestrainDz);
        Assert.False(sup5.RestrainRz);
        Assert.Equal(1000.0, DistributedLoad.FromNewtonsPerMeter(sup5.SpringKyNewtonsPerMeter).To(DistributedLoadUnit.KipPerFoot), 6);

        // Verify MEMBER RELEASE (4 START MZ, 5 END MZ)
        Assert.True(model.Members["4"].StartReleases.ReleaseMz);
        Assert.False(model.Members["4"].EndReleases.ReleaseMz);
        Assert.False(model.Members["5"].StartReleases.ReleaseMz);
        Assert.True(model.Members["5"].EndReleases.ReleaseMz);

        // Verify SELFWEIGHT Y -1.0 -> SelfWeightFactor = +1.0
        Assert.Equal(1.0, model.LoadCases["1"].SelfWeightFactor, 9);

        // Verify partial UNI [5, 15] ft on 20-ft member 5 -> [0.25, 0.75]
        MemberDistributedLoad m5Dead = model.MemberDistributedLoads.Values.Single(d => d.LoadCaseId == "1" && d.MemberId == "5");
        Assert.Equal(0.25, m5Dead.StartRelativePosition, 9);
        Assert.Equal(0.75, m5Dead.EndRelativePosition, 9);
        Assert.Equal(-1.5, m5Dead.StartIntensity.To(DistributedLoadUnit.KipPerFoot), 9);

        // Solve in 2D and verify exact equilibrium and hinge zero moments
        Assert.True(model.Validate().IsValid);
        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = result.SuggestedDimension });
        Assert.True(solve.IsSuccess);

        LoadCaseResult liveRes = solve.LoadCaseResults["2"];
        Assert.Equal(0.0, liveRes.MemberResults["4"].EndForces.MzI.ToKipFeet(), 5);
        Assert.Equal(0.0, liveRes.MemberResults["5"].EndForces.MzJ.ToKipFeet(), 5);

        double totalLiveVerticalApplied = (0.5 * (1.0 + 3.0) * 20.0) + 20.0; // 40 + 20 = 60 kips
        double totalLiveVerticalReaction = liveRes.Reactions["1"].Fy.ToKips()
                                         + liveRes.Reactions["3"].Fy.ToKips()
                                         + liveRes.Reactions["5"].Fy.ToKips();
        Assert.Equal(totalLiveVerticalApplied, totalLiveVerticalReaction, 4);

        LoadCaseResult windRes = solve.LoadCaseResults["3"];
        double totalWindFx = windRes.Reactions["1"].Fx.ToKips()
                           + windRes.Reactions["3"].Fx.ToKips()
                           + windRes.Reactions["5"].Fx.ToKips();
        Assert.Equal(-12.0, totalWindFx, 5);
    }

    [Fact]
    public void Import_GoldenSpaceFrameWithPlatesAndMetricUnits_LogsPlateWarningsAndMapsTensionCompression()
    {
        string std = LoadTestData("space_truss_plates_diag.std");
        StaadImportResult result = StaadSerializer.Import(std);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.Equal(StaadStructureType.Space, result.StructureType);
        Assert.Equal(AnalysisDimension.Space3D, result.SuggestedDimension);
        Assert.Equal(["METER KN", "MMS NEWTON", "METER KN"], result.UnitHistory);
        Assert.Equal(UnitPreset.KnM, report.MappedUnitPreset);

        Assert.Equal(8, model.Nodes.Count);
        Assert.Equal(12, model.Members.Count);
        Assert.Equal(1, report.EntityCounts.AreaElementsSkipped);

        // Verify plate element and element load warnings with exact line numbers
        Assert.Contains(report.Warnings, w => w.Code == "STAAD_UNSUPPORTED_PLATE_ELEMENT" && w.LineNumber > 0);
        Assert.Contains(report.Warnings, w => w.Code == "STAAD_UNSUPPORTED_LOAD_TYPE" && w.TableName == "ELEMENT LOAD");

        // Verify TENSION, COMPRESSION, TRUSS flags
        Assert.Equal(TensionCompressionFlag.TensionOnly, model.Members["9"].TensionCompressionFlag);
        Assert.Equal(TensionCompressionFlag.TensionOnly, model.Members["10"].TensionCompressionFlag);
        Assert.Equal(TensionCompressionFlag.CompressionOnly, model.Members["11"].TensionCompressionFlag);
        Assert.Equal(TensionCompressionFlag.CompressionOnly, model.Members["12"].TensionCompressionFlag);
        Assert.Equal(FrameMemberType.Truss, model.Members["9"].MemberType);
        Assert.Equal(FrameMemberType.Frame, model.Members["5"].MemberType);

        // Verify EN catalog sections (HEA200, IPE200) and mm^2 / mm^4 PRIS section
        Assert.True(model.CrossSections.ContainsKey("HEA200"));
        Assert.True(model.CrossSections.ContainsKey("IPE200"));
        CrossSection braceSec = model.CrossSections[model.Members["9"].CrossSectionId];
        Assert.Equal(1200.0, braceSec.Area.ToSquareMillimeters(), 6);

        // Verify thermal load (30 deg C = 30 K delta) and ASD combination
        Assert.Equal(4, model.MemberThermalLoads.Count);
        Assert.All(model.MemberThermalLoads.Values, t => Assert.Equal(30.0, t.UniformTemperatureChangeKelvin, 8));
        Assert.Equal(LoadCombinationType.Asd, model.LoadCombinations["10"].CombinationType);
        Assert.True(model.Validate().IsValid);
    }

    [Fact]
    public void RoundTrip_PortalFrameStdExportAndReImport_PreservesSolverDisplacementsReactionsAndForces()
    {
        string originalStd = LoadTestData("portal_frame_units_repeat.std");
        StaadImportResult first = StaadSerializer.Import(originalStd);

        string exportedStd = StaadSerializer.Export(first.Model);
        Assert.Contains("STAAD PLANE", exportedStd, StringComparison.Ordinal);
        Assert.Contains("UNIT FEET KIP", exportedStd, StringComparison.Ordinal);
        Assert.Contains("UNIT INCH KIP", exportedStd, StringComparison.Ordinal);
        Assert.Contains("TABLE ST W14X90", exportedStd, StringComparison.Ordinal);
        Assert.Contains("PERFORM ANALYSIS", exportedStd, StringComparison.Ordinal);

        StaadImportResult second = StaadSerializer.Import(exportedStd);
        Assert.False(second.Report.HasWarnings, string.Join("; ", second.Report.Warnings.Select(w => w.Message)));

        Assert.Equal(6, first.Model.Nodes.Count);
        Assert.Equal(5, first.Model.Members.Count);
        Assert.Equal(first.Model.Nodes.Count, second.Model.Nodes.Count);
        Assert.Equal(first.Model.Members.Count, second.Model.Members.Count);
        Assert.Equal(first.Model.Supports.Count, second.Model.Supports.Count);
        Assert.Equal(first.Model.LoadCases.Count, second.Model.LoadCases.Count);
        Assert.Equal(first.Model.LoadCombinations.Count, second.Model.LoadCombinations.Count);

        LinearStaticAnalysisResult solve1 = LinearStaticSolver.Solve(
            first.Model, new LinearStaticOptions { Dimension = first.SuggestedDimension });
        LinearStaticAnalysisResult solve2 = LinearStaticSolver.Solve(
            second.Model, new LinearStaticOptions { Dimension = second.SuggestedDimension });

        Assert.True(solve1.IsSuccess);
        Assert.True(solve2.IsSuccess);

        foreach (string comboId in first.Model.LoadCombinations.Keys)
        {
            LoadCaseResult r1 = solve1.LoadCombinationResults[comboId];
            LoadCaseResult r2 = solve2.LoadCombinationResults[comboId];

            foreach (string nodeId in first.Model.Nodes.Keys)
            {
                Assert.Equal(r1.Displacements[nodeId].Dx.Meters, r2.Displacements[nodeId].Dx.Meters, 7);
                Assert.Equal(r1.Displacements[nodeId].Dy.Meters, r2.Displacements[nodeId].Dy.Meters, 7);
                Assert.Equal(r1.Displacements[nodeId].Rz.Radians, r2.Displacements[nodeId].Rz.Radians, 7);
            }

            foreach (string supNode in first.Model.Supports.Values.Select(s => s.NodeId))
            {
                Assert.Equal(r1.Reactions[supNode].Fx.Newtons, r2.Reactions[supNode].Fx.Newtons, 3);
                Assert.Equal(r1.Reactions[supNode].Fy.Newtons, r2.Reactions[supNode].Fy.Newtons, 3);
                Assert.Equal(r1.Reactions[supNode].Mz.NewtonMeters, r2.Reactions[supNode].Mz.NewtonMeters, 3);
            }

            foreach (string memId in first.Model.Members.Keys)
            {
                Assert.Equal(
                    r1.MemberResults[memId].MaxAbsMomentZ.NewtonMeters,
                    r2.MemberResults[memId].MaxAbsMomentZ.NewtonMeters,
                    3);
            }
        }
    }

    [Fact]
    public void RoundTrip_Alphanumeric3DModelWithSpringsReleasesAndFlags_ExportsValidIntIdsAndMatchesStatics()
    {
        IsotropicMaterial steel = MaterialPresets.SteelA992("STEEL_A992");
        CrossSection colSec = CrossSection.CreateRectangular("COL_SEC", "COL_SEC", Length.FromMeters(0.3), Length.FromMeters(0.3));
        CrossSection beamSec = CrossSection.CreateIShape(
            "BEAM_CUSTOM", "BEAM_CUSTOM",
            Length.FromMeters(0.45), Length.FromMeters(0.20), Length.FromMeters(0.015), Length.FromMeters(0.010));

        StructuralModel model = StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = "Alphanumeric 3D Space Frame",
                DisplayUnitPreset = UnitPreset.KnM,
            },
        };

        model = model
            .WithMaterial(steel)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec)
            .WithNode(new StructuralNode("N_BASE_1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N_TOP_1", Length.Zero, Length.FromMeters(4.0), Length.Zero))
            .WithNode(new StructuralNode("N_TOP_2", Length.FromMeters(6.0), Length.FromMeters(4.0), Length.FromMeters(3.0)))
            .WithNode(new StructuralNode("N_BASE_2", Length.FromMeters(6.0), Length.Zero, Length.FromMeters(3.0)))
            .WithMember(new FrameMember("COL_L", "N_BASE_1", "N_TOP_1", steel.Id, colSec.Id)
            {
                RollAngle = Angle.FromDegrees(30.0),
            })
            .WithMember(new FrameMember("GIRDER_1", "N_TOP_1", "N_TOP_2", steel.Id, beamSec.Id)
            {
                StartReleases = new EndReleases(ReleaseMy: true, ReleaseMz: true),
            })
            .WithMember(new FrameMember("COL_R", "N_BASE_2", "N_TOP_2", steel.Id, colSec.Id)
            {
                TensionCompressionFlag = TensionCompressionFlag.CompressionOnly,
            })
            .WithMember(new FrameMember("BRACE_1", "N_BASE_1", "N_TOP_2", steel.Id, colSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                TensionCompressionFlag = TensionCompressionFlag.TensionOnly,
            })
            .WithSupport(NodalSupport.Fixed("S1", "N_BASE_1"))
            .WithSupport(new NodalSupport("S2", "N_BASE_2", restrainDx: true, restrainDz: true, springKyNewtonsPerMeter: 50_000_000.0))
            .WithLoadCase(new LoadCase("DL", "Dead Load", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("WL", "Wind Z", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("NL1", "WL", "N_TOP_1", fz: Force.FromKilonewtons(15.0)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "DL", "GIRDER_1", LoadDirection.GlobalY, DistributedLoad.FromKilonewtonsPerMeter(-20.0), isProjected: true))
            .WithMemberPointLoad(new MemberPointLoad("PL1", "DL", "GIRDER_1", LoadDirection.GlobalY, Force.FromKilonewtons(-25.0), 0.5))
            .WithLoadCombination(new LoadCombination("U1", "1.2D+1.0W", LoadCombinationType.Lrfd, [new("DL", 1.2), new("WL", 1.0)]));

        string exported = StaadSerializer.Export(model);
        StaadImportResult reimported = StaadSerializer.Import(exported);

        Assert.False(reimported.Report.HasWarnings, string.Join("; ", reimported.Report.Warnings.Select(w => w.Message)));
        Assert.Equal(StaadStructureType.Space, reimported.StructureType);
        Assert.Equal(4, reimported.Model.Nodes.Count);
        Assert.Equal(4, reimported.Model.Members.Count);
        Assert.Equal(2, reimported.Model.Supports.Count);
        Assert.Equal(2, reimported.Model.LoadCases.Count);
        Assert.Single(reimported.Model.LoadCombinations);

        Assert.Contains(reimported.Model.Members.Values, m => Math.Abs(m.RollAngle.ToDegrees() - 30.0) < 1e-6);
        Assert.Contains(reimported.Model.Members.Values, m => m.StartReleases.ReleaseMy && m.StartReleases.ReleaseMz);
        Assert.Contains(reimported.Model.Members.Values, m => m.TensionCompressionFlag == TensionCompressionFlag.TensionOnly && m.MemberType == FrameMemberType.Truss);
        Assert.Contains(reimported.Model.Members.Values, m => m.TensionCompressionFlag == TensionCompressionFlag.CompressionOnly);
        Assert.Contains(reimported.Model.MemberDistributedLoads.Values, d => d.IsProjected);

        LinearStaticAnalysisResult s1 = LinearStaticSolver.Solve(model, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        LinearStaticAnalysisResult s2 = LinearStaticSolver.Solve(reimported.Model, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        Assert.True(s1.IsSuccess);
        Assert.True(s2.IsSuccess);

        // Compare total vertical and Z reactions for combo U1 / 1
        double fy1 = s1.LoadCombinationResults["U1"].Reactions.Values.Sum(r => r.Fy.Newtons);
        double fy2 = s2.LoadCombinationResults["1"].Reactions.Values.Sum(r => r.Fy.Newtons);
        Assert.Equal(fy1, fy2, 2);

        double fz1 = s1.LoadCombinationResults["U1"].Reactions.Values.Sum(r => r.Fz.Newtons);
        double fz2 = s2.LoadCombinationResults["1"].Reactions.Values.Sum(r => r.Fz.Newtons);
        Assert.Equal(fz1, fz2, 2);
    }

    [Fact]
    public void Import_StaadTrussWithDefineMaterialAndElementToGenerator_ImportsCleanly()
    {
        const string std = """
            STAAD TRUSS Simple Pratt Bridge
            UNIT FEET KIP
            JOINT COORDINATES
            1 0 0 0; 2 10 0 0; 3 20 0 0; 4 10 8 0
            MEMBER INCIDENCES
            1 1 2 TO 2 1 1
            3 1 4; 4 2 4; 5 4 3
            ELEMENT INCIDENCES
            1 1 2 4 3 TO 2 1 0
            UNIT INCHES KIP
            DEFINE MATERIAL START
            ISOTROPIC A572
            E 29000
            POISSON 0.3
            DENSITY 0.0002835648
            TYPE STEEL
            END DEFINE MATERIAL
            MEMBER PROPERTY AMERICAN
            1 TO 5 TABLE ST L40404
            CONSTANTS
            MATERIAL A572 ALL
            UNIT FEET KIP
            SUPPORTS
            1 PINNED
            3 FIXED BUT FX MX MY MZ
            LOAD 1 LOADTYPE Live TITLE POINT LOAD
            JOINT LOAD
            2 FY -20
            PERFORM ANALYSIS
            FINISH
            """;

        StaadImportResult res = StaadSerializer.Import(std);
        Assert.Equal(StaadStructureType.Truss, res.StructureType);
        Assert.Equal(AnalysisDimension.PlaneXY2D, res.SuggestedDimension);
        Assert.All(res.Model.Members.Values, m => Assert.Equal(FrameMemberType.Truss, m.MemberType));
        Assert.True(res.Model.CrossSections.ContainsKey("L4X4X1/4"));
        Assert.Equal(2, res.Report.EntityCounts.AreaElementsSkipped);

        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            res.Model, new LinearStaticOptions { Dimension = res.SuggestedDimension });
        Assert.True(solve.IsSuccess);
        LoadCaseResult lc = solve.LoadCaseResults["1"];
        Assert.Equal(10.0, lc.Reactions["1"].Fy.ToKips(), 5);
        Assert.Equal(10.0, lc.Reactions["3"].Fy.ToKips(), 5);
    }

    [Fact]
    public void Import_MalformedLinesAndMissingUnits_EmitsLineLevelDiagnosticsWithoutCrashing()
    {
        const string badStd = """
            * Missing UNIT command before geometry
            STAAD SPACE
            SET Z UP
            JOINT COORDINATES
            1 0 0 0
            2 10 0 0
            MEMBER INCIDENCES
            1 1 2
            2 1 99
            MEMBER PROPERTY
            1 TABLE ST NON_EXISTENT_SHAPE_999
            CONSTANTS
            SUPPORTS
            1 FIXED
            2 PINNED
            PERFORM ANALYSIS
            """;

        StaadImportResult res = StaadSerializer.Import(badStd);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_SET_Z_UP_IGNORED" && w.LineNumber == 3);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_DEFAULT_UNITS_ASSUMED" && w.LineNumber == 5);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_MISSING_NODE_REF" && w.LineNumber == 9);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_UNKNOWN_SHAPE" && w.LineNumber == 11);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_MISSING_MEMBER_E");
        Assert.Single(res.Model.Members);
    }

    [Theory]
    [InlineData(UnitPreset.KipFt)]
    [InlineData(UnitPreset.KipIn)]
    [InlineData(UnitPreset.KnM)]
    [InlineData(UnitPreset.NMm)]
    [InlineData(UnitPreset.LbFt)]
    [InlineData(UnitPreset.Si)]
    public void RoundTrip_AllUnitPresets_PreserveExactBeamDeflectionAndReactions(UnitPreset preset)
    {
        IsotropicMaterial steel = MaterialPresets.SteelA992();
        CrossSection sec = CrossSection.CreateIShape(
            "W12X26", "W12X26",
            Length.FromInches(12.22), Length.FromInches(6.49),
            Length.FromInches(0.38), Length.FromInches(0.23));

        StructuralModel model = StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata { Title = $"Beam_{preset}", DisplayUnitPreset = preset },
        };

        model = model
            .WithMaterial(steel)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("2", Length.FromMeters(6.0), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("1", "1", "2", steel.Id, sec.Id))
            .WithSupport(NodalSupport.Pinned("SUP_1", "1"))
            .WithSupport(NodalSupport.RollerY("SUP_2", "2"))
            .WithLoadCase(new LoadCase("1", "Live", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "1", "1", LoadDirection.GlobalY, DistributedLoad.FromKilonewtonsPerMeter(-15.0)))
            .WithMemberPointLoad(new MemberPointLoad(
                "PL1", "1", "1", LoadDirection.GlobalY, Force.FromKilonewtons(-30.0), 0.5));

        string exported = StaadSerializer.Export(model, new StaadExportOptions { UnitPresetOverride = preset });
        StaadImportResult reimported = StaadSerializer.Import(exported);

        Assert.False(reimported.Report.HasWarnings, string.Join("; ", reimported.Report.Warnings.Select(w => w.Message)));
        Assert.Equal(preset, reimported.Report.MappedUnitPreset);

        LinearStaticAnalysisResult s1 = LinearStaticSolver.Solve(model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        LinearStaticAnalysisResult s2 = LinearStaticSolver.Solve(reimported.Model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(s1.IsSuccess);
        Assert.True(s2.IsSuccess);

        Assert.Equal(
            s1.LoadCaseResults["1"].Reactions["1"].Fy.Newtons,
            s2.LoadCaseResults["1"].Reactions["1"].Fy.Newtons,
            2);
        Assert.Equal(
            s1.LoadCaseResults["1"].MemberResults["1"].Stations[5].LocalV.Meters,
            s2.LoadCaseResults["1"].MemberResults["1"].Stations[5].LocalV.Meters,
            6);
    }

    [Fact]
    public void Import_CylindricalJointCoordinatesAndRepeatAll_GeneratesExactRingGeometry()
    {
        const string std = """
            STAAD SPACE Ring Frame
            UNIT METER KN
            JOINT COORDINATES CYLINDRICAL
            1 5 0 0; 2 5 90 0; 3 5 180 0; 4 5 270 0
            REPEAT ALL 1 0 3 0
            MEMBER INCIDENCES
            1 1 5 TO 4 1 1
            UNIT MMS NEWTON
            MEMBER PROPERTY
            1 TO 4 PRIS YD 300 ZD 300
            CONSTANTS
            E 30000 ALL
            SUPPORTS
            1 TO 4 FIXED
            PERFORM ANALYSIS
            FINISH
            """;

        StaadImportResult res = StaadSerializer.Import(std);
        Assert.Equal(8, res.Model.Nodes.Count);
        Assert.Equal(5.0, res.Model.Nodes["1"].X.Meters, 8);
        Assert.Equal(0.0, res.Model.Nodes["1"].Z.Meters, 8);
        Assert.Equal(0.0, res.Model.Nodes["2"].X.Meters, 8);
        Assert.Equal(5.0, res.Model.Nodes["2"].Z.Meters, 8);
        Assert.Equal(3.0, res.Model.Nodes["5"].Y.Meters, 8);
        Assert.Equal(4, res.Model.Members.Count);
        Assert.Equal(CrossSectionShapeType.Rectangular, res.Model.CrossSections.Values.Single().ShapeType);
    }
}
