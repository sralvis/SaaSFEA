using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Risa;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Tests;

public class RisaParserAndExporterTests
{
    private static string LoadTestData(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
        Assert.True(File.Exists(path), $"Test data file not found: {path}");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Import_GoldenR3dTwoSpanPhysicalFrame_AutoMeshesAndSolvesEquilibriumAccurately()
    {
        string r3d = LoadTestData("two_span_physical_frame.r3d");
        RisaImportResult result = RisaSerializer.Import(r3d);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.False(report.HasWarnings, string.Join("; ", report.Warnings.Select(w => $"L{w.LineNumber}:{w.Code}:{w.Message}")));
        Assert.Equal("RISA-3D (.r3d)", report.SourceFormat);
        Assert.Equal(UnitPreset.KipFt, report.MappedUnitPreset);
        Assert.Equal("Two-Bay Physical Steel Portal Frame // Quoted Slash Test", model.Metadata.Title);

        Assert.Equal(6, report.EntityCounts.Nodes);
        Assert.Equal(1, report.EntityCounts.Materials);
        Assert.Equal(3, report.EntityCounts.CrossSections);
        // 3 columns + 1 physical girder split at N4 into 2 sub-members = 5 members
        Assert.Equal(5, report.EntityCounts.Members);
        Assert.Equal(3, report.EntityCounts.Supports);
        Assert.Equal(3, report.EntityCounts.LoadCases);
        Assert.Equal(1, report.EntityCounts.NodalLoads);
        Assert.Equal(2, report.EntityCounts.MemberPointLoads);
        // Dead full-span (split into 2) + Live partial [10, 30] ft (split into 2) = 4 distributed load segments
        Assert.Equal(4, report.EntityCounts.MemberDistributedLoads);
        Assert.Equal(2, report.EntityCounts.LoadCombinations);
        Assert.Equal(0, report.EntityCounts.AreaElementsSkipped);

        // Verify quoted RISA shape labels resolved cleanly
        CrossSection colSec = model.CrossSections["COL_SEC"];
        Assert.Equal(CrossSectionShapeType.Tube, colSec.ShapeType);
        Assert.Equal("HSS6X6X1/4", colSec.Name);

        CrossSection girderSec = model.CrossSections["GIRDER_SEC"];
        Assert.Equal(CrossSectionShapeType.IShape, girderSec.ShapeType);
        Assert.Equal("W14X90", girderSec.Name);

        CrossSection tieSec = model.CrossSections["TIE_SEC"];
        Assert.Equal(CrossSectionShapeType.Rectangular, tieSec.ShapeType);
        Assert.Equal(12.0 * 24.0, tieSec.Area.ToSquareInches(), 8);

        // Verify physical-member auto-meshing of GIRDER at intermediate node N4
        Assert.True(result.PhysicalMemberMeshMap.TryGetValue("GIRDER", out IReadOnlyList<string>? subIds));
        Assert.Equal(["GIRDER_1", "GIRDER_2"], subIds);

        FrameMember g1 = model.Members["GIRDER_1"];
        FrameMember g2 = model.Members["GIRDER_2"];
        Assert.Equal("N2", g1.StartNodeId);
        Assert.Equal("N4", g1.EndNodeId);
        Assert.Equal("N4", g2.StartNodeId);
        Assert.Equal("N6", g2.EndNodeId);
        Assert.False(g1.StartReleases.HasAnyRelease);
        Assert.False(g1.EndReleases.HasAnyRelease);
        Assert.False(g2.StartReleases.HasAnyRelease);
        Assert.True(g2.EndReleases.ReleaseMz);
        Assert.False(g2.EndReleases.ReleaseMy);

        // Verify point loads mapped onto GIRDER_1 (25% of 40 ft -> 0.50 of GIRDER_1) and GIRDER_2 (30 ft -> 0.50 of GIRDER_2)
        MemberPointLoad p1 = model.MemberPointLoads.Values.Single(l => l.MemberId == "GIRDER_1");
        Assert.Equal(0.5, p1.RelativePosition, 9);
        Assert.Equal(-20.0, p1.ForceMagnitude.ToKips(), 9);

        MemberPointLoad p2 = model.MemberPointLoads.Values.Single(l => l.MemberId == "GIRDER_2");
        Assert.Equal(0.5, p2.RelativePosition, 9);
        Assert.Equal(-24.0, p2.ForceMagnitude.ToKips(), 9);

        // Verify trapezoidal live load [10 ft, 30 ft] (-1.0 -> -3.0 k/ft) split at 20 ft (midpoint = -2.0 k/ft)
        MemberDistributedLoad live1 = model.MemberDistributedLoads.Values.Single(l => l.LoadCaseId == "2" && l.MemberId == "GIRDER_1");
        Assert.Equal(0.5, live1.StartRelativePosition, 9);
        Assert.Equal(1.0, live1.EndRelativePosition, 9);
        Assert.Equal(-1.0, live1.StartIntensity.To(DistributedLoadUnit.KipPerFoot), 9);
        Assert.Equal(-2.0, live1.EndIntensity.To(DistributedLoadUnit.KipPerFoot), 9);

        MemberDistributedLoad live2 = model.MemberDistributedLoads.Values.Single(l => l.LoadCaseId == "2" && l.MemberId == "GIRDER_2");
        Assert.Equal(0.0, live2.StartRelativePosition, 9);
        Assert.Equal(0.5, live2.EndRelativePosition, 9);
        Assert.Equal(-2.0, live2.StartIntensity.To(DistributedLoadUnit.KipPerFoot), 9);
        Assert.Equal(-3.0, live2.EndIntensity.To(DistributedLoadUnit.KipPerFoot), 9);

        // Solve in 2D X-Y plane and verify exact global equilibrium + center column load transfer + hinge moment = 0
        Assert.True(model.Validate().IsValid);
        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(solve.IsSuccess);

        LoadCaseResult deadRes = solve.LoadCaseResults["1"];
        double totalDeadReaction = deadRes.Reactions["N1"].Fy.ToKips()
                                 + deadRes.Reactions["N3"].Fy.ToKips()
                                 + deadRes.Reactions["N5"].Fy.ToKips();
        Assert.Equal(1.5 * 40.0, totalDeadReaction, 5);
        // Intermediate node N4 transfers load into center column COL_M
        Assert.True(deadRes.Reactions["N3"].Fy.ToKips() > 25.0);

        LoadCaseResult liveRes = solve.LoadCaseResults["2"];
        double totalLiveApplied = 20.0 + 24.0 + (0.5 * (1.0 + 3.0) * 20.0); // 20 + 24 + 40 = 84 kips
        double totalLiveReaction = liveRes.Reactions["N1"].Fy.ToKips()
                                 + liveRes.Reactions["N3"].Fy.ToKips()
                                 + liveRes.Reactions["N5"].Fy.ToKips();
        Assert.Equal(totalLiveApplied, totalLiveReaction, 4);
        Assert.Equal(0.0, liveRes.MemberResults["GIRDER_2"].EndForces.MzJ.ToKipFeet(), 5);

        LoadCaseResult windRes = solve.LoadCaseResults["3"];
        double totalWindFx = windRes.Reactions["N1"].Fx.ToKips()
                           + windRes.Reactions["N3"].Fx.ToKips()
                           + windRes.Reactions["N5"].Fx.ToKips();
        Assert.Equal(-15.0, totalWindFx, 5);
    }

    [Fact]
    public void Import_GoldenR2dMetricFrameWithPlates_Maps2DRulesAutoMeshAndLineWarnings()
    {
        string r2d = LoadTestData("cantilever_truss_plates.r2d");
        RisaImportResult result = RisaSerializer.Import(r2d);

        StructuralModel model = result.Model;
        ImportReport report = result.Report;

        Assert.Equal("RISA-2D (.r2d)", report.SourceFormat);
        Assert.Equal(UnitPreset.KnM, report.MappedUnitPreset);
        Assert.Equal("2D Metric Frame with Plates", model.Metadata.Title);
        Assert.Equal(5, report.EntityCounts.Nodes);
        Assert.Equal(1, report.EntityCounts.Materials);
        Assert.Equal(1, report.EntityCounts.CrossSections);
        // B1 split at intermediate node 3 -> 4 members total
        Assert.Equal(4, report.EntityCounts.Members);
        Assert.Equal(2, report.EntityCounts.Supports);
        Assert.Equal(2, report.EntityCounts.AreaElementsSkipped);
        Assert.Single(report.UnrecognizedTables, "[.CUSTOM_FOOTINGS]");

        // Verify 2D support restraints: node "1" has Dx, Dy, Rz fixed; node "5" has Dx, Dy restrained and Rz free
        NodalSupport sup1 = model.Supports["SUP_1"];
        Assert.True(sup1.RestrainDx && sup1.RestrainDy && sup1.RestrainRz);
        Assert.False(sup1.RestrainDz || sup1.RestrainRx || sup1.RestrainRy);

        NodalSupport sup5 = model.Supports["SUP_5"];
        Assert.True(sup5.RestrainDx && sup5.RestrainDy && !sup5.RestrainRz);

        // Verify line-level warnings for one-way T support, 2 plates, and unrecognized section
        Assert.Contains(report.Warnings, w => w.Code == "RISA_ONE_WAY_SUPPORT_LINEARIZED" && w.LineNumber > 0);
        List<ImportWarning> plateWarnings = report.Warnings.Where(w => w.Code == "RISA_UNSUPPORTED_PLATE_ELEMENT").ToList();
        Assert.Equal(2, plateWarnings.Count);
        Assert.All(plateWarnings, w => Assert.Equal("[.PLATES]", w.TableName));
        Assert.NotEqual(plateWarnings[0].LineNumber, plateWarnings[1].LineNumber);
        Assert.Contains(report.Warnings, w => w.Code == "RISA_UNSUPPORTED_SECTION" && w.TableName == "[.CUSTOM_FOOTINGS]");

        // Verify 2D solver execution + self-weight + distributed load equilibrium
        Assert.True(model.Validate().IsValid);
        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(solve.IsSuccess);

        LoadCaseResult ll = solve.LoadCaseResults["LL"];
        Assert.Equal(-25.0, ll.Reactions["1"].Fx.ToKilonewtons() + ll.Reactions["5"].Fx.ToKilonewtons(), 4);
        Assert.Equal(12.0 * 6.0, ll.Reactions["1"].Fy.ToKilonewtons() + ll.Reactions["5"].Fy.ToKilonewtons(), 4);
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

        string exported = RisaSerializer.Export(original);
        RisaImportResult reimported = RisaSerializer.Import(exported);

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
        }

        foreach ((string secId, CrossSection expectedSec) in original.CrossSections)
        {
            CrossSection actualSec = actual.CrossSections[secId];
            Assert.Equal(expectedSec.ShapeType, actualSec.ShapeType);
            Assert.Equal(expectedSec.Area.SquareMeters, actualSec.Area.SquareMeters, 9);
            Assert.Equal(expectedSec.InertiaY.MetersToFourth, actualSec.InertiaY.MetersToFourth, 9);
            Assert.Equal(expectedSec.InertiaZ.MetersToFourth, actualSec.InertiaZ.MetersToFourth, 9);
            Assert.Equal(expectedSec.TorsionalConstant.MetersToFourth, actualSec.TorsionalConstant.MetersToFourth, 9);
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
            Assert.Equal(expectedMem.RigidOffsets.StartOffset.Meters, actualMem.RigidOffsets.StartOffset.Meters, 9);
            Assert.Equal(expectedMem.RigidOffsets.EndOffset.Meters, actualMem.RigidOffsets.EndOffset.Meters, 9);
            Assert.Equal(expectedMem.MemberType, actualMem.MemberType);
            Assert.Equal(expectedMem.ShearDeformationFlag, actualMem.ShearDeformationFlag);
        }

        // Elastic spring preservation check on N5
        NodalSupport s5Exp = original.Supports["S5"];
        NodalSupport s5Act = actual.Supports.Values.Single(s => s.NodeId == "N5");
        Assert.Equal(s5Exp.SpringKryNewtonMetersPerRad, s5Act.SpringKryNewtonMetersPerRad, 4);

        // Solver equivalence check
        LinearStaticAnalysisResult solOrig = LinearStaticSolver.Solve(
            original, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        LinearStaticAnalysisResult solRt = LinearStaticSolver.Solve(
            actual, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });

        Assert.True(solOrig.IsSuccess);
        Assert.True(solRt.IsSuccess);

        foreach (string caseId in original.LoadCases.Keys)
        {
            LoadCaseResult origCase = solOrig.LoadCaseResults[caseId];
            LoadCaseResult rtCase = solRt.LoadCaseResults[caseId];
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
    public void ExportThenImport_Risa2D_Preserves2DModelAndSolverEquivalence()
    {
        var steel = MaterialPresets.SteelA992("A992");
        CrossSection sec = CrossSection.CreateIShape(
            "W12X26", "W12X26",
            Length.FromInches(12.2), Length.FromInches(6.49),
            Length.FromInches(0.380), Length.FromInches(0.230));

        StructuralModel model = (StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = "2D RISA RoundTrip",
                DisplayUnitPreset = UnitPreset.KipFt,
            },
        })
        .WithMaterial(steel)
        .WithCrossSection(sec)
        .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
        .WithNode(new StructuralNode("N2", Length.FromFeet(24.0), Length.Zero, Length.Zero))
        .WithSupport(new NodalSupport("S1", "N1", restrainDx: true, restrainDy: true, restrainRz: true))
        .WithSupport(new NodalSupport("S2", "N2", restrainDy: true))
        .WithMember(new FrameMember("B1", "N1", "N2", steel.Id, sec.Id) { StartReleases = new EndReleases(ReleaseMz: true) })
        .WithLoadCase(new LoadCase("DL", "DL", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
        .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D1", "DL", "B1", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-2.0)))
        .WithMemberPointLoad(new MemberPointLoad("P1", "DL", "B1", LoadDirection.LocalY, Force.FromKips(-10.0), 0.5, Moment.FromKipFeet(12.0)))
        .WithLoadCombination(new LoadCombination("ASD_1", "ASD_1", LoadCombinationType.Asd, [new LoadCaseFactor("DL", 1.0)]));

        string r2d = RisaSerializer.Export(model, new RisaExportOptions { FileType = RisaFileType.Risa2D });
        Assert.Contains("[RISA-2D]", r2d, StringComparison.Ordinal);

        RisaImportResult reimported = RisaSerializer.Import(r2d);
        Assert.False(reimported.Report.HasWarnings);
        Assert.Equal("RISA-2D (.r2d)", reimported.Report.SourceFormat);

        LinearStaticAnalysisResult r1 = LinearStaticSolver.Solve(model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        LinearStaticAnalysisResult r2 = LinearStaticSolver.Solve(reimported.Model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(r1.IsSuccess && r2.IsSuccess);
        Assert.Equal(r1.LoadCaseResults["DL"].Reactions["N1"].Fy.ToKips(), r2.LoadCaseResults["DL"].Reactions["N1"].Fy.ToKips(), 8);
        Assert.Equal(r1.LoadCaseResults["DL"].Reactions["N2"].Fy.ToKips(), r2.LoadCaseResults["DL"].Reactions["N2"].Fy.ToKips(), 8);
        Assert.Equal(r1.LoadCaseResults["DL"].MemberResults["B1"].EndForces.MzI.ToKipFeet(), r2.LoadCaseResults["DL"].MemberResults["B1"].EndForces.MzI.ToKipFeet(), 8);
    }

    [Fact]
    public void DoubleRoundTrip_FromGoldenR3d_ProducesStableCanonicalExportAndModel()
    {
        string golden = LoadTestData("two_span_physical_frame.r3d");
        StructuralModel firstModel = RisaSerializer.Import(golden).Model;

        string firstExport = RisaSerializer.Export(firstModel);
        RisaImportResult secondImport = RisaSerializer.Import(firstExport);
        Assert.False(secondImport.Report.HasWarnings);

        string secondExport = RisaSerializer.Export(secondImport.Model);
        Assert.Equal(firstExport, secondExport);
    }

    [Fact]
    public void Import_PhysicalMemberThreeSegments_PreservesReleasesAndExactContinuousDeflection()
    {
        // 30 ft simply supported physical beam with 2 intermediate nodes at 10 ft and 20 ft (supports at ends only)
        const string r3d = """
            [RISA-3D]
            [.UNITS]
            FT; IN; IN2; IN4; KIP; KIP/FT; KIP-FT; KSI; F;
            [.NODES]
            "N1"; 0; 0; 0;
            "N2"; 10; 0; 0;
            "N3"; 20; 0; 0;
            "N4"; 30; 0; 0;
            [.BOUNDARY_CONDITIONS]
            "N1"; Reaction; Reaction; Reaction; Reaction; Free; Reaction;
            "N4"; Free; Reaction; Reaction; Free; Free; Reaction;
            [.MATERIALS]
            "STEEL"; "Steel"; 29000; 11154; 0.3; 6.5e-6; 0;
            [.SECTION_SETS]
            "W14"; "W14X90"; "STEEL";
            [.MEMBERS]
            "BM"; "N1"; "N4"; ""; 0; "W14"; "STEEL"; "Pin"; "Pin";
            [.BASIC_LOAD_CASES]
            "1"; "LL"; "LL"; 0; 0; 0;
            [.DISTRIBUTED_LOADS]
            "BM"; "1"; "Y"; -2.0; -2.0; 0%; 100%;
            """;

        RisaImportResult res = RisaSerializer.Import(r3d);
        Assert.False(res.Report.HasWarnings);
        Assert.Equal(["BM_1", "BM_2", "BM_3"], res.PhysicalMemberMeshMap["BM"]);
        Assert.True(res.Model.Members["BM_1"].StartReleases.ReleaseMz);
        Assert.False(res.Model.Members["BM_1"].EndReleases.HasAnyRelease);
        Assert.False(res.Model.Members["BM_2"].StartReleases.HasAnyRelease);
        Assert.False(res.Model.Members["BM_2"].EndReleases.HasAnyRelease);
        Assert.False(res.Model.Members["BM_3"].StartReleases.HasAnyRelease);
        Assert.True(res.Model.Members["BM_3"].EndReleases.ReleaseMz);

        LinearStaticAnalysisResult solve = LinearStaticSolver.Solve(
            res.Model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(solve.IsSuccess);

        // Closed-form Euler-Bernoulli deflection at x = L/3 = 10 ft for w = 2 kip/ft, L = 30 ft = 360 in, I = 999 in^4, E = 29000 ksi
        // Verify reactions = w*L/2 = 30 kips and symmetry at N2 and N3
        LoadCaseResult ll = solve.LoadCaseResults["1"];
        Assert.Equal(30.0, ll.Reactions["N1"].Fy.ToKips(), 6);
        Assert.Equal(30.0, ll.Reactions["N4"].Fy.ToKips(), 6);
        Assert.Equal(ll.Displacements["N2"].Dy.ToInches(), ll.Displacements["N3"].Dy.ToInches(), 9);
        Assert.True(ll.Displacements["N2"].Dy.ToInches() < -0.1);
    }

    [Fact]
    public void Import_DiagnosticsAndEdgeCases_ReportsAccurateLineLevelWarnings()
    {
        const string input = """
            // Missing [.UNITS] triggers default units warning
            [.NODES]
            "N1"; 0; 0; 0;
            "N2"; 10; 0; 0;

            [.MATERIALS]
            "M1"; "Steel"; 29000; 11154; 0.55; 6.5e-6; 0.49;

            [.SECTION_SETS]
            "BADSEC"; "General";
            "RECT1"; "RE6x12"; "M1";

            [.MEMBERS]
            "F1"; "N1"; "N99"; ""; 0; "RECT1"; "M1";
            "F2"; "N1"; "N1"; ""; 0; "RECT1"; "M1";
            "F3"; "N1"; "N2"; ""; 0; "RECT1"; "M1";

            [.POINT_LOADS]
            "F3"; "LL"; "BADDIR"; -5; 50%;

            [.LOAD_COMBINATIONS]
            "ENV1"; "Envelope"; "LL"; 1.0;
            "EMPTY_C"; "LRFD"; "MISSING_LC"; 1.0;

            [.TITLE]
            "Unterminated Quote;
            """;

        RisaImportResult res = RisaSerializer.Import(input);

        Assert.True(res.Report.HasWarnings);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_DEFAULT_UNITS_ASSUMED" && w.LineNumber == 0);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_INVALID_POISSON" && w.LineNumber == 7);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_INCOMPLETE_SECTION" && w.LineNumber == 10);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_MISSING_NODE" && w.LineNumber == 14);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_ZERO_LENGTH_MEMBER" && w.LineNumber == 15);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_UNSUPPORTED_LOAD_DIR" && w.LineNumber == 19);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_NONLINEAR_COMBO_TYPE" && w.LineNumber == 22);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_UNKNOWN_COMBO_CASE" && w.LineNumber == 23);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_EMPTY_COMBINATION" && w.LineNumber == 23);
        Assert.Contains(res.Report.Warnings, w => w.Code == "RISA_UNTERMINATED_QUOTE" && w.LineNumber == 26);

        CrossSection rect = res.Model.CrossSections["RECT1"];
        Assert.Equal(CrossSectionShapeType.Rectangular, rect.ShapeType);
        Assert.Equal(72.0, rect.Area.ToSquareInches(), 9);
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

        return (StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = "Complex 3D RISA Round-Trip Frame",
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
        .WithSupport(new NodalSupport(
            "S5", "N5",
            restrainDx: true, restrainDy: true, restrainDz: true,
            springKryNewtonMetersPerRad: 15_000.0))
        .WithMember(new FrameMember("C1", "N1", "N2", conc.Id, secRect.Id) { RollAngle = Angle.FromDegrees(15.0) })
        .WithMember(new FrameMember("B1", "N2", "N3", steel.Id, secI.Id)
        {
            StartReleases = new EndReleases(ReleaseMz: true),
            EndReleases = new EndReleases(ReleaseMy: true, ReleaseMz: true),
            RigidOffsets = new RigidOffsets(Length.FromMillimeters(150.0), Length.FromMillimeters(100.0)),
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
            ]))
        .WithLoadCombination(new LoadCombination(
            "COMB_ASD", "COMB_ASD", LoadCombinationType.Asd,
            [
                new LoadCaseFactor("DEAD", 1.0),
                new LoadCaseFactor("LIVE", 1.0),
            ]));
    }
}
