using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers;

/// <summary>
/// Specifies the active dimensional space for linear static structural analysis.
/// </summary>
public enum AnalysisDimension
{
    /// <summary>Full 3D space frame/truss analysis (up to 6 DOFs per node: Dx, Dy, Dz, Rx, Ry, Rz).</summary>
    Space3D = 0,

    /// <summary>2D X-Y plane frame/truss analysis (up to 3 DOFs per node: Dx, Dy, Rz).</summary>
    PlaneXY2D = 1,
}

/// <summary>
/// Configuration options for <see cref="LinearStaticSolver"/>.
/// </summary>
public sealed record LinearStaticOptions
{
    /// <summary>Gets the default linear static analysis options (3D space analysis, 11 stations per member).</summary>
    public static LinearStaticOptions Default { get; } = new();

    /// <summary>Gets the active dimensional space for the analysis.</summary>
    public AnalysisDimension Dimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>
    /// Gets the number of equally spaced evaluation stations along each member (including both ends <c>0</c> and <c>L</c>).
    /// Must be at least 2; defaults to 11 (10 equal segments).
    /// </summary>
    public int MemberStations { get; init; } = 11;

    /// <summary>Gets the underlying sparse direct solver configuration.</summary>
    public SparseSolverOptions SparseSolverOptions { get; init; } = SparseSolverOptions.Default;

    /// <summary>
    /// Gets optional partial end-release spring stiffnesses keyed by <see cref="FrameMember.Id"/>.
    /// </summary>
    public IReadOnlyDictionary<string, (PartialEndReleaseStiffnesses Start, PartialEndReleaseStiffnesses End)>?
        PartialReleasesByMemberId { get; init; }
}

/// <summary>
/// Represents the 6 global displacements and rotations at a structural node in canonical SI units.
/// </summary>
/// <param name="NodeId">The node identifier.</param>
/// <param name="Dx">Global X translation.</param>
/// <param name="Dy">Global Y translation.</param>
/// <param name="Dz">Global Z translation.</param>
/// <param name="Rx">Global X rotation.</param>
/// <param name="Ry">Global Y rotation.</param>
/// <param name="Rz">Global Z rotation.</param>
public sealed record NodalDisplacement(
    string NodeId,
    Length Dx,
    Length Dy,
    Length Dz,
    Angle Rx,
    Angle Ry,
    Angle Rz);

/// <summary>
/// Represents the 6 global support reaction forces and moments at a supported node in canonical SI units.
/// </summary>
/// <param name="NodeId">The supported node identifier.</param>
/// <param name="Fx">Global X reaction force.</param>
/// <param name="Fy">Global Y reaction force.</param>
/// <param name="Fz">Global Z reaction force.</param>
/// <param name="Mx">Global X reaction moment.</param>
/// <param name="My">Global Y reaction moment.</param>
/// <param name="Mz">Global Z reaction moment.</param>
public sealed record SupportReaction(
    string NodeId,
    Force Fx,
    Force Fy,
    Force Fz,
    Moment Mx,
    Moment My,
    Moment Mz);

/// <summary>
/// Represents the 12 local nodal end forces exerted by the start (I) and end (J) nodes onto a member.
/// </summary>
public sealed record MemberEndForces(
    string MemberId,
    Force FxI,
    Force FyI,
    Force FzI,
    Moment MxI,
    Moment MyI,
    Moment MzI,
    Force FxJ,
    Force FyJ,
    Force FzJ,
    Moment MxJ,
    Moment MyJ,
    Moment MzJ);

/// <summary>
/// Represents internal section forces, moments, and local deflections at a single station along a member.
/// </summary>
/// <param name="Position">Distance <c>x</c> measured from start node I.</param>
/// <param name="RelativePosition">Normalized distance <c>x / L</c> in <c>[0, 1]</c>.</param>
/// <param name="AxialForce">Internal axial force <c>N(x)</c> (positive = tension, negative = compression).</param>
/// <param name="ShearY">Internal shear force <c>V_y(x)</c> along local Y.</param>
/// <param name="ShearZ">Internal shear force <c>V_z(x)</c> along local Z.</param>
/// <param name="Torsion">Internal torsional moment <c>T(x)</c> about local X.</param>
/// <param name="MomentY">Internal bending moment <c>M_y(x)</c> about local Y.</param>
/// <param name="MomentZ">Internal bending moment <c>M_z(x)</c> about local Z.</param>
/// <param name="LocalU">Local axial displacement <c>u(x)</c>.</param>
/// <param name="LocalV">Local transverse displacement <c>v(x)</c> along local Y.</param>
/// <param name="LocalW">Local transverse displacement <c>w(x)</c> along local Z.</param>
public sealed record MemberStationResult(
    Length Position,
    double RelativePosition,
    Force AxialForce,
    Force ShearY,
    Force ShearZ,
    Moment Torsion,
    Moment MomentY,
    Moment MomentZ,
    Length LocalU,
    Length LocalV,
    Length LocalW);

/// <summary>
/// Aggregates recovered end forces and multi-station internal forces and deflections along a single member.
/// </summary>
public sealed record MemberResult
{
    /// <summary>Gets the member identifier.</summary>
    public string MemberId { get; }

    /// <summary>Gets the total node-to-node member length.</summary>
    public Length Length { get; }

    /// <summary>Gets the 12 local end forces at nodes I and J.</summary>
    public MemberEndForces EndForces { get; }

    /// <summary>Gets the ordered multi-station internal forces and local deflections along <c>[0, L]</c>.</summary>
    public IReadOnlyList<MemberStationResult> Stations { get; }

    /// <summary>
    /// Initializes a new <see cref="MemberResult"/>.
    /// </summary>
    public MemberResult(
        string memberId,
        Length length,
        MemberEndForces endForces,
        IReadOnlyList<MemberStationResult> stations)
    {
        MemberId = memberId ?? throw new ArgumentNullException(nameof(memberId));
        Length = length;
        EndForces = endForces ?? throw new ArgumentNullException(nameof(endForces));
        Stations = stations ?? throw new ArgumentNullException(nameof(stations));
    }

    /// <summary>Gets the maximum (most tensile) axial force across all stations.</summary>
    public Force MaxAxialForce => Stations.Count == 0
        ? Force.Zero
        : Force.FromNewtons(Stations.Max(s => s.AxialForce.Newtons));

    /// <summary>Gets the minimum (most compressive) axial force across all stations.</summary>
    public Force MinAxialForce => Stations.Count == 0
        ? Force.Zero
        : Force.FromNewtons(Stations.Min(s => s.AxialForce.Newtons));

    /// <summary>Gets the maximum absolute shear force along local Y across all stations.</summary>
    public Force MaxAbsShearY => Stations.Count == 0
        ? Force.Zero
        : Force.FromNewtons(Stations.Max(s => Math.Abs(s.ShearY.Newtons)));

    /// <summary>Gets the maximum absolute shear force along local Z across all stations.</summary>
    public Force MaxAbsShearZ => Stations.Count == 0
        ? Force.Zero
        : Force.FromNewtons(Stations.Max(s => Math.Abs(s.ShearZ.Newtons)));

    /// <summary>Gets the maximum absolute bending moment about local Y across all stations.</summary>
    public Moment MaxAbsMomentY => Stations.Count == 0
        ? Moment.Zero
        : Moment.FromNewtonMeters(Stations.Max(s => Math.Abs(s.MomentY.NewtonMeters)));

    /// <summary>Gets the maximum absolute bending moment about local Z across all stations.</summary>
    public Moment MaxAbsMomentZ => Stations.Count == 0
        ? Moment.Zero
        : Moment.FromNewtonMeters(Stations.Max(s => Math.Abs(s.MomentZ.NewtonMeters)));

    /// <summary>Gets the maximum absolute torsional moment across all stations.</summary>
    public Moment MaxAbsTorsion => Stations.Count == 0
        ? Moment.Zero
        : Moment.FromNewtonMeters(Stations.Max(s => Math.Abs(s.Torsion.NewtonMeters)));

    /// <summary>Gets the maximum absolute transverse deflection along local Y across all stations.</summary>
    public Length MaxAbsDeflectionY => Stations.Count == 0
        ? Length.Zero
        : Length.FromMeters(Stations.Max(s => Math.Abs(s.LocalV.Meters)));

    /// <summary>Gets the maximum absolute transverse deflection along local Z across all stations.</summary>
    public Length MaxAbsDeflectionZ => Stations.Count == 0
        ? Length.Zero
        : Length.FromMeters(Stations.Max(s => Math.Abs(s.LocalW.Meters)));
}

/// <summary>
/// Contains the complete solved linear static results for a single load case or load combination.
/// </summary>
public sealed record LoadCaseResult(
    string LoadCaseId,
    bool IsSuccess,
    double RelativeResidualNorm,
    IReadOnlyDictionary<string, NodalDisplacement> Displacements,
    IReadOnlyDictionary<string, SupportReaction> Reactions,
    IReadOnlyDictionary<string, MemberResult> MemberResults,
    IReadOnlyList<SolverDiagnostic> Diagnostics,
    IReadOnlyDictionary<string, ShellElementResult>? ShellResults = null)
{
    private static readonly IReadOnlyDictionary<string, ShellElementResult> EmptyShellResults =
        new Dictionary<string, ShellElementResult>();

    /// <summary>Gets the recovered shell element stress and moment results keyed by <see cref="ShellElement.Id"/>.</summary>
    public IReadOnlyDictionary<string, ShellElementResult> ShellResults { get; init; } =
        ShellResults ?? EmptyShellResults;
}

/// <summary>
/// Aggregates validation, factorization diagnostics, primary load case results, and load combination results
/// for a complete linear static structural analysis run.
/// </summary>
public sealed record LinearStaticAnalysisResult(
    bool IsSuccess,
    ModelValidationResult ValidationResult,
    IReadOnlyList<SolverDiagnostic> FactorizationDiagnostics,
    int OriginalBandwidth,
    int ReorderedBandwidth,
    int FactorNonZeroCount,
    IReadOnlyDictionary<string, LoadCaseResult> LoadCaseResults,
    IReadOnlyDictionary<string, LoadCaseResult> LoadCombinationResults);
