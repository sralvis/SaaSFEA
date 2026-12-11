using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Identifies the finite element formulation used for a flat 3D shell/plate element.
/// </summary>
public enum ShellElementType
{
    /// <summary>
    /// 3-node Discrete Kirchhoff Triangle (DKT) thin shell combining CST membrane,
    /// DKT Kirchhoff plate bending, and in-plane drilling stiffness stabilization.
    /// </summary>
    DktTriangle3 = 0,

    /// <summary>
    /// 4-node Mindlin-Reissner quadrilateral shell (MITC4 assumed transverse shear)
    /// combining QM6 incompatible-mode membrane, shear-deformable plate bending,
    /// and in-plane drilling stiffness stabilization.
    /// </summary>
    MindlinQuad4 = 1,

    /// <summary>
    /// 4-node Discrete Kirchhoff Quadrilateral (DKQ) thin shell combining QM6
    /// incompatible-mode membrane, Batoz-Ben Tahar DKQ Kirchhoff plate bending,
    /// and in-plane drilling stiffness stabilization.
    /// </summary>
    DkqQuad4 = 2,
}

/// <summary>
/// Identifies which structural stiffness components are active in a <see cref="ShellElement"/>.
/// </summary>
public enum ShellBehavior
{
    /// <summary>Full flat shell combining membrane (in-plane) and plate bending (out-of-plane) stiffness.</summary>
    Shell = 0,

    /// <summary>Membrane-only behavior (in-plane plane-stress stiffness with drilling stabilization).</summary>
    MembraneOnly = 1,

    /// <summary>Plate bending-only behavior (out-of-plane bending/shear stiffness).</summary>
    PlateBendingOnly = 2,
}

/// <summary>
/// Represents an immutable 3-node triangular or 4-node quadrilateral flat shell element
/// stored in canonical SI units.
/// </summary>
public sealed record ShellElement
{
    /// <summary>Default Mindlin-Reissner transverse shear correction factor (<c>5/6</c> for homogeneous sections).</summary>
    public const double DefaultShearCorrectionFactor = 5.0 / 6.0;

    /// <summary>Default dimensionless in-plane drilling stabilization factor (<c>1e-3</c>).</summary>
    public const double DefaultDrillingStiffnessFactor = 1e-3;

    /// <summary>Gets the unique identifier of the shell element.</summary>
    public string Id { get; }

    /// <summary>
    /// Gets the ordered corner node identifiers (3 nodes for <see cref="ShellElementType.DktTriangle3"/>,
    /// 4 nodes for <see cref="ShellElementType.MindlinQuad4"/> or <see cref="ShellElementType.DkqQuad4"/>),
    /// ordered counter-clockwise about the local <c>+Z</c> normal axis.
    /// </summary>
    public IReadOnlyList<string> NodeIds { get; }

    /// <summary>Gets the material identifier referenced in <see cref="StructuralModel.Materials"/>.</summary>
    public string MaterialId { get; }

    /// <summary>Gets the uniform shell thickness (<c>t &gt; 0</c>).</summary>
    public Length Thickness { get; }

    /// <summary>Gets the finite element formulation type.</summary>
    public ShellElementType ElementType { get; }

    /// <summary>Gets the active structural behavior (full shell, membrane only, or plate bending only).</summary>
    public ShellBehavior Behavior { get; init; }

    /// <summary>
    /// Gets the transverse shear correction factor (<c>κ_s &gt; 0</c>, default <c>5/6</c>) used by Mindlin-Reissner elements.
    /// </summary>
    public double ShearCorrectionFactor { get; init; }

    /// <summary>
    /// Gets the dimensionless drilling stiffness stabilization factor (<c>α_d &gt;= 0</c>, default <c>1e-3</c>).
    /// </summary>
    public double DrillingStiffnessFactor { get; init; }

    /// <summary>
    /// Gets the optional in-plane rotation angle of the local element X-axis about the local Z normal.
    /// </summary>
    public Angle MaterialAngle { get; init; }

    /// <summary>Gets an optional human-readable label for the shell element.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the required number of corner nodes for <see cref="ElementType"/>.</summary>
    public int ExpectedNodeCount => ElementType == ShellElementType.DktTriangle3 ? 3 : 4;

    /// <summary>
    /// Initializes a new <see cref="ShellElement"/> with validated geometry and formulation parameters.
    /// </summary>
    /// <param name="id">Unique non-empty shell element identifier.</param>
    /// <param name="nodeIds">Ordered corner node identifiers (3 for DKT, 4 for Mindlin/DKQ).</param>
    /// <param name="materialId">Non-empty material identifier.</param>
    /// <param name="thickness">Strictly positive shell thickness.</param>
    /// <param name="elementType">Shell formulation type.</param>
    /// <param name="behavior">Active shell behavior (defaults to <see cref="ShellBehavior.Shell"/>).</param>
    /// <param name="shearCorrectionFactor">Strictly positive Mindlin shear correction factor (defaults to <c>5/6</c>).</param>
    /// <param name="drillingStiffnessFactor">Non-negative drilling stabilization factor (defaults to <c>1e-3</c>).</param>
    /// <param name="materialAngle">Optional local axis rotation angle about local Z normal.</param>
    /// <param name="label">Optional display label.</param>
    public ShellElement(
        string id,
        IReadOnlyList<string> nodeIds,
        string materialId,
        Length thickness,
        ShellElementType elementType,
        ShellBehavior behavior = ShellBehavior.Shell,
        double shearCorrectionFactor = DefaultShearCorrectionFactor,
        double drillingStiffnessFactor = DefaultDrillingStiffnessFactor,
        Angle? materialAngle = null,
        string? label = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("ShellElement ID cannot be null or whitespace.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(nodeIds);
        int expectedNodes = elementType == ShellElementType.DktTriangle3 ? 3 : 4;
        if (nodeIds.Count != expectedNodes)
        {
            throw new ArgumentException(
                $"ShellElement '{id}' of type {elementType} requires exactly {expectedNodes} nodes, but received {nodeIds.Count}.",
                nameof(nodeIds));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        string[] copiedNodes = new string[expectedNodes];
        for (int i = 0; i < expectedNodes; i++)
        {
            string nid = nodeIds[i];
            if (string.IsNullOrWhiteSpace(nid))
            {
                throw new ArgumentException($"Node ID at index {i} cannot be null or whitespace.", nameof(nodeIds));
            }

            if (!seen.Add(nid))
            {
                throw new ArgumentException(
                    $"ShellElement '{id}' contains duplicate node ID '{nid}'.",
                    nameof(nodeIds));
            }

            copiedNodes[i] = nid;
        }

        if (string.IsNullOrWhiteSpace(materialId))
        {
            throw new ArgumentException("Material ID cannot be null or whitespace.", nameof(materialId));
        }

        GeometryGuard.EnsurePositive(thickness);
        GeometryGuard.EnsurePositive(shearCorrectionFactor);
        GeometryGuard.EnsureNonNegative(drillingStiffnessFactor);

        Angle angle = materialAngle ?? Angle.Zero;
        GeometryGuard.EnsureFinite(angle.Radians, nameof(materialAngle));

        Id = id;
        NodeIds = copiedNodes;
        MaterialId = materialId;
        Thickness = thickness;
        ElementType = elementType;
        Behavior = behavior;
        ShearCorrectionFactor = shearCorrectionFactor;
        DrillingStiffnessFactor = drillingStiffnessFactor;
        MaterialAngle = angle;
        Label = label;
    }

    /// <summary>
    /// Creates a 3-node Discrete Kirchhoff Triangle (<see cref="ShellElementType.DktTriangle3"/>) shell element.
    /// </summary>
    public static ShellElement CreateTriangle3(
        string id,
        string node1Id,
        string node2Id,
        string node3Id,
        string materialId,
        Length thickness,
        ShellBehavior behavior = ShellBehavior.Shell,
        double drillingStiffnessFactor = DefaultDrillingStiffnessFactor,
        Angle? materialAngle = null,
        string? label = null) =>
        new(
            id,
            [node1Id, node2Id, node3Id],
            materialId,
            thickness,
            ShellElementType.DktTriangle3,
            behavior,
            DefaultShearCorrectionFactor,
            drillingStiffnessFactor,
            materialAngle,
            label);

    /// <summary>
    /// Creates a 4-node quadrilateral shell element (defaulting to <see cref="ShellElementType.MindlinQuad4"/>).
    /// </summary>
    public static ShellElement CreateQuad4(
        string id,
        string node1Id,
        string node2Id,
        string node3Id,
        string node4Id,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        double shearCorrectionFactor = DefaultShearCorrectionFactor,
        double drillingStiffnessFactor = DefaultDrillingStiffnessFactor,
        Angle? materialAngle = null,
        string? label = null)
    {
        if (elementType == ShellElementType.DktTriangle3)
        {
            throw new ArgumentException(
                "CreateQuad4 requires a 4-node quadrilateral element type (MindlinQuad4 or DkqQuad4).",
                nameof(elementType));
        }

        return new ShellElement(
            id,
            [node1Id, node2Id, node3Id, node4Id],
            materialId,
            thickness,
            elementType,
            behavior,
            shearCorrectionFactor,
            drillingStiffnessFactor,
            materialAngle,
            label);
    }
}
