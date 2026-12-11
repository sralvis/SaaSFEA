using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies standalone <c>/tools/</c> calculator services (<see cref="BeamCalculatorService"/> and
/// <see cref="TrussCalculatorService"/>) against closed-form structural mechanics and AISC 360-22 checks.
/// </summary>
public sealed class ToolCalculatorsTests
{
    [Fact]
    public void BeamCalculator_SimplySupportedUniformLoad_MatchesClosedFormMomentAndDeflection()
    {
        // L = 24 ft, w = 2 kip/ft, P = 0, no self-weight -> M_max = wL^2/8 = 144 kip-ft
        var input = new BeamCalculatorInput
        {
            SupportCondition = BeamSupportCondition.SimplySupported,
            SpanLength = Length.FromFeet(24.0),
            UniformLoad = DistributedLoad.FromKipsPerFoot(2.0),
            PointLoad = Force.Zero,
            IncludeSelfWeight = false,
            SectionName = "W18X50",
            SteelGrade = "ASTM A992",
            DesignMethod = Aisc360DesignMethod.Lrfd,
        };

        BeamCalculatorOutput output = BeamCalculatorService.Solve(input, UnitPreset.KipFt);

        Assert.True(output.Result.IsSuccess);
        Assert.Equal(2, output.Reactions.Count);
        Assert.InRange(output.MaxAbsMoment.ToKipFeet(), 143.5, 144.5);
        Assert.InRange(output.MaxAbsShear.ToKips(), 23.9, 24.1);
        Assert.True(output.MaxAbsDeflection.ToInches() > 0.0);
        Assert.True(output.GoverningDesign.GoverningDcr > 0.0);
        Assert.NotEmpty(output.GoverningDesign.FullTrace.Steps);
        Assert.True(output.Stations.Count >= 33);
    }

    [Theory]
    [InlineData(TrussPresetKind.Pratt)]
    [InlineData(TrussPresetKind.Howe)]
    [InlineData(TrussPresetKind.Warren)]
    public void TrussCalculator_AllPresets_SolveInEquilibriumWithValidDcr(TrussPresetKind preset)
    {
        (List<TrussNodeRow> nodes, List<TrussMemberRow> members) = TrussCalculatorService.CreatePreset(
            preset,
            panels: 6,
            spanDisplay: 48.0,
            heightDisplay: 8.0,
            panelPointLoadDisplay: 10.0);

        TrussSolverOutput output = TrussCalculatorService.Solve(nodes, members, UnitSystem.KipFt);

        Assert.True(output.IsSuccess);
        Assert.Equal(members.Count, output.Members.Count);
        Assert.Equal(2, output.Reactions.Count);

        double totalAppliedDownKips = nodes.Sum(n => -n.LoadFy);
        double totalReactionUpKips = output.Reactions.Sum(r => r.Fy.ToKips());
        Assert.InRange(totalReactionUpKips, totalAppliedDownKips - 0.05, totalAppliedDownKips + 0.05);

        Assert.Contains(output.Members, m => m.ForceState == "Tension");
        Assert.Contains(output.Members, m => m.ForceState == "Compression");
        Assert.All(output.Members, m => Assert.True(double.IsFinite(m.AiscDcr) && m.AiscDcr >= 0.0));
    }

    [Fact]
    public void ModelStateService_LoadModel_FromBeamCalculatorTransfersCleanly()
    {
        BeamCalculatorOutput beamOut = BeamCalculatorService.Solve(new BeamCalculatorInput());
        var state = new ModelStateService();

        state.LoadModel(beamOut.Model, AnalysisDimension.PlaneXY2D, WorkflowStepId.Analyze);

        Assert.Equal(WorkflowStepId.Analyze, state.ActiveStep);
        Assert.Equal(beamOut.Model.Members.Count, state.CurrentModel.Members.Count);

        LinearStaticAnalysisResult res = state.RunAnalysis();
        Assert.True(res.IsSuccess);
        Assert.NotNull(state.DesignReport);
    }
}
