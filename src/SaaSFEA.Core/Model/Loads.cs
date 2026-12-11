using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Identifies the ASCE 7 / structural design category of a load case.
/// </summary>
public enum LoadCaseCategory
{
    /// <summary>Dead load (D).</summary>
    Dead = 0,

    /// <summary>Occupancy live load (L).</summary>
    Live = 1,

    /// <summary>Roof live load (Lr).</summary>
    RoofLive = 2,

    /// <summary>Snow load (S).</summary>
    Snow = 3,

    /// <summary>Wind load (W).</summary>
    Wind = 4,

    /// <summary>Seismic load (E).</summary>
    Seismic = 5,

    /// <summary>Thermal / self-straining load (T).</summary>
    Thermal = 6,
}

/// <summary>
/// Identifies the coordinate system and axis along which a member load acts.
/// </summary>
public enum LoadDirection
{
    /// <summary>Member local X axis (axial).</summary>
    LocalX = 0,

    /// <summary>Member local Y axis.</summary>
    LocalY = 1,

    /// <summary>Member local Z axis.</summary>
    LocalZ = 2,

    /// <summary>Global X axis.</summary>
    GlobalX = 3,

    /// <summary>Global Y axis.</summary>
    GlobalY = 4,

    /// <summary>Global Z axis.</summary>
    GlobalZ = 5,
}

/// <summary>
/// Represents an immutable primary load case.
/// </summary>
public sealed record LoadCase
{
    /// <summary>Gets the unique identifier of the load case.</summary>
    public string Id { get; }

    /// <summary>Gets the display name of the load case.</summary>
    public string Name { get; }

    /// <summary>Gets the load case category.</summary>
    public LoadCaseCategory Category { get; }

    /// <summary>Gets the self-weight multiplier applied to structural members (e.g., <c>1.0</c> for Dead).</summary>
    public double SelfWeightFactor { get; }

    /// <summary>
    /// Initializes a new <see cref="LoadCase"/>.
    /// </summary>
    public LoadCase(string id, string name, LoadCaseCategory category, double selfWeightFactor = 0.0)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("LoadCase name cannot be null or whitespace.", nameof(name));
        }

        GeometryGuard.EnsureFinite(selfWeightFactor);

        Id = id;
        Name = name;
        Category = category;
        SelfWeightFactor = selfWeightFactor;
    }
}

/// <summary>
/// Represents an immutable concentrated force and/or moment applied at a node in global coordinates.
/// </summary>
public sealed record NodalLoad
{
    /// <summary>Gets the unique identifier of the nodal load.</summary>
    public string Id { get; }

    /// <summary>Gets the parent load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the target node identifier.</summary>
    public string NodeId { get; }

    /// <summary>Gets the global X force component.</summary>
    public Force Fx { get; }

    /// <summary>Gets the global Y force component.</summary>
    public Force Fy { get; }

    /// <summary>Gets the global Z force component.</summary>
    public Force Fz { get; }

    /// <summary>Gets the global X moment component.</summary>
    public Moment Mx { get; }

    /// <summary>Gets the global Y moment component.</summary>
    public Moment My { get; }

    /// <summary>Gets the global Z moment component.</summary>
    public Moment Mz { get; }

    /// <summary>
    /// Initializes a new <see cref="NodalLoad"/> with validated finite components.
    /// </summary>
    public NodalLoad(
        string id,
        string loadCaseId,
        string nodeId,
        Force? fx = null,
        Force? fy = null,
        Force? fz = null,
        Moment? mx = null,
        Moment? my = null,
        Moment? mz = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("NodalLoad ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        if (string.IsNullOrWhiteSpace(nodeId))
        {
            throw new ArgumentException("Node ID cannot be null or whitespace.", nameof(nodeId));
        }

        Force fxVal = fx ?? Force.Zero;
        Force fyVal = fy ?? Force.Zero;
        Force fzVal = fz ?? Force.Zero;
        Moment mxVal = mx ?? Moment.Zero;
        Moment myVal = my ?? Moment.Zero;
        Moment mzVal = mz ?? Moment.Zero;

        GeometryGuard.EnsureFinite(fxVal.Newtons);
        GeometryGuard.EnsureFinite(fyVal.Newtons);
        GeometryGuard.EnsureFinite(fzVal.Newtons);
        GeometryGuard.EnsureFinite(mxVal.NewtonMeters);
        GeometryGuard.EnsureFinite(myVal.NewtonMeters);
        GeometryGuard.EnsureFinite(mzVal.NewtonMeters);

        Id = id;
        LoadCaseId = loadCaseId;
        NodeId = nodeId;
        Fx = fxVal;
        Fy = fyVal;
        Fz = fzVal;
        Mx = mxVal;
        My = myVal;
        Mz = mzVal;
    }
}

/// <summary>
/// Represents an immutable concentrated point force and/or moment applied along a <see cref="FrameMember"/>.
/// </summary>
public sealed record MemberPointLoad
{
    /// <summary>Gets the unique identifier of the load.</summary>
    public string Id { get; }

    /// <summary>Gets the parent load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the target member identifier.</summary>
    public string MemberId { get; }

    /// <summary>Gets the load direction (local or global).</summary>
    public LoadDirection Direction { get; }

    /// <summary>Gets the concentrated force magnitude.</summary>
    public Force ForceMagnitude { get; }

    /// <summary>Gets the concentrated moment magnitude.</summary>
    public Moment MomentMagnitude { get; }

    /// <summary>Gets the normalized position along the member in <c>[0.0, 1.0]</c> from the start (I) node.</summary>
    public double RelativePosition { get; }

    /// <summary>
    /// Initializes a new <see cref="MemberPointLoad"/>.
    /// </summary>
    public MemberPointLoad(
        string id,
        string loadCaseId,
        string memberId,
        LoadDirection direction,
        Force forceMagnitude,
        double relativePosition,
        Moment? momentMagnitude = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("MemberPointLoad ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        if (string.IsNullOrWhiteSpace(memberId))
        {
            throw new ArgumentException("Member ID cannot be null or whitespace.", nameof(memberId));
        }

        GeometryGuard.EnsureFinite(forceMagnitude.Newtons);
        Moment momentVal = momentMagnitude ?? Moment.Zero;
        GeometryGuard.EnsureFinite(momentVal.NewtonMeters);
        GeometryGuard.EnsureFinite(relativePosition);

        if (relativePosition < 0.0 || relativePosition > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(relativePosition),
                relativePosition,
                "RelativePosition must lie in [0.0, 1.0].");
        }

        Id = id;
        LoadCaseId = loadCaseId;
        MemberId = memberId;
        Direction = direction;
        ForceMagnitude = forceMagnitude;
        RelativePosition = relativePosition;
        MomentMagnitude = momentVal;
    }
}

/// <summary>
/// Represents an immutable uniform or trapezoidal distributed line load along a <see cref="FrameMember"/>.
/// </summary>
public sealed record MemberDistributedLoad
{
    /// <summary>Gets the unique identifier of the load.</summary>
    public string Id { get; }

    /// <summary>Gets the parent load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the target member identifier.</summary>
    public string MemberId { get; }

    /// <summary>Gets the load direction (local or global).</summary>
    public LoadDirection Direction { get; }

    /// <summary>Gets the load intensity at <see cref="StartRelativePosition"/>.</summary>
    public DistributedLoad StartIntensity { get; }

    /// <summary>Gets the load intensity at <see cref="EndRelativePosition"/>.</summary>
    public DistributedLoad EndIntensity { get; }

    /// <summary>Gets the normalized start position along the member in <c>[0.0, 1.0)</c>.</summary>
    public double StartRelativePosition { get; }

    /// <summary>Gets the normalized end position along the member in <c>(StartRelativePosition, 1.0]</c>.</summary>
    public double EndRelativePosition { get; }

    /// <summary>Gets whether a global load is projected onto the member's projected length.</summary>
    public bool IsProjected { get; init; }

    /// <summary>Gets whether the load has uniform intensity across its loaded span.</summary>
    public bool IsUniform => Math.Abs(StartIntensity.NewtonsPerMeter - EndIntensity.NewtonsPerMeter) <= 1e-12;

    /// <summary>
    /// Initializes a new <see cref="MemberDistributedLoad"/>.
    /// </summary>
    public MemberDistributedLoad(
        string id,
        string loadCaseId,
        string memberId,
        LoadDirection direction,
        DistributedLoad startIntensity,
        DistributedLoad endIntensity,
        double startRelativePosition = 0.0,
        double endRelativePosition = 1.0,
        bool isProjected = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("MemberDistributedLoad ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        if (string.IsNullOrWhiteSpace(memberId))
        {
            throw new ArgumentException("Member ID cannot be null or whitespace.", nameof(memberId));
        }

        GeometryGuard.EnsureFinite(startIntensity.NewtonsPerMeter);
        GeometryGuard.EnsureFinite(endIntensity.NewtonsPerMeter);
        GeometryGuard.EnsureFinite(startRelativePosition);
        GeometryGuard.EnsureFinite(endRelativePosition);

        if (startRelativePosition < 0.0 || startRelativePosition >= 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(startRelativePosition),
                startRelativePosition,
                "StartRelativePosition must lie in [0.0, 1.0).");
        }

        if (endRelativePosition <= startRelativePosition || endRelativePosition > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(endRelativePosition),
                endRelativePosition,
                "EndRelativePosition must be strictly greater than StartRelativePosition and <= 1.0.");
        }

        Id = id;
        LoadCaseId = loadCaseId;
        MemberId = memberId;
        Direction = direction;
        StartIntensity = startIntensity;
        EndIntensity = endIntensity;
        StartRelativePosition = startRelativePosition;
        EndRelativePosition = endRelativePosition;
        IsProjected = isProjected;
    }

    /// <summary>
    /// Creates a full-length uniform distributed load on a member.
    /// </summary>
    public static MemberDistributedLoad Uniform(
        string id,
        string loadCaseId,
        string memberId,
        LoadDirection direction,
        DistributedLoad intensity,
        bool isProjected = false) =>
        new(id, loadCaseId, memberId, direction, intensity, intensity, 0.0, 1.0, isProjected);
}

/// <summary>
/// Represents an immutable thermal load (uniform temperature change and/or cross-sectional thermal gradients)
/// applied to a <see cref="FrameMember"/>.
/// </summary>
public sealed record MemberThermalLoad
{
    /// <summary>Gets the unique identifier of the thermal load.</summary>
    public string Id { get; }

    /// <summary>Gets the parent load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the target member identifier.</summary>
    public string MemberId { get; }

    /// <summary>Gets the uniform axial temperature change (<c>ΔT</c>) in Kelvin (or °C difference).</summary>
    public double UniformTemperatureChangeKelvin { get; }

    /// <summary>Gets the thermal gradient along local Y (<c>dT/dy</c>) in K/m.</summary>
    public double GradientYKelvinPerMeter { get; }

    /// <summary>Gets the thermal gradient along local Z (<c>dT/dz</c>) in K/m.</summary>
    public double GradientZKelvinPerMeter { get; }

    /// <summary>
    /// Initializes a new <see cref="MemberThermalLoad"/> with finite temperature changes.
    /// </summary>
    public MemberThermalLoad(
        string id,
        string loadCaseId,
        string memberId,
        double uniformTemperatureChangeKelvin,
        double gradientYKelvinPerMeter = 0.0,
        double gradientZKelvinPerMeter = 0.0)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("MemberThermalLoad ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        if (string.IsNullOrWhiteSpace(memberId))
        {
            throw new ArgumentException("Member ID cannot be null or whitespace.", nameof(memberId));
        }

        UniformTemperatureChangeKelvin = GeometryGuard.EnsureFinite(uniformTemperatureChangeKelvin);
        GradientYKelvinPerMeter = GeometryGuard.EnsureFinite(gradientYKelvinPerMeter);
        GradientZKelvinPerMeter = GeometryGuard.EnsureFinite(gradientZKelvinPerMeter);

        Id = id;
        LoadCaseId = loadCaseId;
        MemberId = memberId;
    }
}

/// <summary>
/// Identifies the direction in which a surface area pressure load acts on a <see cref="ShellElement"/>.
/// </summary>
public enum AreaLoadDirection
{
    /// <summary>Element local Z normal axis (positive in +local Z).</summary>
    LocalNormal = 0,

    /// <summary>Element local X in-plane axis.</summary>
    LocalX = 1,

    /// <summary>Element local Y in-plane axis.</summary>
    LocalY = 2,

    /// <summary>Global X axis.</summary>
    GlobalX = 3,

    /// <summary>Global Y axis.</summary>
    GlobalY = 4,

    /// <summary>Global Z axis.</summary>
    GlobalZ = 5,
}

/// <summary>
/// Identifies the spatial distribution law of an <see cref="AreaPressureLoad"/>.
/// </summary>
public enum AreaPressureDistribution
{
    /// <summary>Constant uniform surface pressure across the element.</summary>
    Uniform = 0,

    /// <summary>
    /// Linearly varying hydrostatic pressure <c>p(c) = p_ref + γ * (c_ref - c)</c>
    /// along a global elevation axis.
    /// </summary>
    Hydrostatic = 1,

    /// <summary>Bilinearly or linearly interpolated from explicit nodal pressures at the element corners.</summary>
    NodalVarying = 2,
}

/// <summary>
/// Identifies the global coordinate axis along which hydrostatic depth is measured.
/// </summary>
public enum HydrostaticAxis
{
    /// <summary>Global X coordinate axis.</summary>
    GlobalX = 0,

    /// <summary>Global Y coordinate axis (vertical up in canonical SaaSFEA coordinates).</summary>
    GlobalY = 1,

    /// <summary>Global Z coordinate axis.</summary>
    GlobalZ = 2,
}

/// <summary>
/// Represents an immutable uniform, hydrostatic, or nodal-varying surface area pressure load
/// applied to a <see cref="ShellElement"/>.
/// </summary>
public sealed record AreaPressureLoad
{
    /// <summary>Gets the unique identifier of the area pressure load.</summary>
    public string Id { get; }

    /// <summary>Gets the parent load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the target shell element identifier.</summary>
    public string ShellId { get; }

    /// <summary>Gets the load direction (local normal/in-plane or global X/Y/Z).</summary>
    public AreaLoadDirection Direction { get; }

    /// <summary>Gets the spatial distribution type (uniform, hydrostatic, or nodal-varying).</summary>
    public AreaPressureDistribution Distribution { get; }

    /// <summary>Gets the uniform pressure magnitude (or reference pressure at <see cref="ReferenceElevation"/> for hydrostatic loads).</summary>
    public Stress Pressure { get; }

    /// <summary>Gets the reference elevation coordinate along <see cref="ElevationAxis"/> for hydrostatic loads.</summary>
    public Length ReferenceElevation { get; }

    /// <summary>
    /// Gets the hydrostatic pressure gradient (fluid unit weight <c>γ = ρg</c>) in N/m³ (<c>Pa/m</c>).
    /// At coordinate <c>c</c>, <c>p(c) = Pressure + γ * (ReferenceElevation - c)</c>.
    /// </summary>
    public double PressureGradientNewtonsPerCubicMeter { get; }

    /// <summary>Gets the global axis along which hydrostatic elevation is measured.</summary>
    public HydrostaticAxis ElevationAxis { get; }

    /// <summary>
    /// Gets whether negative hydrostatic pressures above the fluid surface are clamped to zero
    /// (true by default for hydrostatic loads).
    /// </summary>
    public bool ClampNegativeToZero { get; }

    /// <summary>
    /// Gets the optional explicit corner nodal pressures (3 values for DKT, 4 values for Quad4)
    /// when <see cref="Distribution"/> is <see cref="AreaPressureDistribution.NodalVarying"/>.
    /// </summary>
    public IReadOnlyList<Stress>? NodalPressures { get; }

    private AreaPressureLoad(
        string id,
        string loadCaseId,
        string shellId,
        AreaLoadDirection direction,
        AreaPressureDistribution distribution,
        Stress pressure,
        Length referenceElevation,
        double pressureGradientNewtonsPerCubicMeter,
        HydrostaticAxis elevationAxis,
        bool clampNegativeToZero,
        IReadOnlyList<Stress>? nodalPressures)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("AreaPressureLoad ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        if (string.IsNullOrWhiteSpace(shellId))
        {
            throw new ArgumentException("Shell ID cannot be null or whitespace.", nameof(shellId));
        }

        GeometryGuard.EnsureFinite(pressure.Pascals, nameof(pressure));
        GeometryGuard.EnsureFinite(referenceElevation.Meters, nameof(referenceElevation));
        GeometryGuard.EnsureFinite(pressureGradientNewtonsPerCubicMeter, nameof(pressureGradientNewtonsPerCubicMeter));

        Id = id;
        LoadCaseId = loadCaseId;
        ShellId = shellId;
        Direction = direction;
        Distribution = distribution;
        Pressure = pressure;
        ReferenceElevation = referenceElevation;
        PressureGradientNewtonsPerCubicMeter = pressureGradientNewtonsPerCubicMeter;
        ElevationAxis = elevationAxis;
        ClampNegativeToZero = clampNegativeToZero;
        NodalPressures = nodalPressures;
    }

    /// <summary>
    /// Creates a uniform surface area pressure load on a <see cref="ShellElement"/>.
    /// </summary>
    public static AreaPressureLoad Uniform(
        string id,
        string loadCaseId,
        string shellId,
        AreaLoadDirection direction,
        Stress pressure) =>
        new(
            id,
            loadCaseId,
            shellId,
            direction,
            AreaPressureDistribution.Uniform,
            pressure,
            Length.Zero,
            0.0,
            HydrostaticAxis.GlobalY,
            clampNegativeToZero: false,
            nodalPressures: null);

    /// <summary>
    /// Creates a hydrostatic linearly varying surface pressure load on a <see cref="ShellElement"/>:
    /// <c>p(c) = referencePressure + fluidUnitWeight * (referenceElevation - c)</c>.
    /// </summary>
    public static AreaPressureLoad Hydrostatic(
        string id,
        string loadCaseId,
        string shellId,
        AreaLoadDirection direction,
        Length referenceElevation,
        double fluidUnitWeightNewtonsPerCubicMeter,
        Stress? referencePressure = null,
        HydrostaticAxis elevationAxis = HydrostaticAxis.GlobalY,
        bool clampNegativeToZero = true) =>
        new(
            id,
            loadCaseId,
            shellId,
            direction,
            AreaPressureDistribution.Hydrostatic,
            referencePressure ?? Stress.Zero,
            referenceElevation,
            fluidUnitWeightNewtonsPerCubicMeter,
            elevationAxis,
            clampNegativeToZero,
            nodalPressures: null);

    /// <summary>
    /// Creates a nodal-varying surface pressure load interpolated from explicit corner pressures.
    /// </summary>
    public static AreaPressureLoad NodalVarying(
        string id,
        string loadCaseId,
        string shellId,
        AreaLoadDirection direction,
        IReadOnlyList<Stress> nodalPressures)
    {
        ArgumentNullException.ThrowIfNull(nodalPressures);
        if (nodalPressures.Count is not (3 or 4))
        {
            throw new ArgumentException(
                "NodalVarying area pressure requires exactly 3 (triangle) or 4 (quad) nodal pressures.",
                nameof(nodalPressures));
        }

        Stress[] copy = new Stress[nodalPressures.Count];
        for (int i = 0; i < nodalPressures.Count; i++)
        {
            GeometryGuard.EnsureFinite(nodalPressures[i].Pascals, nameof(nodalPressures));
            copy[i] = nodalPressures[i];
        }

        return new AreaPressureLoad(
            id,
            loadCaseId,
            shellId,
            direction,
            AreaPressureDistribution.NodalVarying,
            Stress.Zero,
            Length.Zero,
            0.0,
            HydrostaticAxis.GlobalY,
            clampNegativeToZero: false,
            nodalPressures: copy);
    }

    /// <summary>
    /// Evaluates the scalar pressure intensity (in Pascals) at a 3D global point <c>(x, y, z)</c>
    /// with element shape function weights <paramref name="shapeFunctions"/>.
    /// </summary>
    public double EvaluatePascals(
        double globalXMeters,
        double globalYMeters,
        double globalZMeters,
        ReadOnlySpan<double> shapeFunctions)
    {
        switch (Distribution)
        {
            case AreaPressureDistribution.Uniform:
                return Pressure.Pascals;

            case AreaPressureDistribution.Hydrostatic:
                double coord = ElevationAxis switch
                {
                    HydrostaticAxis.GlobalX => globalXMeters,
                    HydrostaticAxis.GlobalY => globalYMeters,
                    HydrostaticAxis.GlobalZ => globalZMeters,
                    _ => globalYMeters,
                };
                double p = Pressure.Pascals + (PressureGradientNewtonsPerCubicMeter * (ReferenceElevation.Meters - coord));
                if (ClampNegativeToZero && p < 0.0)
                {
                    return 0.0;
                }

                return p;

            case AreaPressureDistribution.NodalVarying:
                if (NodalPressures is null || shapeFunctions.Length < NodalPressures.Count)
                {
                    return 0.0;
                }

                double sum = 0.0;
                for (int i = 0; i < NodalPressures.Count; i++)
                {
                    sum += shapeFunctions[i] * NodalPressures[i].Pascals;
                }

                return sum;

            default:
                return 0.0;
        }
    }
}
