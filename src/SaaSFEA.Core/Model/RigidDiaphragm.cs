using System.Collections.Immutable;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Specifies the global coordinate plane in which a <see cref="RigidDiaphragm"/> enforces
/// rigid in-plane kinematics between its master node and slave nodes.
/// </summary>
public enum DiaphragmPlane
{
    /// <summary>
    /// Horizontal X-Z plane (default for Y-vertical 3D buildings): couples <c>Dx</c>, <c>Dz</c>, and <c>Ry</c>.
    /// </summary>
    XZ = 0,

    /// <summary>
    /// X-Y plane (horizontal for Z-vertical models or vertical in-plane wall): couples <c>Dx</c>, <c>Dy</c>, and <c>Rz</c>.
    /// </summary>
    XY = 1,

    /// <summary>
    /// Vertical Y-Z plane: couples <c>Dy</c>, <c>Dz</c>, and <c>Rx</c>.
    /// </summary>
    YZ = 2,
}

/// <summary>
/// Represents an immutable master-slave rigid diaphragm constraint coupling the in-plane translations
/// and normal-axis rotation of a set of slave nodes to a single master node.
/// </summary>
public sealed record RigidDiaphragm
{
    /// <summary>Gets the unique identifier of the rigid diaphragm constraint.</summary>
    public string Id { get; }

    /// <summary>Gets the identifier of the master node controlling the rigid in-plane motion.</summary>
    public string MasterNodeId { get; }

    /// <summary>Gets the distinct identifiers of the slave nodes constrained to the master node.</summary>
    public ImmutableArray<string> SlaveNodeIds { get; }

    /// <summary>Gets the global plane in which rigid in-plane kinematics are enforced.</summary>
    public DiaphragmPlane Plane { get; init; } = DiaphragmPlane.XZ;

    /// <summary>Gets an optional human-readable label for the diaphragm.</summary>
    public string? Label { get; init; }

    /// <summary>
    /// Initializes a new <see cref="RigidDiaphragm"/> constraint.
    /// </summary>
    /// <param name="id">Unique diaphragm identifier.</param>
    /// <param name="masterNodeId">Master node identifier.</param>
    /// <param name="slaveNodeIds">One or more distinct slave node identifiers (must not include <paramref name="masterNodeId"/>).</param>
    /// <param name="plane">Diaphragm plane (defaults to <see cref="DiaphragmPlane.XZ"/> for Y-vertical 3D frames).</param>
    /// <param name="label">Optional display label.</param>
    public RigidDiaphragm(
        string id,
        string masterNodeId,
        IEnumerable<string> slaveNodeIds,
        DiaphragmPlane plane = DiaphragmPlane.XZ,
        string? label = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Diaphragm ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(masterNodeId))
        {
            throw new ArgumentException("Master node ID cannot be null or whitespace.", nameof(masterNodeId));
        }

        ArgumentNullException.ThrowIfNull(slaveNodeIds);

        var distinctSlaves = ImmutableArray.CreateBuilder<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string slaveId in slaveNodeIds)
        {
            if (string.IsNullOrWhiteSpace(slaveId))
            {
                throw new ArgumentException("Slave node ID cannot be null or whitespace.", nameof(slaveNodeIds));
            }

            if (string.Equals(slaveId, masterNodeId, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"Master node '{masterNodeId}' cannot also be listed as a slave node in diaphragm '{id}'.",
                    nameof(slaveNodeIds));
            }

            if (seen.Add(slaveId))
            {
                distinctSlaves.Add(slaveId);
            }
        }

        if (distinctSlaves.Count == 0)
        {
            throw new ArgumentException(
                $"Rigid diaphragm '{id}' must specify at least one slave node.",
                nameof(slaveNodeIds));
        }

        Id = id;
        MasterNodeId = masterNodeId;
        SlaveNodeIds = distinctSlaves.ToImmutable();
        Plane = plane;
        Label = label;
    }
}
