using System.Buffers.Binary;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Viewport;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies Step 10 multi-code member design evaluation (<see cref="MemberDesignService"/>),
/// <see cref="ModelStateService"/> integration, and Three.js DCR overlay buffer packing.
/// </summary>
public sealed class MemberDesignServiceTests
{
    [Fact]
    public void ModelStateService_RunAnalysis_PopulatesDesignReportAndWorkflowBadge()
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.PortalFrame2D,
            BaysX = 1,
            StoriesY = 1,
            UnitPreset = UnitPreset.KipFt,
        });

        LinearStaticAnalysisResult analysis = state.RunAnalysis();
        Assert.True(analysis.IsSuccess);
        Assert.NotNull(state.DesignReport);
        Assert.Equal(3, state.DesignReport!.EvaluatedCount);
        Assert.True(state.DesignReport.MaxDcr > 0.0);
        Assert.False(string.IsNullOrEmpty(state.DesignReport.PeakMemberId));

        // Navigating to Step 10 auto-enables the 3D DCR viewport overlay when evaluated results exist.
        Assert.False(state.ShowDesignDcrOverlay);
        state.SetActiveStep(WorkflowStepId.Design);
        Assert.True(state.ShowDesignDcrOverlay);

        (StepBadgeStatus badge, string text) = state.GetStepBadge(WorkflowStepId.Design);
        Assert.NotEqual(StepBadgeStatus.Pending, badge);
        Assert.NotEmpty(text);

        // Switching steel method to ASD filters to ASD load combinations and updates DCRs.
        state.UpdateDesignSettings(state.DesignSettings with { SteelMethod = Aisc360DesignMethod.Asd });
        Assert.All(state.DesignReport!.OrderedSummaries, s =>
        {
            Assert.True(s.IsEvaluated);
            Assert.Equal("ASD", s.MethodLabel);
            Assert.StartsWith("ASD-", s.GoverningComboId, StringComparison.Ordinal);
            Assert.NotEmpty(s.GoverningTrace.Steps);
            Assert.True(s.AllComboChecks.Count > 0);
        });
    }

    [Fact]
    public void EvaluateModel_AllSupportedDesignCodesAndUnsupportedMaterial_ProducesAccurateResults()
    {
        Material steel = MaterialPresets.SteelA992("MAT-STEEL");
        Material concrete = MaterialPresets.Concrete4000Psi("MAT-CONC");
        Material wood = MaterialPresets.WoodDouglasFirLarch("MAT-WOOD");
        Material coldFormed = MaterialPresets.ColdFormedSteel50Ksi("MAT-CFS");
        Material aluminum = MaterialPresets.Aluminum6061T6("MAT-ALUM");

        CrossSection secSteel = CrossSection.CreateIShape(
            "SEC-W", "W14X68",
            Length.FromInches(14.0), Length.FromInches(10.0), Length.FromInches(0.72), Length.FromInches(0.415));
        CrossSection secRect = CrossSection.CreateRectangular(
            "SEC-R", "12X20",
            Length.FromInches(12.0), Length.FromInches(20.0));
        CrossSection secWood = CrossSection.CreateRectangular(
            "SEC-WOD", "4X12",
            Length.FromInches(3.5), Length.FromInches(11.25));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithMaterial(concrete)
            .WithMaterial(wood)
            .WithMaterial(coldFormed)
            .WithMaterial(aluminum)
            .WithCrossSection(secSteel)
            .WithCrossSection(secRect)
            .WithCrossSection(secWood)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(12.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromFeet(12.0), Length.FromFeet(12.0), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromFeet(24.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N5", Length.FromFeet(36.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N6", Length.FromFeet(48.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Fixed("SUP1", "N1"))
            .WithSupport(NodalSupport.Pinned("SUP2", "N2"))
            .WithSupport(NodalSupport.RollerY("SUP4", "N4"))
            .WithSupport(NodalSupport.RollerY("SUP5", "N5"))
            .WithSupport(NodalSupport.RollerY("SUP6", "N6"))
            .WithMember(new FrameMember("M_STEEL", "N1", "N2", steel.Id, secSteel.Id))
            .WithMember(new FrameMember("M_CONC_COL", "N2", "N3", concrete.Id, secRect.Id))
            .WithMember(new FrameMember("M_CONC_BEAM", "N2", "N4", concrete.Id, secRect.Id))
            .WithMember(new FrameMember("M_WOOD", "N4", "N5", wood.Id, secWood.Id))
            .WithMember(new FrameMember("M_CFS", "N5", "N6", coldFormed.Id, secSteel.Id))
            .WithMember(new FrameMember("M_ALUM", "N1", "N4", aluminum.Id, secSteel.Id))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithNodalLoad(new NodalLoad("NL1", "DL", "N3", fx: Force.FromKips(2.0), fy: Force.FromKips(-25.0)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL1", "DL", "M_CONC_BEAM", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.5)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "UDL2", "DL", "M_WOOD", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-0.4)))
            .WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true);

        LinearStaticAnalysisResult res = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
        });
        Assert.True(res.IsSuccess);

        ModelDesignReport report = MemberDesignService.EvaluateModel(model, res, DesignCheckSettings.Default);

        Assert.Equal(5, report.EvaluatedCount);
        Assert.Equal(DesignCodeFamily.Aisc360, report.MemberResults["M_STEEL"].CodeFamily);
        Assert.Equal(DesignCodeFamily.Aci318Column, report.MemberResults["M_CONC_COL"].CodeFamily);
        Assert.Equal(DesignCodeFamily.Aci318Beam, report.MemberResults["M_CONC_BEAM"].CodeFamily);
        Assert.Equal(DesignCodeFamily.AwcNds, report.MemberResults["M_WOOD"].CodeFamily);
        Assert.Equal(DesignCodeFamily.AisiS100, report.MemberResults["M_CFS"].CodeFamily);

        MemberDesignSummary alum = report.MemberResults["M_ALUM"];
        Assert.False(alum.IsEvaluated);
        Assert.Equal(DesignCodeFamily.Unsupported, alum.CodeFamily);
        Assert.False(string.IsNullOrWhiteSpace(alum.DiagnosticNote));
    }

    [Fact]
    public void ViewportSceneBuilder_WithDcrOverlay_PacksMemberDcrBufferAndLegend()
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.Truss2D,
            BaysX = 4,
            UnitPreset = UnitPreset.KipFt,
        });

        LinearStaticAnalysisResult analysis = state.RunAnalysis();
        Assert.True(analysis.IsSuccess);
        state.SetActiveStep(WorkflowStepId.Design);

        ViewportScenePayload payload = ViewportSceneBuilder.Build(
            state.CurrentModel,
            state.Dimension,
            state.ActiveUnits,
            state.GetActiveResultCase(),
            new ViewportRenderOptions { ShowDesignDcrOverlay = true },
            designReport: state.DesignReport);

        Assert.True(payload.ShowDesignDcrOverlay);
        Assert.NotNull(payload.DcrLegend);
        Assert.Equal(payload.MemberIds.Length * sizeof(float), payload.MemberDcrBytes.Length);

        float[] dcrs = new float[payload.MemberIds.Length];
        for (int i = 0; i < dcrs.Length; i++)
        {
            dcrs[i] = BinaryPrimitives.ReadSingleLittleEndian(payload.MemberDcrBytes.AsSpan(i * sizeof(float), sizeof(float)));
            Assert.True(dcrs[i] >= 0f);
        }

        ViewportTransferPacket packet = payload.CreateTransferPacket();
        ViewportBufferLayout b = packet.Metadata.Buffers;
        int totalFloats =
            b.NodePositions.FloatCount +
            b.DeformedNodePositions.FloatCount +
            b.MemberFrames.FloatCount +
            b.DeformedSegments.FloatCount +
            b.DiagramTriPositions.FloatCount +
            b.DiagramTriSigns.FloatCount +
            b.DiagramOutline.FloatCount +
            b.DiagramOutlineSigns.FloatCount +
            b.ReactionArrows.FloatCount +
            b.LoadArrows.FloatCount +
            b.ShellTriPositions.FloatCount +
            b.ShellTriValues.FloatCount +
            b.ShellEdges.FloatCount +
            b.ModeNodeBase.FloatCount +
            b.ModeNodeDelta.FloatCount +
            b.ModeSegmentBase.FloatCount +
            b.ModeSegmentDelta.FloatCount +
            b.ModeShellBase.FloatCount +
            b.ModeShellDelta.FloatCount +
            b.MemberDcr.FloatCount;

        Assert.Equal(totalFloats * sizeof(float), packet.PackedFloatBytes.Length);
        Assert.Equal(payload.MemberIds.Length, b.MemberDcr.FloatCount);
    }
}
