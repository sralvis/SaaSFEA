using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Design;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies Phase 7 ACI 318-19 concrete design wiring in <see cref="MemberDesignService"/>,
/// per-member reinforcement overrides, two-way slab Wood-Armer and §22.6 punching shear integration,
/// and interactive SVG/report rendering for <see cref="ConcretePmDiagram"/>,
/// <see cref="ConcreteSectionSvg"/>, and <see cref="DesignPanel"/>.
/// </summary>
public sealed class Aci318WebIntegrationTests
{
    private sealed class StubJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);
    }

    [Fact]
    public void MemberDesignService_ConcreteBeam_WiresAutoRebarSizingTorsionAndCrackedDeflection()
    {
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-C4");
        CrossSection beamSec = CrossSection.CreateRectangular(
            "SEC-B12X24", "12X24",
            Length.FromInches(12.0), Length.FromInches(24.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithCrossSection(beamSec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(24.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Pinned("SUP1", "N1"))
            .WithSupport(NodalSupport.RollerY("SUP2", "N2"))
            .WithMember(new FrameMember("B1", "N1", "N2", concrete.Id, beamSec.Id))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL-D", "DL", "B1", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.0)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL-L", "LL", "B1", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.5)))
            .WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: false);

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
        });
        Assert.True(analysis.IsSuccess);

        ModelDesignReport report = MemberDesignService.EvaluateModel(model, analysis, DesignCheckSettings.Default);
        MemberDesignSummary summary = report.MemberResults["B1"];

        Assert.True(summary.IsEvaluated);
        Assert.Equal(DesignCodeFamily.Aci318Beam, summary.CodeFamily);
        Assert.NotNull(summary.GoverningConcreteBeamDetail);

        ConcreteBeamComboDetail detail = summary.GoverningConcreteBeamDetail!;
        Assert.NotNull(detail.SizingResult);
        Assert.True(detail.SizingResult!.IsDesignValid);
        Assert.NotNull(detail.EffectiveTensionLayout);
        Assert.True(detail.EffectiveTensionLayout!.BarCount >= 2);
        Assert.Contains("#", detail.EffectiveTensionLayout.ShortCallout, StringComparison.Ordinal);

        // §22.7 Torsion check populated
        Assert.NotNull(detail.TorsionResult);
        Assert.True(detail.TorsionResult!.ThresholdTorsionTth.NewtonMeters > 0.0);

        // §24.2 Cracked Deflection populated from DL and LL load cases
        Assert.NotNull(detail.DeflectionResult);
        Assert.True(detail.DeflectionResult!.CrackingMomentMcr.NewtonMeters > 0.0);
        Assert.True(detail.DeflectionResult.ImmediateLiveDeflection.Meters > 0.0);
        Assert.True(detail.DeflectionResult.LongTermMultiplierLambdaDelta > 0.0);
        Assert.True(detail.DeflectionResult.TotalPostAttachmentDeflection.Meters > detail.DeflectionResult.ImmediateLiveDeflection.Meters);
    }

    [Fact]
    public void MemberDesignService_ConcreteColumn_WiresBiaxialPmSlendernessAndCurveExport()
    {
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-C4");
        CrossSection colSec = CrossSection.CreateRectangular(
            "SEC-C12X12", "12X12",
            Length.FromInches(12.0), Length.FromInches(12.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithCrossSection(colSec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromFeet(22.0), Length.Zero))
            .WithSupport(NodalSupport.Fixed("SUP1", "N1"))
            .WithMember(new FrameMember("C1", "N1", "N2", concrete.Id, colSec.Id))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithNodalLoad(new NodalLoad(
                "NL1", "DL", "N2",
                fx: Force.FromKips(3.0),
                fy: Force.FromKips(-220.0),
                fz: Force.FromKips(2.0)))
            .WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: false);

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.Space3D,
        });
        Assert.True(analysis.IsSuccess);

        ModelDesignReport report = MemberDesignService.EvaluateModel(model, analysis, DesignCheckSettings.Default);
        MemberDesignSummary summary = report.MemberResults["C1"];

        Assert.True(summary.IsEvaluated);
        Assert.Equal(DesignCodeFamily.Aci318Column, summary.CodeFamily);
        Assert.NotNull(summary.GoverningConcreteColumnDetail);

        ConcreteColumnComboDetail detail = summary.GoverningConcreteColumnDetail!;
        Aci318BiaxialColumnResult biaxial = detail.BiaxialResult;
        Assert.True(biaxial.MaxDesignAxialStrength.ToKips() > 0.0);
        Assert.True(biaxial.CurveX.Points.Count >= 10);
        Assert.True(biaxial.CurveY.Points.Count >= 10);
        Assert.True(biaxial.SlendernessX.IsSlender);
        Assert.True(biaxial.SlendernessX.MomentMagnifierDeltaNs > 1.0);
        Assert.True(biaxial.LoadContour.DemandCapacityRatio > 0.0);
    }

    [Fact]
    public void MemberDesignService_PerMemberConcreteOverrides_ApplyManualRebarAndSlendernessToggle()
    {
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-C4");
        CrossSection sec = CrossSection.CreateRectangular("SEC-14X22", "14X22", Length.FromInches(14.0), Length.FromInches(22.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(20.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.Zero, Length.FromFeet(16.0), Length.Zero))
            .WithSupport(NodalSupport.Fixed("SUP1", "N1"))
            .WithSupport(NodalSupport.Pinned("SUP2", "N2"))
            .WithMember(new FrameMember("B1", "N1", "N2", concrete.Id, sec.Id))
            .WithMember(new FrameMember("C1", "N1", "N3", concrete.Id, sec.Id))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL1", "DL", "B1", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.5)))
            .WithNodalLoad(new NodalLoad("NL1", "DL", "N3", fx: Force.FromKips(2.5), fy: Force.FromKips(-120.0)))
            .WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: false);

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
        });
        Assert.True(analysis.IsSuccess);

        DesignCheckSettings settings = DesignCheckSettings.Default with
        {
            ConcreteMemberOverrides = DesignCheckSettings.Default.ConcreteMemberOverrides
                .SetItem("B1", new ConcreteMemberRebarOverride
                {
                    AutoSizeRebar = false,
                    TensionBarNumber = 9,
                    TensionBarCount = 4,
                    CompressionBarNumber = 6,
                    CompressionBarCount = 2,
                    StirrupBarNumber = 4,
                    StirrupSpacingMeters = Length.FromInches(6.0).Meters,
                    TorsionType = Aci318TorsionType.Compatibility,
                })
                .SetItem("C1", new ConcreteMemberRebarOverride
                {
                    ConfinementOverride = Aci318ConfinementType.Spiral,
                    ColumnBarNumber = 9,
                    ColumnBarsAlongX = 4,
                    ColumnBarsAlongY = 4,
                    EnableSlenderness = false,
                }),
        };

        ModelDesignReport report = MemberDesignService.EvaluateModel(model, analysis, settings);

        MemberDesignSummary beam = report.MemberResults["B1"];
        Assert.True(beam.HasConcreteOverride);
        Assert.NotNull(beam.GoverningConcreteBeamDetail);
        Assert.Null(beam.GoverningConcreteBeamDetail!.SizingResult);
        Assert.Equal("4-#9", beam.GoverningConcreteBeamDetail.EffectiveTensionLayout!.ShortCallout);
        Assert.Equal("2-#6", beam.GoverningConcreteBeamDetail.EffectiveCompressionLayout!.ShortCallout);
        Assert.Equal("#4", beam.GoverningConcreteBeamDetail.StirrupBar.Designation);

        MemberDesignSummary col = report.MemberResults["C1"];
        Assert.True(col.HasConcreteOverride);
        Assert.NotNull(col.GoverningConcreteColumnDetail);
        Assert.Equal(Aci318ConfinementType.Spiral, col.GoverningConcreteColumnDetail!.Parameters.ConfinementType);
        Assert.Equal(12, col.GoverningConcreteColumnDetail.Parameters.Bars.Count);
        Assert.Equal(1.0, col.GoverningConcreteColumnDetail.BiaxialResult.SlendernessX.MomentMagnifierDeltaNs, 6);
    }

    [Fact]
    public void MemberDesignService_ConcreteSlabAndColumns_EvaluatesWoodArmerAndPunchingShear()
    {
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-C4");
        CrossSection colSec = CrossSection.CreateRectangular("SEC-C16X16", "16X16", Length.FromInches(16.0), Length.FromInches(16.0));

        StructuralModel baseModel = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithCrossSection(colSec)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXZ(
            baseModel: baseModel,
            originX: Length.Zero,
            originZ: Length.Zero,
            elevationY: Length.FromFeet(12.0),
            spanX: Length.FromFeet(20.0),
            spanZ: Length.FromFeet(20.0),
            divisionsX: 2,
            divisionsZ: 2,
            materialId: concrete.Id,
            thickness: Length.FromInches(9.0),
            elementType: ShellElementType.MindlinQuad4,
            behavior: ShellBehavior.Shell,
            idPrefix: "S");

        StructuralModel model = mesh.Model;

        // Place concrete columns at the 4 corners and center node
        string centerNodeId = mesh.NodeGrid[1, 1];
        string edgeNodeId = mesh.NodeGrid[1, 0];
        foreach (string colTopNodeId in new[] { mesh.NodeGrid[0, 0], mesh.NodeGrid[2, 0], mesh.NodeGrid[0, 2], mesh.NodeGrid[2, 2], centerNodeId })
        {
            StructuralNode topNode = model.Nodes[colTopNodeId];
            string baseNodeId = $"BASE_{colTopNodeId}";
            model = model
                .WithNode(new StructuralNode(baseNodeId, topNode.X, Length.Zero, topNode.Z))
                .WithSupport(NodalSupport.Fixed($"SUP_{baseNodeId}", baseNodeId))
                .WithMember(new FrameMember($"COL_{colTopNodeId}", baseNodeId, colTopNodeId, concrete.Id, colSec.Id));
        }

        foreach (string sid in mesh.ShellIds)
        {
            model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                $"DL_{sid}", "DL", sid, AreaLoadDirection.GlobalY, Stress.FromPsf(-120.0)));
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: false);

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.Space3D,
        });
        Assert.True(analysis.IsSuccess);

        ModelDesignReport report = MemberDesignService.EvaluateModel(model, analysis, DesignCheckSettings.Default);

        Assert.Equal(4, report.SlabEvaluatedCount);
        Assert.All(report.SlabResults, s =>
        {
            Assert.NotNull(s.Result);
            Assert.NotEmpty(s.Result.Trace.Steps);
        });

        Assert.Equal(5, report.PunchingEvaluatedCount);
        PunchingShearDesignSummary centerPunch = report.PunchingShearResults.Single(p => p.JointNodeId == centerNodeId);
        Assert.Equal(Aci318ColumnLocation.Interior, centerPunch.Parameters.ColumnLocation);
        Assert.True(centerPunch.Demands.FactoredShear.ToKips() > 0.0);
        Assert.True(centerPunch.Result.CriticalPerimeterB0.ToInches() > 0.0);

        PunchingShearDesignSummary? edgeCheck = MemberDesignService.EvaluatePunchingShearAtNode(
            model,
            analysis,
            edgeNodeId,
            Aci318ColumnLocation.Edge,
            Length.FromInches(18.0),
            Length.FromInches(18.0),
            applySizeEffectOverride: true);
        Assert.NotNull(edgeCheck);
        Assert.Equal(Aci318ColumnLocation.Edge, edgeCheck!.Parameters.ColumnLocation);
    }

    [Fact]
    public async Task ConcreteSvgComponentsAndReport_RenderExpectedSvgAndBlankSignoffLines()
    {
        var state = new ModelStateService();
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-C4");
        CrossSection sec = CrossSection.CreateRectangular("SEC-14X22", "14X22", Length.FromInches(14.0), Length.FromInches(22.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromFeet(16.0), Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromFeet(20.0), Length.FromFeet(16.0), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromFeet(20.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Fixed("SUP1", "N1"))
            .WithSupport(NodalSupport.Fixed("SUP4", "N4"))
            .WithMember(new FrameMember("C1", "N1", "N2", concrete.Id, sec.Id))
            .WithMember(new FrameMember("B1", "N2", "N3", concrete.Id, sec.Id))
            .WithMember(new FrameMember("C2", "N4", "N3", concrete.Id, sec.Id))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL1", "DL", "B1", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.5)))
            .WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: false);

        state.LoadModel(model, AnalysisDimension.PlaneXY2D, WorkflowStepId.Design);
        LinearStaticAnalysisResult res = state.RunAnalysis();
        Assert.True(res.IsSuccess);
        ModelDesignReport report = state.DesignReport!;

        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddSingleton<IJSRuntime>(new StubJsRuntime());
        ServiceProvider provider = services.BuildServiceProvider();

        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        ConcreteColumnComboDetail colDet = report.MemberResults["C1"].GoverningConcreteColumnDetail!;
        ConcreteBeamComboDetail beamDet = report.MemberResults["B1"].GoverningConcreteBeamDetail!;

        string pmHtml = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ConcretePmDiagram.CurveX)] = colDet.BiaxialResult.CurveX,
                [nameof(ConcretePmDiagram.CurveY)] = colDet.BiaxialResult.CurveY,
                [nameof(ConcretePmDiagram.Units)] = state.ActiveUnits,
            });
            var output = await renderer.RenderComponentAsync<ConcretePmDiagram>(parameters);
            return output.ToHtmlString();
        });

        string decodedPmHtml = System.Net.WebUtility.HtmlDecode(pmHtml);
        Assert.Contains("<svg", decodedPmHtml, StringComparison.Ordinal);
        Assert.Contains("var(--ez-accent)", decodedPmHtml, StringComparison.Ordinal);
        Assert.Contains("φPn,max", decodedPmHtml, StringComparison.Ordinal);

        string secHtml = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ConcreteSectionSvg.WidthMeters)] = beamDet.Parameters.WebWidth.Meters,
                [nameof(ConcreteSectionSvg.DepthMeters)] = beamDet.Parameters.OverallDepth.Meters,
                [nameof(ConcreteSectionSvg.ClearCoverMeters)] = beamDet.ClearCover.Meters,
                [nameof(ConcreteSectionSvg.StirrupBar)] = beamDet.StirrupBar,
                [nameof(ConcreteSectionSvg.TensionLayout)] = beamDet.EffectiveTensionLayout,
                [nameof(ConcreteSectionSvg.NeutralAxisDepthMeters)] = beamDet.BeamResult.Flexure.NeutralAxisDepth.Meters,
                [nameof(ConcreteSectionSvg.StressBlockDepthMeters)] = beamDet.BeamResult.Flexure.CompressionBlockDepth.Meters,
                [nameof(ConcreteSectionSvg.Units)] = state.ActiveUnits,
            });
            var output = await renderer.RenderComponentAsync<ConcreteSectionSvg>(parameters);
            return output.ToHtmlString();
        });

        Assert.Contains("<svg", secHtml, StringComparison.Ordinal);
        Assert.Contains("N.A. c=", secHtml, StringComparison.Ordinal);
        Assert.Contains("a=", secHtml, StringComparison.Ordinal);
        Assert.Contains("var(--ez-warning)", secHtml, StringComparison.Ordinal);

        string colSecHtml = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ConcreteSectionSvg.WidthMeters)] = colDet.Parameters.WidthX.Meters,
                [nameof(ConcreteSectionSvg.DepthMeters)] = colDet.Parameters.DepthY.Meters,
                [nameof(ConcreteSectionSvg.ClearCoverMeters)] = colDet.ClearCover.Meters,
                [nameof(ConcreteSectionSvg.StirrupBar)] = colDet.TieBar,
                [nameof(ConcreteSectionSvg.ColumnBars)] = colDet.Parameters.Bars,
                [nameof(ConcreteSectionSvg.ColumnBarDiameterMeters)] = colDet.LongitudinalBar.Diameter.Meters,
                [nameof(ConcreteSectionSvg.NeutralAxisDepthMeters)] = colDet.BiaxialResult.CurveX.BalancedPoint.NeutralAxisDepth?.Meters,
                [nameof(ConcreteSectionSvg.StressBlockDepthMeters)] = colDet.BiaxialResult.CurveX.BalancedPoint.NeutralAxisDepth?.Meters * colDet.BiaxialResult.Beta1,
                [nameof(ConcreteSectionSvg.Units)] = state.ActiveUnits,
            });
            var output = await renderer.RenderComponentAsync<ConcreteSectionSvg>(parameters);
            return output.ToHtmlString();
        });

        Assert.Contains("<svg", colSecHtml, StringComparison.Ordinal);
        Assert.Contains("<circle", colSecHtml, StringComparison.Ordinal);

        state.SelectMember("B1");
        string calcSheetHtml = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(DesignPanel.ActiveSubTab)] = DesignPanel.DesignSubTab.CalcSheet,
            });
            var output = await renderer.RenderComponentAsync<DesignPanel>(parameters);
            return output.ToHtmlString();
        });

        Assert.Contains("Per-Member Concrete Reinforcement", calcSheetHtml, StringComparison.Ordinal);
        Assert.Contains("Auto-Size ASTM Rebar", calcSheetHtml, StringComparison.Ordinal);
        Assert.Contains("Torsion Type", calcSheetHtml, StringComparison.Ordinal);
        Assert.Contains("Deflection Support", calcSheetHtml, StringComparison.Ordinal);

        string reportHtml = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(DesignPanel.ActiveSubTab)] = DesignPanel.DesignSubTab.Report,
            });
            var output = await renderer.RenderComponentAsync<DesignPanel>(parameters);
            return output.ToHtmlString();
        });

        Assert.Contains("Author: _______________", reportHtml, StringComparison.Ordinal);
        Assert.Contains("Checked By: _______________", reportHtml, StringComparison.Ordinal);
        Assert.Contains("ACI 318-19 Concrete Reinforcement", reportHtml, StringComparison.Ordinal);
        Assert.Contains("<svg", reportHtml, StringComparison.Ordinal);
    }
}
