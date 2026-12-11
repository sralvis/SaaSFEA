using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Viewport;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies grid/node snapping and atomic undoable interactive node/member drawing in
/// <see cref="ViewportInteractiveMutator"/>.
/// </summary>
public sealed class ViewportInteractiveMutatorTests
{
    [Fact]
    public void SnapPoint_PrioritizesExistingNodes_AndLocksZIn2DMode()
    {
        StructuralModel model = StructuralModel.Empty
            .WithNode(new StructuralNode("N1", Length.FromMeters(3.0), Length.FromMeters(4.0), Length.FromMeters(2.0)));

        // Close to existing node -> snaps directly to N1 (with z=0 enforced in 2D)
        ViewportSnapResult nearNode = ViewportInteractiveMutator.SnapPoint(
            model,
            AnalysisDimension.PlaneXY2D,
            rawXMeters: 3.1,
            rawYMeters: 3.9,
            rawZMeters: 5.0,
            gridSpacingMeters: 1.0,
            snapToGrid: true,
            nodeSnapRadiusMeters: 0.25);

        Assert.Equal("N1", nearNode.SnappedNodeId);
        Assert.Equal(3.0, nearNode.XMeters, 6);
        Assert.Equal(4.0, nearNode.YMeters, 6);
        Assert.Equal(0.0, nearNode.ZMeters, 6);

        // Far from existing nodes -> snaps to nearest grid intersection
        ViewportSnapResult gridSnap = ViewportInteractiveMutator.SnapPoint(
            model,
            AnalysisDimension.Space3D,
            rawXMeters: 7.4,
            rawYMeters: 2.6,
            rawZMeters: -1.4,
            gridSpacingMeters: 1.0,
            snapToGrid: true,
            nodeSnapRadiusMeters: 0.25);

        Assert.Null(gridSnap.SnappedNodeId);
        Assert.Equal(7.0, gridSnap.XMeters, 6);
        Assert.Equal(3.0, gridSnap.YMeters, 6);
        Assert.Equal(-1.0, gridSnap.ZMeters, 6);
    }

    [Fact]
    public void CreateMemberCommand_OnBlankWorkspace_CreatesNodesDefaultsAndMemberInOneUndoStep()
    {
        var state = new ModelStateService();
        Assert.Empty(state.CurrentModel.Nodes);
        Assert.Empty(state.CurrentModel.Members);

        ViewportDrawResult draw = ViewportInteractiveMutator.CreateMemberCommand(
            state.CurrentModel,
            state.Dimension,
            startNodeId: null,
            startXMeters: 0.0,
            startYMeters: 0.0,
            startZMeters: 3.0, // should flatten to 0 in default 2D mode
            endNodeId: null,
            endXMeters: 6.0,
            endYMeters: 0.0,
            endZMeters: 3.0,
            memberType: FrameMemberType.Truss);

        Assert.NotNull(draw.Command);
        Assert.Equal("M1", draw.PrimaryId);
        Assert.Equal("N2", draw.EndNodeId);

        state.ExecuteCommand(draw.Command!);

        Assert.Equal(2, state.CurrentModel.Nodes.Count);
        Assert.Single(state.CurrentModel.Members);
        Assert.NotEmpty(state.CurrentModel.Materials);
        Assert.NotEmpty(state.CurrentModel.CrossSections);
        Assert.Equal(0.0, state.CurrentModel.Nodes["N1"].Z.Meters, 8);
        Assert.Equal(FrameMemberType.Truss, state.CurrentModel.Members["M1"].MemberType);

        // Single Undo reverts entire draw operation cleanly
        Assert.True(state.Undo());
        Assert.Empty(state.CurrentModel.Nodes);
        Assert.Empty(state.CurrentModel.Members);
    }

    [Fact]
    public void CreateMemberCommand_RejectsZeroLengthOrIdenticalNode()
    {
        StructuralModel model = StructuralModel.Empty
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero));

        ViewportDrawResult sameNode = ViewportInteractiveMutator.CreateMemberCommand(
            model, AnalysisDimension.PlaneXY2D, "N1", 0, 0, 0, "N1", 0, 0, 0);
        Assert.Null(sameNode.Command);

        ViewportDrawResult coincident = ViewportInteractiveMutator.CreateMemberCommand(
            model, AnalysisDimension.PlaneXY2D, null, 2.0, 3.0, 0, null, 2.0, 3.0, 0);
        Assert.Null(coincident.Command);
    }
}
