using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Represents an immutable nodal boundary condition consisting of rigid DOF restraints
/// and optional elastic translational/rotational springs in global coordinates.
/// </summary>
public sealed record NodalSupport
{
    /// <summary>Gets the unique identifier of the support record.</summary>
    public string Id { get; }

    /// <summary>Gets the identifier of the supported node.</summary>
    public string NodeId { get; }

    /// <summary>Gets whether global X translation (<c>Dx</c>) is rigidly restrained.</summary>
    public bool RestrainDx { get; init; }

    /// <summary>Gets whether global Y translation (<c>Dy</c>) is rigidly restrained.</summary>
    public bool RestrainDy { get; init; }

    /// <summary>Gets whether global Z translation (<c>Dz</c>) is rigidly restrained.</summary>
    public bool RestrainDz { get; init; }

    /// <summary>Gets whether global X rotation (<c>Rx</c>) is rigidly restrained.</summary>
    public bool RestrainRx { get; init; }

    /// <summary>Gets whether global Y rotation (<c>Ry</c>) is rigidly restrained.</summary>
    public bool RestrainRy { get; init; }

    /// <summary>Gets whether global Z rotation (<c>Rz</c>) is rigidly restrained.</summary>
    public bool RestrainRz { get; init; }

    /// <summary>Gets the translational spring stiffness along global X in N/m.</summary>
    public double SpringKxNewtonsPerMeter { get; }

    /// <summary>Gets the translational spring stiffness along global Y in N/m.</summary>
    public double SpringKyNewtonsPerMeter { get; }

    /// <summary>Gets the translational spring stiffness along global Z in N/m.</summary>
    public double SpringKzNewtonsPerMeter { get; }

    /// <summary>Gets the rotational spring stiffness about global X in N·m/rad.</summary>
    public double SpringKrxNewtonMetersPerRad { get; }

    /// <summary>Gets the rotational spring stiffness about global Y in N·m/rad.</summary>
    public double SpringKryNewtonMetersPerRad { get; }

    /// <summary>Gets the rotational spring stiffness about global Z in N·m/rad.</summary>
    public double SpringKrzNewtonMetersPerRad { get; }

    /// <summary>Gets the tension/compression nonlinearity behavior for the global X translational spring.</summary>
    public TensionCompressionFlag SpringKxBehavior { get; init; } = TensionCompressionFlag.Both;

    /// <summary>Gets the tension/compression nonlinearity behavior for the global Y translational spring.</summary>
    public TensionCompressionFlag SpringKyBehavior { get; init; } = TensionCompressionFlag.Both;

    /// <summary>Gets the tension/compression nonlinearity behavior for the global Z translational spring.</summary>
    public TensionCompressionFlag SpringKzBehavior { get; init; } = TensionCompressionFlag.Both;

    /// <summary>Gets whether any translational spring on this support has tension-only or compression-only behavior.</summary>
    public bool HasNonlinearSpring =>
        (SpringKxNewtonsPerMeter > 0.0 && SpringKxBehavior != TensionCompressionFlag.Both) ||
        (SpringKyNewtonsPerMeter > 0.0 && SpringKyBehavior != TensionCompressionFlag.Both) ||
        (SpringKzNewtonsPerMeter > 0.0 && SpringKzBehavior != TensionCompressionFlag.Both);

    /// <summary>
    /// Initializes a new <see cref="NodalSupport"/> with validated non-negative spring constants.
    /// </summary>
    public NodalSupport(
        string id,
        string nodeId,
        bool restrainDx = false,
        bool restrainDy = false,
        bool restrainDz = false,
        bool restrainRx = false,
        bool restrainRy = false,
        bool restrainRz = false,
        double springKxNewtonsPerMeter = 0.0,
        double springKyNewtonsPerMeter = 0.0,
        double springKzNewtonsPerMeter = 0.0,
        double springKrxNewtonMetersPerRad = 0.0,
        double springKryNewtonMetersPerRad = 0.0,
        double springKrzNewtonMetersPerRad = 0.0)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Support ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(nodeId))
        {
            throw new ArgumentException("Node ID cannot be null or whitespace.", nameof(nodeId));
        }

        SpringKxNewtonsPerMeter = GeometryGuard.EnsureNonNegative(springKxNewtonsPerMeter);
        SpringKyNewtonsPerMeter = GeometryGuard.EnsureNonNegative(springKyNewtonsPerMeter);
        SpringKzNewtonsPerMeter = GeometryGuard.EnsureNonNegative(springKzNewtonsPerMeter);
        SpringKrxNewtonMetersPerRad = GeometryGuard.EnsureNonNegative(springKrxNewtonMetersPerRad);
        SpringKryNewtonMetersPerRad = GeometryGuard.EnsureNonNegative(springKryNewtonMetersPerRad);
        SpringKrzNewtonMetersPerRad = GeometryGuard.EnsureNonNegative(springKrzNewtonMetersPerRad);

        Id = id;
        NodeId = nodeId;
        RestrainDx = restrainDx;
        RestrainDy = restrainDy;
        RestrainDz = restrainDz;
        RestrainRx = restrainRx;
        RestrainRy = restrainRy;
        RestrainRz = restrainRz;
    }

    /// <summary>Gets whether any DOF is rigidly restrained or supported by a positive spring.</summary>
    public bool HasAnyRestraintOrSpring =>
        RestrainDx || RestrainDy || RestrainDz || RestrainRx || RestrainRy || RestrainRz ||
        SpringKxNewtonsPerMeter > 0.0 || SpringKyNewtonsPerMeter > 0.0 || SpringKzNewtonsPerMeter > 0.0 ||
        SpringKrxNewtonMetersPerRad > 0.0 || SpringKryNewtonMetersPerRad > 0.0 || SpringKrzNewtonMetersPerRad > 0.0;

    /// <summary>Creates a fully fixed support (all 6 DOFs restrained).</summary>
    public static NodalSupport Fixed(string id, string nodeId) => new(
        id, nodeId,
        restrainDx: true, restrainDy: true, restrainDz: true,
        restrainRx: true, restrainRy: true, restrainRz: true);

    /// <summary>Creates a pinned support (all 3 translations restrained, rotations free).</summary>
    public static NodalSupport Pinned(string id, string nodeId) => new(
        id, nodeId,
        restrainDx: true, restrainDy: true, restrainDz: true);

    /// <summary>Creates a vertical Y-roller support (Dy restrained).</summary>
    public static NodalSupport RollerY(string id, string nodeId) => new(
        id, nodeId,
        restrainDy: true);

    /// <summary>
    /// Creates a compression-only vertical soil spring along global Y (bearing under downward
    /// <c>Dy &lt; 0</c> displacement; uplifting/inactive under upward <c>Dy &gt; 0</c> displacement).
    /// </summary>
    public static NodalSupport CompressionOnlySoilSpringY(string id, string nodeId, double springKyNewtonsPerMeter) =>
        new(id, nodeId, springKyNewtonsPerMeter: springKyNewtonsPerMeter)
        {
            SpringKyBehavior = TensionCompressionFlag.CompressionOnly,
        };
}
