using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Spreadsheets;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Components.Viewport;

/// <summary>
/// Result of snapping a 3D viewport pointer coordinate onto existing joints or the active coordinate grid.
/// </summary>
/// <param name="XMeters">Snapped global X coordinate in meters.</param>
/// <param name="YMeters">Snapped global Y coordinate in meters.</param>
/// <param name="ZMeters">Snapped global Z coordinate in meters (<c>0</c> in 2D XY mode).</param>
/// <param name="SnappedNodeId">Existing node identifier if snapped directly to a joint, otherwise <c>null</c>.</param>
public readonly record struct ViewportSnapResult(
    double XMeters,
    double YMeters,
    double ZMeters,
    string? SnappedNodeId);

/// <summary>
/// Outcome of an interactive viewport node or member draw operation.
/// </summary>
/// <param name="Command">Reversible command to push onto <see cref="ModelStateService"/>, or <c>null</c> if no-op.</param>
/// <param name="PrimaryId">Created or selected primary entity identifier.</param>
/// <param name="EndNodeId">Resolved end node identifier for chaining consecutive member draws.</param>
public readonly record struct ViewportDrawResult(
    IModelCommand? Command,
    string? PrimaryId,
    string? EndNodeId);

/// <summary>
/// Provides unit-safe, undoable geometry snapping and interactive node/member drawing mutations
/// triggered from the Three.js WebGL viewport.
/// </summary>
public static class ViewportInteractiveMutator
{
    private const double CoincidentNodeToleranceMeters = 1e-4;

    /// <summary>
    /// Snaps raw world coordinates <paramref name="rawXMeters"/>, <paramref name="rawYMeters"/>,
    /// <paramref name="rawZMeters"/> to the nearest existing joint (within <paramref name="nodeSnapRadiusMeters"/>)
    /// or to the coordinate grid when <paramref name="snapToGrid"/> is enabled.
    /// </summary>
    public static ViewportSnapResult SnapPoint(
        StructuralModel model,
        AnalysisDimension dimension,
        double rawXMeters,
        double rawYMeters,
        double rawZMeters,
        double gridSpacingMeters,
        bool snapToGrid,
        double nodeSnapRadiusMeters = 0.25)
    {
        ArgumentNullException.ThrowIfNull(model);

        double z = dimension == AnalysisDimension.PlaneXY2D ? 0.0 : rawZMeters;
        if (!double.IsFinite(rawXMeters) || !double.IsFinite(rawYMeters) || !double.IsFinite(z))
        {
            return new ViewportSnapResult(0.0, 0.0, 0.0, null);
        }

        double bestDistSq = nodeSnapRadiusMeters > 0.0
            ? nodeSnapRadiusMeters * nodeSnapRadiusMeters
            : CoincidentNodeToleranceMeters * CoincidentNodeToleranceMeters;
        StructuralNode? bestNode = null;

        foreach (StructuralNode node in model.Nodes.Values)
        {
            double dx = node.X.Meters - rawXMeters;
            double dy = node.Y.Meters - rawYMeters;
            double dz = dimension == AnalysisDimension.PlaneXY2D ? 0.0 : (node.Z.Meters - z);
            double distSq = (dx * dx) + (dy * dy) + (dz * dz);
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                bestNode = node;
            }
        }

        if (bestNode is not null)
        {
            return new ViewportSnapResult(
                bestNode.X.Meters,
                bestNode.Y.Meters,
                dimension == AnalysisDimension.PlaneXY2D ? 0.0 : bestNode.Z.Meters,
                bestNode.Id);
        }

        double sx = rawXMeters;
        double sy = rawYMeters;
        double sz = z;

        if (snapToGrid && double.IsFinite(gridSpacingMeters) && gridSpacingMeters > 1e-6)
        {
            sx = SnapCoord(sx, gridSpacingMeters);
            sy = SnapCoord(sy, gridSpacingMeters);
            if (dimension == AnalysisDimension.Space3D)
            {
                sz = SnapCoord(sz, gridSpacingMeters);
            }
        }

        return new ViewportSnapResult(CleanZero(sx), CleanZero(sy), CleanZero(sz), null);
    }

    /// <summary>
    /// Creates an undoable command to insert a new structural node at the snapped location,
    /// or returns the existing node ID if a coincident joint already exists.
    /// </summary>
    public static ViewportDrawResult CreateNodeCommand(
        StructuralModel model,
        AnalysisDimension dimension,
        double xMeters,
        double yMeters,
        double zMeters,
        string? existingNodeId = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!string.IsNullOrWhiteSpace(existingNodeId) && model.Nodes.ContainsKey(existingNodeId))
        {
            return new ViewportDrawResult(null, existingNodeId, existingNodeId);
        }

        double z = dimension == AnalysisDimension.PlaneXY2D ? 0.0 : CleanZero(zMeters);
        double x = CleanZero(xMeters);
        double y = CleanZero(yMeters);

        string? coincident = FindCoincidentNodeId(model, x, y, z);
        if (coincident is not null)
        {
            return new ViewportDrawResult(null, coincident, coincident);
        }

        string id = SpreadsheetStructureMutator.GenerateNextId(model.Nodes.Keys, "N");
        var node = new StructuralNode(id, Length.FromMeters(x), Length.FromMeters(y), Length.FromMeters(z));
        return new ViewportDrawResult(ModelCommands.UpsertNode(node), id, id);
    }

    /// <summary>
    /// Creates an atomic undoable command that adds any missing start/end nodes, ensures default
    /// material and cross-section definitions exist, and inserts a new <see cref="FrameMember"/>.
    /// </summary>
    public static ViewportDrawResult CreateMemberCommand(
        StructuralModel model,
        AnalysisDimension dimension,
        string? startNodeId,
        double startXMeters,
        double startYMeters,
        double startZMeters,
        string? endNodeId,
        double endXMeters,
        double endYMeters,
        double endZMeters,
        FrameMemberType memberType = FrameMemberType.Frame)
    {
        ArgumentNullException.ThrowIfNull(model);

        double x1 = CleanZero(startXMeters);
        double y1 = CleanZero(startYMeters);
        double z1 = dimension == AnalysisDimension.PlaneXY2D ? 0.0 : CleanZero(startZMeters);

        double x2 = CleanZero(endXMeters);
        double y2 = CleanZero(endYMeters);
        double z2 = dimension == AnalysisDimension.PlaneXY2D ? 0.0 : CleanZero(endZMeters);

        string? resolvedStartId = ResolveExistingNode(model, startNodeId, x1, y1, z1);
        string? resolvedEndId = ResolveExistingNode(model, endNodeId, x2, y2, z2);

        if (resolvedStartId is not null && string.Equals(resolvedStartId, resolvedEndId, StringComparison.Ordinal))
        {
            return new ViewportDrawResult(null, null, resolvedEndId);
        }

        // Compute distance using existing node positions when matched.
        double px1 = resolvedStartId is not null ? model.Nodes[resolvedStartId].X.Meters : x1;
        double py1 = resolvedStartId is not null ? model.Nodes[resolvedStartId].Y.Meters : y1;
        double pz1 = resolvedStartId is not null ? model.Nodes[resolvedStartId].Z.Meters : z1;
        double px2 = resolvedEndId is not null ? model.Nodes[resolvedEndId].X.Meters : x2;
        double py2 = resolvedEndId is not null ? model.Nodes[resolvedEndId].Y.Meters : y2;
        double pz2 = resolvedEndId is not null ? model.Nodes[resolvedEndId].Z.Meters : z2;

        double dx = px2 - px1;
        double dy = py2 - py1;
        double dz = pz2 - pz1;
        double length = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        if (!double.IsFinite(length) || length <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            return new ViewportDrawResult(null, null, resolvedStartId);
        }

        var usedNodeIds = new HashSet<string>(model.Nodes.Keys, StringComparer.Ordinal);
        bool createStart = resolvedStartId is null;
        if (createStart)
        {
            resolvedStartId = SpreadsheetStructureMutator.GenerateNextId(usedNodeIds, "N");
            usedNodeIds.Add(resolvedStartId);
        }

        bool createEnd = resolvedEndId is null;
        if (createEnd)
        {
            resolvedEndId = SpreadsheetStructureMutator.GenerateNextId(usedNodeIds, "N");
            usedNodeIds.Add(resolvedEndId);
        }

        string memberId = SpreadsheetStructureMutator.GenerateNextId(model.Members.Keys, "M");
        string finalStartId = resolvedStartId!;
        string finalEndId = resolvedEndId!;

        var command = new SnapshotTransformCommand(
            $"Draw {memberType} member {memberId} ({finalStartId}→{finalEndId})",
            snapshot =>
            {
                StructuralModel next = snapshot.Model;
                if (createStart)
                {
                    next = next.WithNode(new StructuralNode(
                        finalStartId, Length.FromMeters(x1), Length.FromMeters(y1), Length.FromMeters(z1)));
                }

                if (createEnd)
                {
                    next = next.WithNode(new StructuralNode(
                        finalEndId, Length.FromMeters(x2), Length.FromMeters(y2), Length.FromMeters(z2)));
                }

                string matId = next.Materials.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "MAT-A992";
                if (!next.Materials.ContainsKey(matId))
                {
                    next = next.WithMaterial(MaterialPresets.SteelA992(matId));
                }

                string secId = next.CrossSections.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "SEC-W18X50";
                if (!next.CrossSections.ContainsKey(secId))
                {
                    next = next.WithCrossSection(CrossSection.CreateIShape(
                        secId,
                        "W18X50",
                        Length.FromInches(18.0),
                        Length.FromInches(7.50),
                        Length.FromInches(0.570),
                        Length.FromInches(0.355)));
                }

                var member = new FrameMember(memberId, finalStartId, finalEndId, matId, secId)
                {
                    MemberType = memberType,
                };
                next = next.WithMember(member);
                return snapshot with { Model = next };
            });

        return new ViewportDrawResult(command, memberId, finalEndId);
    }

    private static string? ResolveExistingNode(
        StructuralModel model,
        string? candidateId,
        double xMeters,
        double yMeters,
        double zMeters)
    {
        if (!string.IsNullOrWhiteSpace(candidateId) && model.Nodes.ContainsKey(candidateId))
        {
            return candidateId;
        }

        return FindCoincidentNodeId(model, xMeters, yMeters, zMeters);
    }

    private static string? FindCoincidentNodeId(StructuralModel model, double x, double y, double z)
    {
        foreach (StructuralNode node in model.Nodes.Values)
        {
            double dx = node.X.Meters - x;
            double dy = node.Y.Meters - y;
            double dz = node.Z.Meters - z;
            if ((dx * dx) + (dy * dy) + (dz * dz) <= CoincidentNodeToleranceMeters * CoincidentNodeToleranceMeters)
            {
                return node.Id;
            }
        }

        return null;
    }

    private static double SnapCoord(double value, double spacing) =>
        Math.Round(value / spacing, MidpointRounding.AwayFromZero) * spacing;

    private static double CleanZero(double v) => Math.Abs(v) < 1e-12 ? 0.0 : v;
}
