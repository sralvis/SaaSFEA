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
