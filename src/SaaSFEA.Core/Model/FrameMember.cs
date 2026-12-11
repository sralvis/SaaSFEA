using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Specifies axial tension/compression nonlinearity behavior for a frame or truss member.
/// </summary>
public enum TensionCompressionFlag
{
    /// <summary>Member resists both tension and compression.</summary>
    Both = 0,

    /// <summary>Member resists axial tension only (e.g., tension rod or cable).</summary>
    TensionOnly = 1,

    /// <summary>Member resists axial compression only (e.g., bearing strut).</summary>
    CompressionOnly = 2,
}

/// <summary>
/// Specifies whether a 1D member is modeled as a full frame element or a pin-ended truss element.
/// </summary>
public enum FrameMemberType
{
    /// <summary>Frame element carrying axial, shear, bending, and torsion.</summary>
    Frame = 0,

    /// <summary>Truss element carrying axial force only.</summary>
    Truss = 1,
}

/// <summary>
/// Represents the 6 local degree-of-freedom end releases at one end of a <see cref="FrameMember"/>.
/// A value of <c>true</c> indicates the DOF is released (pinned/free).
/// </summary>
public sealed record EndReleases(
    bool ReleaseFx = false,
    bool ReleaseFy = false,
    bool ReleaseFz = false,
    bool ReleaseMx = false,
    bool ReleaseMy = false,
    bool ReleaseMz = false)
{
    /// <summary>All 6 local DOFs fixed (no releases).</summary>
    public static EndReleases Fixed { get; } = new();

    /// <summary>Bending moments released about local Y and Z axes (pinned connection).</summary>
    public static EndReleases PinnedMoments { get; } = new(ReleaseMy: true, ReleaseMz: true);

    /// <summary>Torsion and bending moments released (truss-like pin).</summary>
    public static EndReleases TrussPin { get; } = new(ReleaseMx: true, ReleaseMy: true, ReleaseMz: true);

    /// <summary>Gets whether any local DOF is released.</summary>
    public bool HasAnyRelease => ReleaseFx || ReleaseFy || ReleaseFz || ReleaseMx || ReleaseMy || ReleaseMz;
}

/// <summary>
/// Represents rigid end-zone offsets along the member centerline at the I and J ends.
/// </summary>
public sealed record RigidOffsets
{
    /// <summary>Gets the rigid offset length at the start (I) node.</summary>
    public Length StartOffset { get; }

    /// <summary>Gets the rigid offset length at the end (J) node.</summary>
    public Length EndOffset { get; }

    /// <summary>Zero rigid offsets at both ends.</summary>
    public static RigidOffsets Zero { get; } = new(Length.Zero, Length.Zero);

    /// <summary>
    /// Initializes a new <see cref="RigidOffsets"/> instance with non-negative offset lengths.
    /// </summary>
    /// <param name="startOffset">Rigid offset at start (I) node (&gt;= 0).</param>
    /// <param name="endOffset">Rigid offset at end (J) node (&gt;= 0).</param>
    public RigidOffsets(Length startOffset, Length endOffset)
    {
        StartOffset = GeometryGuard.EnsureNonNegative(startOffset);
        EndOffset = GeometryGuard.EnsureNonNegative(endOffset);
    }
}

/// <summary>
/// Represents an immutable 1D frame or truss member connecting two structural nodes (I and J).
/// </summary>
public sealed record FrameMember
{
    /// <summary>Gets the unique identifier of the member.</summary>
    public string Id { get; }

    /// <summary>Gets the start (I) node identifier.</summary>
    public string StartNodeId { get; }

    /// <summary>Gets the end (J) node identifier.</summary>
    public string EndNodeId { get; }

    /// <summary>Gets the material identifier.</summary>
    public string MaterialId { get; }

    /// <summary>Gets the cross-section identifier.</summary>
    public string CrossSectionId { get; }

    /// <summary>Gets the local axis roll angle (<c>β</c>) about the member longitudinal axis.</summary>
    public Angle RollAngle { get; init; } = Angle.Zero;

    /// <summary>Gets the optional orientation (K) node identifier used to define the local X-Y plane.</summary>
    public string? OrientationNodeId { get; init; }

    /// <summary>Gets the member formulation type (Frame or Truss).</summary>
    public FrameMemberType MemberType { get; init; } = FrameMemberType.Frame;

    /// <summary>Gets the local end releases at the start (I) node.</summary>
    public EndReleases StartReleases { get; init; } = EndReleases.Fixed;

    /// <summary>Gets the local end releases at the end (J) node.</summary>
    public EndReleases EndReleases { get; init; } = EndReleases.Fixed;

    /// <summary>Gets the rigid end offsets at the start (I) and end (J) nodes.</summary>
    public RigidOffsets RigidOffsets { get; init; } = RigidOffsets.Zero;

    /// <summary>Gets the tension/compression-only behavior flag.</summary>
    public TensionCompressionFlag TensionCompressionFlag { get; init; } = TensionCompressionFlag.Both;

    /// <summary>Gets whether transverse shear deformation (Timoshenko beam theory) is included.</summary>
    public bool ShearDeformationFlag { get; init; } = true;

    /// <summary>Gets an optional human-readable label for the member.</summary>
    public string? Label { get; init; }

    /// <summary>
    /// Initializes a new <see cref="FrameMember"/>.
    /// </summary>
    public FrameMember(
        string id,
        string startNodeId,
        string endNodeId,
        string materialId,
        string crossSectionId)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Member ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(startNodeId))
        {
            throw new ArgumentException("Start node ID cannot be null or whitespace.", nameof(startNodeId));
        }

        if (string.IsNullOrWhiteSpace(endNodeId))
        {
            throw new ArgumentException("End node ID cannot be null or whitespace.", nameof(endNodeId));
        }

        if (string.Equals(startNodeId, endNodeId, StringComparison.Ordinal))
        {
            throw new ArgumentException("StartNodeId and EndNodeId must reference distinct nodes.", nameof(endNodeId));
        }

        if (string.IsNullOrWhiteSpace(materialId))
        {
            throw new ArgumentException("Material ID cannot be null or whitespace.", nameof(materialId));
        }

        if (string.IsNullOrWhiteSpace(crossSectionId))
        {
            throw new ArgumentException("CrossSection ID cannot be null or whitespace.", nameof(crossSectionId));
        }

        Id = id;
        StartNodeId = startNodeId;
        EndNodeId = endNodeId;
        MaterialId = materialId;
        CrossSectionId = crossSectionId;
    }
}
