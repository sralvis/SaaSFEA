using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Represents a reversible mutation command operating on an immutable <see cref="StructuralModel"/> snapshot
/// and associated workspace state.
/// </summary>
public interface IModelCommand
{
    /// <summary>Gets a concise human-readable description of the command for Undo/Redo tooltips.</summary>
    string Description { get; }

    /// <summary>Applies the command to <paramref name="current"/> and returns the updated state.</summary>
    WorkspaceSnapshot Execute(WorkspaceSnapshot current);

    /// <summary>Reverts the command and returns the prior state.</summary>
    WorkspaceSnapshot Undo(WorkspaceSnapshot current);
}

/// <summary>
/// Represents an immutable point-in-time snapshot of the structural model and dimensional mode for undo/redo history.
/// </summary>
/// <param name="Model">The canonical SI <see cref="StructuralModel"/>.</param>
/// <param name="Dimension">The active analysis dimension (2D XY or 3D Space).</param>
public sealed record WorkspaceSnapshot(
    StructuralModel Model,
    AnalysisDimension Dimension);

/// <summary>
/// Reversible command that transforms a <see cref="WorkspaceSnapshot"/> while capturing the exact prior snapshot
/// for lossless O(1) undo/redo over immutable <see cref="StructuralModel"/> records.
/// </summary>
public sealed class SnapshotTransformCommand : IModelCommand
{
    private readonly Func<WorkspaceSnapshot, WorkspaceSnapshot> _transform;
    private WorkspaceSnapshot? _before;

    /// <summary>
    /// Initializes a new <see cref="SnapshotTransformCommand"/>.
    /// </summary>
    /// <param name="description">Concise action label shown in Undo/Redo tooltips.</param>
    /// <param name="transform">Pure transformation producing the next <see cref="WorkspaceSnapshot"/>.</param>
    public SnapshotTransformCommand(string description, Func<WorkspaceSnapshot, WorkspaceSnapshot> transform)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(transform);
        Description = description;
        _transform = transform;
    }

    /// <inheritdoc />
    public string Description { get; }

    /// <inheritdoc />
    public WorkspaceSnapshot Execute(WorkspaceSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);
        _before ??= current;
        return _transform(current);
    }

    /// <inheritdoc />
    public WorkspaceSnapshot Undo(WorkspaceSnapshot current) =>
        _before ?? throw new InvalidOperationException("Cannot undo a command that has not been executed.");
}

/// <summary>
/// Provides factory helpers for common reversible structural model commands.
/// </summary>
public static class ModelCommands
{
    /// <summary>Creates a command that updates project metadata (title, description, gravity).</summary>
    public static IModelCommand UpdateMetadata(StructuralModelMetadata metadata) =>
        new SnapshotTransformCommand(
            "Update project metadata",
            s => s with { Model = s.Model with { Metadata = metadata } });

    /// <summary>Creates a command that switches the preferred display unit preset on the model.</summary>
    public static IModelCommand SetUnitPreset(UnitPreset preset) =>
        new SnapshotTransformCommand(
            $"Switch units to {UnitSystem.FromPreset(preset).Name}",
            s => s with
            {
                Model = s.Model with
                {
                    Metadata = s.Model.Metadata with { DisplayUnitPreset = preset },
                },
            });

    /// <summary>Creates a command that toggles between 2D XY Plane and 3D Space analysis modes.</summary>
    public static IModelCommand SetDimension(AnalysisDimension dimension) =>
        new SnapshotTransformCommand(
            $"Switch mode to {(dimension == AnalysisDimension.PlaneXY2D ? "2D XY" : "3D Space")}",
            s => s with { Dimension = dimension });

    /// <summary>Creates a command that replaces the entire workspace with a new model/template.</summary>
    public static IModelCommand ReplaceWorkspace(string description, StructuralModel model, AnalysisDimension dimension) =>
        new SnapshotTransformCommand(description, _ => new WorkspaceSnapshot(model, dimension));

    /// <summary>Creates a command that adds or replaces a structural node.</summary>
    public static IModelCommand UpsertNode(StructuralNode node) =>
        new SnapshotTransformCommand(
            $"Save node {node.Id}",
            s => s with { Model = s.Model.WithNode(node) });

    /// <summary>Creates a command that deletes a structural node and any supports/loads/members referencing it.</summary>
    public static IModelCommand DeleteNode(string nodeId) =>
        new SnapshotTransformCommand(
            $"Delete node {nodeId}",
            s =>
            {
                var m = s.Model.WithoutNode(nodeId);
                var memberIds = m.Members.Values
                    .Where(mem => mem.StartNodeId == nodeId || mem.EndNodeId == nodeId)
                    .Select(mem => mem.Id)
                    .ToList();
                foreach (string mid in memberIds)
                {
                    m = m.WithoutMember(mid);
                }

                var supportIds = m.Supports.Values
                    .Where(sup => sup.NodeId == nodeId)
                    .Select(sup => sup.Id);
                var supports = m.Supports.RemoveRange(supportIds);

                var nodalLoadIds = m.NodalLoads.Values
                    .Where(nl => nl.NodeId == nodeId)
                    .Select(nl => nl.Id);
                var nodalLoads = m.NodalLoads.RemoveRange(nodalLoadIds);

                var shellIds = m.Shells.Values
                    .Where(sh => sh.NodeIds.Contains(nodeId, StringComparer.Ordinal))
                    .Select(sh => sh.Id)
                    .ToList();
                foreach (string shId in shellIds)
                {
                    m = m.WithoutShell(shId);
                }

                var areaLoadIds = m.AreaPressureLoads.Values
                    .Where(al => shellIds.Contains(al.ShellId, StringComparer.Ordinal))
                    .Select(al => al.Id);
                var areaLoads = m.AreaPressureLoads.RemoveRange(areaLoadIds);

                var diaphragmBuilder = m.RigidDiaphragms.ToBuilder();
                foreach (var kvp in m.RigidDiaphragms)
                {
                    if (kvp.Value.MasterNodeId == nodeId)
                    {
                        diaphragmBuilder.Remove(kvp.Key);
                    }
                    else if (kvp.Value.SlaveNodeIds.Contains(nodeId))
                    {
                        var remainingSlaves = kvp.Value.SlaveNodeIds.Where(id => id != nodeId).ToList();
                        if (remainingSlaves.Count == 0)
                        {
                            diaphragmBuilder.Remove(kvp.Key);
                        }
                        else
                        {
                            diaphragmBuilder[kvp.Key] = new RigidDiaphragm(
                                kvp.Value.Id, kvp.Value.MasterNodeId, remainingSlaves, kvp.Value.Plane, kvp.Value.Label);
                        }
                    }
                }

                return s with
                {
                    Model = m with
                    {
                        Supports = supports,
                        NodalLoads = nodalLoads,
                        AreaPressureLoads = areaLoads,
                        RigidDiaphragms = diaphragmBuilder.ToImmutable(),
                    },
                };
            });

    /// <summary>Creates a command that adds or replaces a material.</summary>
    public static IModelCommand UpsertMaterial(Material material) =>
        new SnapshotTransformCommand(
            $"Save material {material.Name}",
            s => s with { Model = s.Model.WithMaterial(material) });

    /// <summary>Creates a command that adds or replaces a cross-section.</summary>
    public static IModelCommand UpsertSection(CrossSection section) =>
        new SnapshotTransformCommand(
            $"Save section {section.Name}",
            s => s with { Model = s.Model.WithCrossSection(section) });

    /// <summary>Creates a command that adds or replaces a support.</summary>
    public static IModelCommand UpsertSupport(NodalSupport support) =>
        new SnapshotTransformCommand(
            $"Save support {support.Id} on {support.NodeId}",
            s => s with { Model = s.Model.WithSupport(support) });

    /// <summary>Creates a command that removes a support by ID.</summary>
    public static IModelCommand DeleteSupport(string supportId) =>
        new SnapshotTransformCommand(
            $"Delete support {supportId}",
            s => s with { Model = s.Model with { Supports = s.Model.Supports.Remove(supportId) } });

    /// <summary>Creates a command that adds or replaces a frame/truss member.</summary>
    public static IModelCommand UpsertMember(FrameMember member) =>
        new SnapshotTransformCommand(
            $"Save member {member.Id}",
            s => s with { Model = s.Model.WithMember(member) });

    /// <summary>Creates a command that deletes a frame/truss member.</summary>
    public static IModelCommand DeleteMember(string memberId) =>
        new SnapshotTransformCommand(
            $"Delete member {memberId}",
            s => s with
            {
                Model = s.Model.WithoutMember(memberId) with
                {
                    MemberPointLoads = s.Model.MemberPointLoads.RemoveRange(
                        s.Model.MemberPointLoads.Values.Where(l => l.MemberId == memberId).Select(l => l.Id)),
                    MemberDistributedLoads = s.Model.MemberDistributedLoads.RemoveRange(
                        s.Model.MemberDistributedLoads.Values.Where(l => l.MemberId == memberId).Select(l => l.Id)),
                    MemberThermalLoads = s.Model.MemberThermalLoads.RemoveRange(
                        s.Model.MemberThermalLoads.Values.Where(l => l.MemberId == memberId).Select(l => l.Id)),
                },
            });

    /// <summary>Creates a command that adds or replaces a primary load case.</summary>
    public static IModelCommand UpsertLoadCase(LoadCase loadCase) =>
        new SnapshotTransformCommand(
            $"Save load case {loadCase.Name}",
            s => s with { Model = s.Model.WithLoadCase(loadCase) });

    /// <summary>Creates a command that generates ASCE 7-22 LRFD and ASD load combinations.</summary>
    public static IModelCommand GenerateAsce722Combinations(bool includeLrfd = true, bool includeAsd = true) =>
        new SnapshotTransformCommand(
            "Generate ASCE 7-22 load combinations",
            s => s with { Model = s.Model.WithGeneratedAsce722Combinations(includeLrfd, includeAsd) });

    /// <summary>Creates a reversible command applying a pure transformation to <see cref="StructuralModel"/>.</summary>
    public static IModelCommand TransformModel(string description, Func<StructuralModel, StructuralModel> transform) =>
        new SnapshotTransformCommand(
            description,
            s => s with { Model = transform(s.Model) });

    /// <summary>Creates a command that deletes multiple nodes and all dependent supports, members, and loads.</summary>
    public static IModelCommand DeleteNodes(IEnumerable<string> nodeIds)
    {
        var ids = nodeIds.ToHashSet(StringComparer.Ordinal);
        return new SnapshotTransformCommand(
            $"Delete {ids.Count} node(s)",
            s =>
            {
                StructuralModel m = s.Model;
                foreach (string id in ids)
                {
                    m = DeleteNode(id).Execute(s with { Model = m }).Model;
                }

                return s with { Model = m };
            });
    }

    /// <summary>Creates a command that deletes multiple members and all dependent member loads.</summary>
    public static IModelCommand DeleteMembers(IEnumerable<string> memberIds)
    {
        var ids = memberIds.ToHashSet(StringComparer.Ordinal);
        return new SnapshotTransformCommand(
            $"Delete {ids.Count} member(s)",
            s =>
            {
                StructuralModel m = s.Model;
                foreach (string id in ids)
                {
                    m = DeleteMember(id).Execute(s with { Model = m }).Model;
                }

                return s with { Model = m };
            });
    }

    /// <summary>Creates a command that adds or replaces a plate/shell element.</summary>
    public static IModelCommand UpsertShell(ShellElement shell) =>
        new SnapshotTransformCommand(
            $"Save shell {shell.Id}",
            s => s with { Model = s.Model.WithShell(shell) });

    /// <summary>Creates a command that deletes a shell element and all dependent area pressure loads.</summary>
    public static IModelCommand DeleteShell(string shellId) =>
        new SnapshotTransformCommand(
            $"Delete shell {shellId}",
            s => s with
            {
                Model = s.Model.WithoutShell(shellId) with
                {
                    AreaPressureLoads = s.Model.AreaPressureLoads.RemoveRange(
                        s.Model.AreaPressureLoads.Values.Where(l => l.ShellId == shellId).Select(l => l.Id)),
                },
            });

    /// <summary>Creates a command that deletes multiple shells and all dependent area pressure loads.</summary>
    public static IModelCommand DeleteShells(IEnumerable<string> shellIds)
    {
        var ids = shellIds.ToHashSet(StringComparer.Ordinal);
        return new SnapshotTransformCommand(
            $"Delete {ids.Count} shell(s)",
            s =>
            {
                StructuralModel m = s.Model;
                foreach (string id in ids)
                {
                    m = DeleteShell(id).Execute(s with { Model = m }).Model;
                }

                return s with { Model = m };
            });
    }

    /// <summary>Creates a command that adds or replaces a rigid floor diaphragm constraint.</summary>
    public static IModelCommand UpsertRigidDiaphragm(RigidDiaphragm diaphragm) =>
        new SnapshotTransformCommand(
            $"Save rigid diaphragm {diaphragm.Id}",
            s => s with { Model = s.Model.WithRigidDiaphragm(diaphragm) });

    /// <summary>Creates a command that removes rigid diaphragm constraints by identifier.</summary>
    public static IModelCommand DeleteRigidDiaphragms(IEnumerable<string> diaphragmIds)
    {
        var ids = diaphragmIds.ToHashSet(StringComparer.Ordinal);
        return new SnapshotTransformCommand(
            $"Delete {ids.Count} rigid diaphragm(s)",
            s => s with { Model = s.Model with { RigidDiaphragms = s.Model.RigidDiaphragms.RemoveRange(ids) } });
    }
}
