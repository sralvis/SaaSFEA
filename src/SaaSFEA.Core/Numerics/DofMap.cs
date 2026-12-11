namespace SaaSFEA.Core.Numerics;

/// <summary>
/// Identifies one of the six global structural degrees of freedom at a node.
/// </summary>
public enum StructuralDof
{
    /// <summary>Translation along the global X axis.</summary>
    Dx = 0,

    /// <summary>Translation along the global Y axis.</summary>
    Dy = 1,

    /// <summary>Translation along the global Z axis.</summary>
    Dz = 2,

    /// <summary>Rotation about the global X axis.</summary>
    Rx = 3,

    /// <summary>Rotation about the global Y axis.</summary>
    Ry = 4,

    /// <summary>Rotation about the global Z axis.</summary>
    Rz = 5,
}

/// <summary>
/// Associates a global equation index with its owning structural node and degree of freedom.
/// </summary>
/// <param name="NodeId">The unique identifier of the owning structural node.</param>
/// <param name="Dof">The structural degree of freedom at the node.</param>
/// <param name="GlobalIndex">The zero-based global equation index in the assembled system.</param>
public readonly record struct DofDescriptor(string NodeId, StructuralDof Dof, int GlobalIndex);

/// <summary>
/// Maps zero-based global equation indices to structural node identifiers and degrees of freedom
/// for instability, mechanism, and zero-pivot diagnostics.
/// </summary>
public sealed class DofMap
{
    private readonly DofDescriptor[] _descriptors;
    private readonly Dictionary<(string NodeId, StructuralDof Dof), int> _lookup;

    /// <summary>
    /// Initializes a new <see cref="DofMap"/> from an ordered collection of DOF descriptors.
    /// </summary>
    /// <param name="descriptors">
    /// Descriptors ordered sequentially by <see cref="DofDescriptor.GlobalIndex"/> starting at 0.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="descriptors"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when global indices are not contiguous starting at 0, a node ID is blank, or a duplicate node/DOF pair exists.
    /// </exception>
    public DofMap(IEnumerable<DofDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);

        var list = descriptors as DofDescriptor[] ?? [.. descriptors];
        _descriptors = new DofDescriptor[list.Length];
        _lookup = new Dictionary<(string, StructuralDof), int>(list.Length);

        for (int i = 0; i < list.Length; i++)
        {
            DofDescriptor desc = list[i];
            if (desc.GlobalIndex != i)
            {
                throw new ArgumentException(
                    $"Expected sequential GlobalIndex {i}, but found {desc.GlobalIndex}.",
                    nameof(descriptors));
            }

            if (string.IsNullOrWhiteSpace(desc.NodeId))
            {
                throw new ArgumentException(
                    $"Descriptor at index {i} has a null or whitespace NodeId.",
                    nameof(descriptors));
            }

            if (!_lookup.TryAdd((desc.NodeId, desc.Dof), i))
            {
                throw new ArgumentException(
                    $"Duplicate DOF mapping for Node '{desc.NodeId}' DOF {desc.Dof}.",
                    nameof(descriptors));
            }

            _descriptors[i] = desc;
        }
    }

    /// <summary>
    /// Gets the total number of mapped global degrees of freedom.
    /// </summary>
    public int Count => _descriptors.Length;

    /// <summary>
    /// Gets the descriptor for the specified global DOF index.
    /// </summary>
    /// <param name="globalIndex">Zero-based global equation index.</param>
    /// <returns>The <see cref="DofDescriptor"/> at <paramref name="globalIndex"/>.</returns>
    public DofDescriptor this[int globalIndex] => _descriptors[globalIndex];

    /// <summary>
    /// Attempts to retrieve the descriptor for a global equation index.
    /// </summary>
    /// <param name="globalIndex">Zero-based global equation index.</param>
    /// <param name="descriptor">The resulting descriptor if in range.</param>
    /// <returns><see langword="true"/> if <paramref name="globalIndex"/> is valid; otherwise <see langword="false"/>.</returns>
    public bool TryGetDescriptor(int globalIndex, out DofDescriptor descriptor)
    {
        if ((uint)globalIndex < (uint)_descriptors.Length)
        {
            descriptor = _descriptors[globalIndex];
            return true;
        }

        descriptor = default;
        return false;
    }

    /// <summary>
    /// Attempts to retrieve the global equation index for a node and structural DOF.
    /// </summary>
    /// <param name="nodeId">Node identifier.</param>
    /// <param name="dof">Structural degree of freedom.</param>
    /// <param name="globalIndex">The resulting global index if mapped.</param>
    /// <returns><see langword="true"/> if mapped; otherwise <see langword="false"/>.</returns>
    public bool TryGetGlobalIndex(string nodeId, StructuralDof dof, out int globalIndex)
    {
        ArgumentNullException.ThrowIfNull(nodeId);
        return _lookup.TryGetValue((nodeId, dof), out globalIndex);
    }

    /// <summary>
    /// Creates a uniform <see cref="DofMap"/> assigning the specified active DOFs to each node in order.
    /// </summary>
    /// <param name="nodeIds">Ordered node identifiers.</param>
    /// <param name="dofsPerNode">Ordered active structural DOFs per node.</param>
    /// <returns>A newly constructed <see cref="DofMap"/>.</returns>
    public static DofMap CreateUniform(IEnumerable<string> nodeIds, ReadOnlySpan<StructuralDof> dofsPerNode)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        if (dofsPerNode.IsEmpty)
        {
            throw new ArgumentException("At least one DOF per node must be specified.", nameof(dofsPerNode));
        }

        var descriptors = new List<DofDescriptor>();
        int index = 0;
        foreach (string nodeId in nodeIds)
        {
            for (int d = 0; d < dofsPerNode.Length; d++)
            {
                descriptors.Add(new DofDescriptor(nodeId, dofsPerNode[d], index++));
            }
        }

        return new DofMap(descriptors);
    }
}
