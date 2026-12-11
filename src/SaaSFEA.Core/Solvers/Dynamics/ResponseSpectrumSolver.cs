using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers.Dynamics;

/// <summary>
/// Specifies the modal combination rule used in Response Spectrum Analysis.
/// </summary>
public enum ModalCombinationMethod
{
    /// <summary>
    /// Square Root of Sum of Squares (SRSS): <c>R = sqrt(Σ R_i²)</c>.
    /// Appropriate when all participating natural frequencies are well separated.
    /// </summary>
    Srss = 0,

    /// <summary>
    /// Complete Quadratic Combination (CQC, Wilson–Der Kiureghian 1981):
    /// <c>R = sqrt(Σ_i Σ_j ρ_ij * R_i * R_j)</c>, accounting for cross-modal correlation
    /// between closely spaced modes in 3D coupled structures.
    /// </summary>
    Cqc = 1,
}

/// <summary>
/// Represents a single <c>(Period, Spectral Acceleration)</c> point on a response spectrum curve.
/// </summary>
/// <param name="PeriodSeconds">Natural period <c>T</c> in seconds (<c>&gt;= 0</c>).</param>
/// <param name="SpectralAccelerationG">Spectral acceleration <c>S_a(T)</c> in multiples of standard gravity <c>g</c> (<c>&gt;= 0</c>).</param>
public readonly record struct ResponseSpectrumPoint(double PeriodSeconds, double SpectralAccelerationG);

/// <summary>
/// Piecewise-linear seismic design or site-specific acceleration response spectrum <c>S_a(T)</c> in units of <c>g</c>.
/// </summary>
public sealed class ResponseSpectrumCurve
{
    private readonly ResponseSpectrumPoint[] _points;

    /// <summary>Gets the ordered spectrum definition points.</summary>
    public IReadOnlyList<ResponseSpectrumPoint> Points => _points;

    /// <summary>
    /// Initializes a <see cref="ResponseSpectrumCurve"/> from strictly ascending period points.
    /// </summary>
    /// <param name="points">One or more <see cref="ResponseSpectrumPoint"/> entries.</param>
    public ResponseSpectrumCurve(IEnumerable<ResponseSpectrumPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        ResponseSpectrumPoint[] arr = [.. points];
        if (arr.Length == 0)
        {
            throw new ArgumentException("Response spectrum must contain at least one point.", nameof(points));
        }

        double prevT = -1.0;
        for (int i = 0; i < arr.Length; i++)
        {
            GeometryGuard.EnsureNonNegative(arr[i].PeriodSeconds);
            GeometryGuard.EnsureNonNegative(arr[i].SpectralAccelerationG);
            if (arr[i].PeriodSeconds <= prevT)
            {
                throw new ArgumentException("Response spectrum periods must be strictly ascending.", nameof(points));
            }

            prevT = arr[i].PeriodSeconds;
        }

        _points = arr;
    }

    /// <summary>
    /// Evaluates the spectral acceleration <c>S_a(T)</c> in multiples of <c>g</c> using piecewise-linear interpolation
    /// (clamped to endpoint values outside the tabulated period range).
    /// </summary>
    /// <param name="periodSeconds">Modal natural period <c>T</c> in seconds.</param>
    /// <returns>Interpolated spectral acceleration in <c>g</c>.</returns>
    public double EvaluateG(double periodSeconds)
    {
        if (!double.IsFinite(periodSeconds) || periodSeconds < 0.0)
        {
            return 0.0;
        }

        if (periodSeconds <= _points[0].PeriodSeconds)
        {
            return _points[0].SpectralAccelerationG;
        }

        int last = _points.Length - 1;
        if (periodSeconds >= _points[last].PeriodSeconds)
        {
            return _points[last].SpectralAccelerationG;
        }

        for (int i = 0; i < last; i++)
        {
            double t0 = _points[i].PeriodSeconds;
            double t1 = _points[i + 1].PeriodSeconds;
            if (periodSeconds <= t1)
            {
                double frac = (periodSeconds - t0) / (t1 - t0);
                return _points[i].SpectralAccelerationG + (frac * (_points[i + 1].SpectralAccelerationG - _points[i].SpectralAccelerationG));
            }
        }

        return _points[last].SpectralAccelerationG;
    }

    /// <summary>
    /// Creates a flat constant-acceleration response spectrum <c>S_a(T) = accelerationG</c>.
    /// </summary>
    public static ResponseSpectrumCurve CreateConstant(double accelerationG)
    {
        GeometryGuard.EnsureNonNegative(accelerationG);
        return new ResponseSpectrumCurve([new ResponseSpectrumPoint(0.0, accelerationG)]);
    }

    /// <summary>
    /// Creates a standard ASCE 7-22 design response spectrum from <c>S_DS</c>, <c>S_D1</c>, and <c>T_L</c>.
    /// </summary>
    /// <param name="sdsG">Design short-period spectral acceleration <c>S_DS</c> in <c>g</c> (&gt; 0).</param>
    /// <param name="sd1G">Design 1-second spectral acceleration <c>S_D1</c> in <c>g</c> (&gt; 0).</param>
    /// <param name="tlSeconds">Long-period transition period <c>T_L</c> in seconds (&gt; <c>S_D1 / S_DS</c>).</param>
    /// <param name="curvedSamples">Number of sample points along the <c>1/T</c> and <c>1/T²</c> descending branches.</param>
    public static ResponseSpectrumCurve CreateAsce722(
        double sdsG,
        double sd1G,
        double tlSeconds = 8.0,
        int curvedSamples = 32)
    {
        GeometryGuard.EnsurePositive(sdsG);
        GeometryGuard.EnsurePositive(sd1G);
        GeometryGuard.EnsurePositive(tlSeconds);
        if (curvedSamples < 4)
        {
            throw new ArgumentOutOfRangeException(nameof(curvedSamples), curvedSamples, "curvedSamples must be at least 4.");
        }

        double ts = sd1G / sdsG;
        double t0 = 0.2 * ts;
        double tl = Math.Max(tlSeconds, ts + 0.1);

        var pts = new List<ResponseSpectrumPoint>(curvedSamples + 4)
        {
            new(0.0, 0.4 * sdsG),
            new(t0, sdsG),
            new(ts, sdsG),
        };

        int n1 = curvedSamples / 2;
        for (int i = 1; i <= n1; i++)
        {
            double t = ts + ((tl - ts) * i / n1);
            pts.Add(new ResponseSpectrumPoint(t, sd1G / t));
        }

        int n2 = curvedSamples - n1;
        double tMax = tl * 2.0;
        for (int i = 1; i <= n2; i++)
        {
            double t = tl + ((tMax - tl) * i / n2);
            pts.Add(new ResponseSpectrumPoint(t, sd1G * tl / (t * t)));
        }

        return new ResponseSpectrumCurve(pts);
    }
}

/// <summary>
/// Configuration options for <see cref="ResponseSpectrumSolver"/>.
/// </summary>
public sealed record ResponseSpectrumOptions
{
    /// <summary>Gets the acceleration response spectrum curve <c>S_a(T)</c> in multiples of <c>g</c>.</summary>
    public required ResponseSpectrumCurve Spectrum { get; init; }

    /// <summary>Gets the modal combination method (SRSS or CQC; defaults to CQC).</summary>
    public ModalCombinationMethod CombinationMethod { get; init; } = ModalCombinationMethod.Cqc;

    /// <summary>Gets the uniform viscous modal damping ratio <c>ζ</c> in <c>(0, 1)</c> (defaults to <c>0.05</c> = 5%).</summary>
    public double DampingRatio { get; init; } = 0.05;

    /// <summary>
    /// Gets an optional per-mode damping selector receiving the 1-based mode number and returning <c>ζ_i</c>.
    /// When <see langword="null"/>, <see cref="DampingRatio"/> is used for all modes.
    /// </summary>
    public Func<int, double>? ModeDampingSelector { get; init; }

    /// <summary>
    /// Gets the global seismic excitation direction vector <c>(dx, dy, dz)</c>.
    /// Defaults to unit global X <c>(1, 0, 0)</c>.
    /// </summary>
    public (double X, double Y, double Z) ExcitationDirection { get; init; } = (1.0, 0.0, 0.0);

    /// <summary>
    /// Gets an additional response spectrum scale factor (e.g., <c>I_e / R</c> per ASCE 7; defaults to <c>1.0</c>).
    /// </summary>
    public double ScaleFactor { get; init; } = 1.0;

    /// <summary>
    /// Gets the number of equally spaced evaluation stations along each frame member (defaults to 11).
    /// </summary>
    public int MemberStations { get; init; } = 11;
}

/// <summary>
/// Per-mode scalar response spectrum summary for a single elastic vibration mode.
/// </summary>
public sealed record ModalSpectrumContribution(
    int ModeNumber,
    double PeriodSeconds,
    double CircularFrequencyRadPerSec,
    double DampingRatio,
    double SpectralAccelerationMps2,
    double DirectionalParticipationFactor,
    double ModalDisplacementAmplitude,
    double ModalBaseShearXNewtons,
    double ModalBaseShearYNewtons,
    double ModalBaseShearZNewtons);

/// <summary>
/// Complete combined dynamic response returned by <see cref="ResponseSpectrumSolver"/>.
/// All combined response quantities are non-negative envelopes produced by SRSS or CQC combination.
/// </summary>
public sealed record ResponseSpectrumResult
{
    /// <summary>Gets whether the response spectrum analysis succeeded.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Gets the modal combination method used (SRSS or CQC).</summary>
    public ModalCombinationMethod CombinationMethod { get; init; }

    /// <summary>Gets the combined global base shear along X in Newtons.</summary>
    public double BaseShearXNewtons { get; init; }

    /// <summary>Gets the combined global base shear along Y in Newtons.</summary>
    public double BaseShearYNewtons { get; init; }

    /// <summary>Gets the combined global base shear along Z in Newtons.</summary>
    public double BaseShearZNewtons { get; init; }

    /// <summary>Gets the individual modal contributions prior to combination.</summary>
    public required IReadOnlyList<ModalSpectrumContribution> ModalContributions { get; init; }

    /// <summary>Gets the combined peak nodal displacement envelopes keyed by node ID.</summary>
    public required IReadOnlyDictionary<string, NodalDisplacement> Displacements { get; init; }

    /// <summary>Gets the combined peak support reaction envelopes keyed by supported node ID.</summary>
    public required IReadOnlyDictionary<string, SupportReaction> Reactions { get; init; }

    /// <summary>Gets the combined peak member end-force and station-force envelopes keyed by member ID.</summary>
    public required IReadOnlyDictionary<string, MemberResult> MemberResults { get; init; }
}

/// <summary>
/// Performs Response Spectrum Analysis (RSA) on a solved <see cref="ModalAnalysisResult"/> using
/// Square Root of Sum of Squares (SRSS) or Complete Quadratic Combination (CQC, Wilson–Der Kiureghian 1981)
/// to compute combined peak base shears, nodal displacements, support reactions, and member internal forces.
/// </summary>
public static class ResponseSpectrumSolver
{
    /// <summary>
    /// Computes the Wilson–Der Kiureghian (1981) CQC cross-modal correlation coefficient <c>ρ_ij</c>
    /// for two modes with circular frequencies <paramref name="omegaI"/>, <paramref name="omegaJ"/>
    /// and viscous damping ratios <paramref name="zetaI"/>, <paramref name="zetaJ"/>.
    /// </summary>
    /// <param name="omegaI">Circular frequency of mode <c>i</c> in rad/s (&gt; 0).</param>
    /// <param name="omegaJ">Circular frequency of mode <c>j</c> in rad/s (&gt; 0).</param>
    /// <param name="zetaI">Viscous damping ratio of mode <c>i</c> in <c>(0, 1)</c>.</param>
    /// <param name="zetaJ">Viscous damping ratio of mode <c>j</c> in <c>(0, 1)</c>.</param>
    /// <returns>The symmetric correlation coefficient <c>ρ_ij ∈ (0, 1]</c>.</returns>
    public static double ComputeCqcCorrelation(double omegaI, double omegaJ, double zetaI, double zetaJ)
    {
        GeometryGuard.EnsurePositive(omegaI);
        GeometryGuard.EnsurePositive(omegaJ);
        if (!double.IsFinite(zetaI) || zetaI <= 0.0 || zetaI >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(zetaI), zetaI, "Damping ratio must be strictly between 0 and 1.");
        }

        if (!double.IsFinite(zetaJ) || zetaJ <= 0.0 || zetaJ >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(zetaJ), zetaJ, "Damping ratio must be strictly between 0 and 1.");
        }

        double r = omegaJ / omegaI;
        double r2 = r * r;
        double oneMinusR2 = 1.0 - r2;
        double num = 8.0 * Math.Sqrt(zetaI * zetaJ) * (zetaI + (r * zetaJ)) * Math.Pow(r, 1.5);
        double den = (oneMinusR2 * oneMinusR2)
            + (4.0 * zetaI * zetaJ * r * (1.0 + r2))
            + (4.0 * ((zetaI * zetaI) + (zetaJ * zetaJ)) * r2);

        return den > 1e-30 ? num / den : 0.0;
    }

    /// <summary>
    /// Combines an array of signed modal response values <paramref name="modalResponses"/> into a single
    /// non-negative peak envelope using SRSS or CQC.
    /// </summary>
    /// <param name="modalResponses">Signed response values for each participating mode.</param>
    /// <param name="circularFrequencies">Circular frequencies <c>ω_i</c> (rad/s) matching <paramref name="modalResponses"/>.</param>
    /// <param name="dampingRatios">Viscous damping ratios <c>ζ_i</c> matching <paramref name="modalResponses"/>.</param>
    /// <param name="method">SRSS or CQC combination rule.</param>
    /// <returns>The combined non-negative peak response value.</returns>
    public static double CombineModalResponses(
        ReadOnlySpan<double> modalResponses,
        ReadOnlySpan<double> circularFrequencies,
        ReadOnlySpan<double> dampingRatios,
        ModalCombinationMethod method)
    {
        int m = modalResponses.Length;
        if (circularFrequencies.Length != m || dampingRatios.Length != m)
        {
            throw new ArgumentException("Modal responses, frequencies, and damping arrays must have identical length.");
        }

        if (m == 0)
        {
            return 0.0;
        }

        if (method == ModalCombinationMethod.Srss)
        {
            double sumSq = 0.0;
            for (int i = 0; i < m; i++)
            {
                sumSq += modalResponses[i] * modalResponses[i];
            }

            return Math.Sqrt(sumSq);
        }

        double total = 0.0;
        for (int i = 0; i < m; i++)
        {
            double ri = modalResponses[i];
            total += ri * ri;
            for (int j = i + 1; j < m; j++)
            {
                double rho = ComputeCqcCorrelation(
                    circularFrequencies[i], circularFrequencies[j], dampingRatios[i], dampingRatios[j]);
                total += 2.0 * rho * ri * modalResponses[j];
            }
        }

        return Math.Sqrt(Math.Max(total, 0.0));
    }

    /// <summary>
    /// Evaluates the response spectrum combination from a previously solved <see cref="ModalAnalysisResult"/>.
    /// </summary>
    /// <param name="modalResult">A successful <see cref="ModalAnalysisResult"/>.</param>
    /// <param name="options">Response spectrum curve, direction, damping, and combination options.</param>
    /// <returns>A <see cref="ResponseSpectrumResult"/> containing combined peak responses.</returns>
    public static ResponseSpectrumResult Solve(
        ModalAnalysisResult modalResult,
        ResponseSpectrumOptions options)
    {
        ArgumentNullException.ThrowIfNull(modalResult);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Spectrum);

        if (!double.IsFinite(options.DampingRatio) || options.DampingRatio <= 0.0 || options.DampingRatio >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.DampingRatio, "DampingRatio must be in (0, 1).");
        }

        if (!double.IsFinite(options.ScaleFactor) || options.ScaleFactor < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.ScaleFactor, "ScaleFactor must be finite and non-negative.");
        }

        if (options.MemberStations < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MemberStations, "MemberStations must be at least 2.");
        }

        if (!modalResult.IsSuccess || modalResult.Context is null)
        {
            return new ResponseSpectrumResult
            {
                IsSuccess = false,
                CombinationMethod = options.CombinationMethod,
                ModalContributions = [],
                Displacements = new Dictionary<string, NodalDisplacement>(),
                Reactions = new Dictionary<string, SupportReaction>(),
                MemberResults = new Dictionary<string, MemberResult>(),
            };
        }

        DynamicAssemblyContext ctx = modalResult.Context;
        double g = ctx.Model.Metadata.GravityMetersPerSecondSquared;
        (double dx, double dy, double dz) = options.ExcitationDirection;

        // Filter to elastic modes (omega > 0)
        var elasticModes = new List<ModalModeResult>(modalResult.Modes.Count);
        foreach (ModalModeResult mode in modalResult.Modes)
        {
            if (!mode.IsRigidBodyMode && mode.CircularFrequencyRadPerSec > 0.0)
            {
                elasticModes.Add(mode);
            }
        }

        int mCount = elasticModes.Count;
        if (mCount == 0)
        {
            return new ResponseSpectrumResult
            {
                IsSuccess = true,
                CombinationMethod = options.CombinationMethod,
                ModalContributions = [],
                Displacements = new Dictionary<string, NodalDisplacement>(),
                Reactions = new Dictionary<string, SupportReaction>(),
                MemberResults = new Dictionary<string, MemberResult>(),
            };
        }

        // Precompute modal frequencies, damping ratios, correlation matrix rho_ij, and modal amplitudes q_n
        var omegas = new double[mCount];
        var zetas = new double[mCount];
        var contributions = new List<ModalSpectrumContribution>(mCount);
        var modeBaseShearX = new double[mCount];
        var modeBaseShearY = new double[mCount];
        var modeBaseShearZ = new double[mCount];

        int nodeCount = ctx.OrderedNodes.Count;
        int fullDofCount = nodeCount * 6;
        var modalFullDisps = new double[mCount][];
        var modalReactionsByNode = new Dictionary<string, double[][]>(ctx.SupportsByNode.Count, StringComparer.Ordinal);
        foreach (string nid in ctx.SupportsByNode.Keys)
        {
            modalReactionsByNode[nid] = Allocate2D(6, mCount);
        }

        var modalMemberResults = new List<Dictionary<string, MemberResult>>(mCount);
        var zeroResolved = new ResolvedMemberLoads([], [], 0.0, 0.0, 0.0);
        var zeroF0 = new double[12];
        var scaledReduced = new double[ctx.ConstraintMap.ReducedDofCount];
        var dElemGlobal = new double[12];
        var dElemNodeLocal = new double[12];
        var dElemClearNodal = new double[12];
        var dElemClearFull = new double[12];
        var fEndNodeLocal = new double[12];
        var fEndGlobal = new double[12];
        var nodalInternalGlobal = new double[fullDofCount];
        var dShellGlobal24 = new double[24];

        for (int mi = 0; mi < mCount; mi++)
        {
            ModalModeResult mode = elasticModes[mi];
            double omega = mode.CircularFrequencyRadPerSec;
            double zeta = options.ModeDampingSelector?.Invoke(mode.ModeNumber) ?? options.DampingRatio;
            omegas[mi] = omega;
            zetas[mi] = zeta;

            double saMps2 = options.Spectrum.EvaluateG(mode.PeriodSeconds) * g * options.ScaleFactor;
            double gammaDir = (dx * mode.ParticipationFactorX)
                            + (dy * mode.ParticipationFactorY)
                            + (dz * mode.ParticipationFactorZ);
            double qn = gammaDir * saMps2 / (omega * omega);

            double vbX = mode.ParticipationFactorX * gammaDir * saMps2;
            double vbY = mode.ParticipationFactorY * gammaDir * saMps2;
            double vbZ = mode.ParticipationFactorZ * gammaDir * saMps2;
            modeBaseShearX[mi] = vbX;
            modeBaseShearY[mi] = vbY;
            modeBaseShearZ[mi] = vbZ;

            contributions.Add(new ModalSpectrumContribution(
                mode.ModeNumber,
                mode.PeriodSeconds,
                omega,
                zeta,
                saMps2,
                gammaDir,
                qn,
                vbX,
                vbY,
                vbZ));

            // Expand modal displacement vector u_n = q_n * phi_n
            for (int r = 0; r < scaledReduced.Length; r++)
            {
                scaledReduced[r] = qn * mode.ReducedEigenvector[r];
            }

            var fullDisp = new double[fullDofCount];
            ctx.ConstraintMap.ExpandDisplacements(scaledReduced, fullDisp);
            modalFullDisps[mi] = fullDisp;

            // Recover modal member forces and accumulate global internal forces for modal reactions
            Array.Clear(nodalInternalGlobal);
            var memberResMap = new Dictionary<string, MemberResult>(ctx.PreparedMembers.Count, StringComparer.Ordinal);

            foreach (DynamicAssemblyContext.PreparedMember pm in ctx.PreparedMembers)
            {
                int startBase = ctx.NodeIndexLookup[pm.Member.StartNodeId] * 6;
                int endBase = ctx.NodeIndexLookup[pm.Member.EndNodeId] * 6;
                for (int d = 0; d < 6; d++)
                {
                    dElemGlobal[d] = fullDisp[startBase + d];
                    dElemGlobal[6 + d] = fullDisp[endBase + d];
                }

                pm.Transform.GlobalToLocalVector12(dElemGlobal, dElemNodeLocal);

                for (int r = 0; r < 12; r++)
                {
                    double sum = 0.0;
                    int rowOffset = r * 12;
                    for (int c = 0; c < 12; c++)
                    {
                        sum += pm.KLocalNode12x12[rowOffset + c] * dElemNodeLocal[c];
                    }

                    fEndNodeLocal[r] = sum;
                }

                pm.Transform.LocalToGlobalVector12(fEndNodeLocal, fEndGlobal);
                for (int d = 0; d < 6; d++)
                {
                    nodalInternalGlobal[startBase + d] += fEndGlobal[d];
                    nodalInternalGlobal[endBase + d] += fEndGlobal[6 + d];
                }

                RigidOffsetTransformation.TransformDisplacementVector12(
                    dElemNodeLocal,
                    pm.Member.RigidOffsets.StartOffset.Meters,
                    pm.Member.RigidOffsets.EndOffset.Meters,
                    dElemClearNodal);

                pm.Condensation.RecoverElementDisplacements(dElemClearNodal, zeroF0, dElemClearFull);

                memberResMap[pm.Member.Id] = MemberForceRecovery.Recover(
                    pm.Member.Id,
                    pm.Member.MemberType,
                    pm.Transform.LengthMeters,
                    pm.Member.RigidOffsets.StartOffset.Meters,
                    pm.Member.RigidOffsets.EndOffset.Meters,
                    pm.Material.LongitudinalElasticModulus.Pascals,
                    pm.Material.EffectiveShearModulus.Pascals,
                    pm.Section.Area.SquareMeters,
                    pm.Section.InertiaY.MetersToFourth,
                    pm.Section.InertiaZ.MetersToFourth,
                    pm.Section.ShearAreaY.SquareMeters,
                    pm.Section.ShearAreaZ.SquareMeters,
                    pm.Material.LongitudinalThermalExpansion,
                    pm.PhiY,
                    pm.PhiZ,
                    dElemNodeLocal,
                    dElemClearFull,
                    fEndNodeLocal,
                    zeroF0,
                    zeroResolved,
                    options.MemberStations);
            }

            foreach (DynamicAssemblyContext.PreparedShell ps in ctx.PreparedShells)
            {
                int nNodes = ps.Nodes.Length;
                int nDofs = nNodes * 6;
                for (int i = 0; i < nNodes; i++)
                {
                    int nBase = ctx.NodeIndexLookup[ps.Nodes[i].Id] * 6;
                    for (int d = 0; d < 6; d++)
                    {
                        dShellGlobal24[(i * 6) + d] = fullDisp[nBase + d];
                    }
                }

                for (int r = 0; r < nDofs; r++)
                {
                    double sum = 0.0;
                    int rowOffset = r * nDofs;
                    for (int c = 0; c < nDofs; c++)
                    {
                        sum += ps.KGlobal[rowOffset + c] * dShellGlobal24[c];
                    }

                    int nodeIdx = r / 6;
                    int dofIdx = r % 6;
                    int nBase = ctx.NodeIndexLookup[ps.Nodes[nodeIdx].Id] * 6;
                    nodalInternalGlobal[nBase + dofIdx] += sum;
                }
            }

            modalMemberResults.Add(memberResMap);

            foreach ((string nodeId, DynamicAssemblyContext.SupportAggregate sup) in ctx.SupportsByNode)
            {
                int nBase = ctx.NodeIndexLookup[nodeId] * 6;
                double[][] nodeReacts = modalReactionsByNode[nodeId];
                for (int d = 0; d < 6; d++)
                {
                    var dof = (StructuralDof)d;
                    if (!DynamicAssemblyContext.IsDofActiveInDimension(dof, ctx.Dimension))
                    {
                        continue;
                    }

                    if (sup.IsRestrained(dof))
                    {
                        nodeReacts[d][mi] = nodalInternalGlobal[nBase + d];
                    }
                    else
                    {
                        double ks = sup.GetSpring(dof);
                        if (ks > 0.0)
                        {
                            nodeReacts[d][mi] = -ks * fullDisp[nBase + d];
                        }
                    }
                }
            }
        }

        // Precompute symmetric correlation matrix rho[i, j] once for fast CQC combinations
        var rhoMatrix = BuildCorrelationMatrix(omegas, zetas, options.CombinationMethod);

        // Combine base shears
        double combBaseShearX = CombineWithMatrix(modeBaseShearX, rhoMatrix);
        double combBaseShearY = CombineWithMatrix(modeBaseShearY, rhoMatrix);
        double combBaseShearZ = CombineWithMatrix(modeBaseShearZ, rhoMatrix);

        // Combine nodal displacements
        var combinedDisps = new Dictionary<string, NodalDisplacement>(nodeCount, StringComparer.Ordinal);
        var buf = new double[mCount];
        for (int ni = 0; ni < nodeCount; ni++)
        {
            string nodeId = ctx.OrderedNodes[ni].Id;
            int b = ni * 6;
            double[] c = new double[6];
            for (int d = 0; d < 6; d++)
            {
                for (int mi = 0; mi < mCount; mi++)
                {
                    buf[mi] = modalFullDisps[mi][b + d];
                }

                c[d] = CombineWithMatrix(buf, rhoMatrix);
            }

            combinedDisps[nodeId] = new NodalDisplacement(
                nodeId,
                Length.FromMeters(c[0]),
                Length.FromMeters(c[1]),
                Length.FromMeters(c[2]),
                Angle.FromRadians(c[3]),
                Angle.FromRadians(c[4]),
                Angle.FromRadians(c[5]));
        }

        // Combine support reactions
        var combinedReacts = new Dictionary<string, SupportReaction>(ctx.SupportsByNode.Count, StringComparer.Ordinal);
        foreach ((string nodeId, double[][] nodeReacts) in modalReactionsByNode)
        {
            combinedReacts[nodeId] = new SupportReaction(
                nodeId,
                Force.FromNewtons(CombineWithMatrix(nodeReacts[0], rhoMatrix)),
                Force.FromNewtons(CombineWithMatrix(nodeReacts[1], rhoMatrix)),
                Force.FromNewtons(CombineWithMatrix(nodeReacts[2], rhoMatrix)),
                Moment.FromNewtonMeters(CombineWithMatrix(nodeReacts[3], rhoMatrix)),
                Moment.FromNewtonMeters(CombineWithMatrix(nodeReacts[4], rhoMatrix)),
                Moment.FromNewtonMeters(CombineWithMatrix(nodeReacts[5], rhoMatrix)));
        }

        // Combine member results (end forces + station forces/deflections)
        var combinedMembers = new Dictionary<string, MemberResult>(ctx.PreparedMembers.Count, StringComparer.Ordinal);
        foreach (DynamicAssemblyContext.PreparedMember pm in ctx.PreparedMembers)
        {
            string mid = pm.Member.Id;
            MemberResult first = modalMemberResults[0][mid];
            int stCount = first.Stations.Count;

            double CombEnd(Func<MemberEndForces, double> sel)
            {
                for (int mi = 0; mi < mCount; mi++) buf[mi] = sel(modalMemberResults[mi][mid].EndForces);
                return CombineWithMatrix(buf, rhoMatrix);
            }

            var endForces = new MemberEndForces(
                mid,
                Force.FromNewtons(CombEnd(e => e.FxI.Newtons)),
                Force.FromNewtons(CombEnd(e => e.FyI.Newtons)),
                Force.FromNewtons(CombEnd(e => e.FzI.Newtons)),
                Moment.FromNewtonMeters(CombEnd(e => e.MxI.NewtonMeters)),
                Moment.FromNewtonMeters(CombEnd(e => e.MyI.NewtonMeters)),
                Moment.FromNewtonMeters(CombEnd(e => e.MzI.NewtonMeters)),
                Force.FromNewtons(CombEnd(e => e.FxJ.Newtons)),
                Force.FromNewtons(CombEnd(e => e.FyJ.Newtons)),
                Force.FromNewtons(CombEnd(e => e.FzJ.Newtons)),
                Moment.FromNewtonMeters(CombEnd(e => e.MxJ.NewtonMeters)),
                Moment.FromNewtonMeters(CombEnd(e => e.MyJ.NewtonMeters)),
                Moment.FromNewtonMeters(CombEnd(e => e.MzJ.NewtonMeters)));

            var stations = new MemberStationResult[stCount];
            for (int s = 0; s < stCount; s++)
            {
                int idx = s;
                double CombSt(Func<MemberStationResult, double> sel)
                {
                    for (int mi = 0; mi < mCount; mi++) buf[mi] = sel(modalMemberResults[mi][mid].Stations[idx]);
                    return CombineWithMatrix(buf, rhoMatrix);
                }

                stations[s] = new MemberStationResult(
                    first.Stations[s].Position,
                    first.Stations[s].RelativePosition,
                    Force.FromNewtons(CombSt(st => st.AxialForce.Newtons)),
                    Force.FromNewtons(CombSt(st => st.ShearY.Newtons)),
                    Force.FromNewtons(CombSt(st => st.ShearZ.Newtons)),
                    Moment.FromNewtonMeters(CombSt(st => st.Torsion.NewtonMeters)),
                    Moment.FromNewtonMeters(CombSt(st => st.MomentY.NewtonMeters)),
                    Moment.FromNewtonMeters(CombSt(st => st.MomentZ.NewtonMeters)),
                    Length.FromMeters(CombSt(st => st.LocalU.Meters)),
                    Length.FromMeters(CombSt(st => st.LocalV.Meters)),
                    Length.FromMeters(CombSt(st => st.LocalW.Meters)));
            }

            combinedMembers[mid] = new MemberResult(mid, first.Length, endForces, stations);
        }

        return new ResponseSpectrumResult
        {
            IsSuccess = true,
            CombinationMethod = options.CombinationMethod,
            BaseShearXNewtons = combBaseShearX,
            BaseShearYNewtons = combBaseShearY,
            BaseShearZNewtons = combBaseShearZ,
            ModalContributions = contributions,
            Displacements = combinedDisps,
            Reactions = combinedReacts,
            MemberResults = combinedMembers,
        };
    }

    private static double[,] BuildCorrelationMatrix(double[] omegas, double[] zetas, ModalCombinationMethod method)
    {
        int m = omegas.Length;
        var rho = new double[m, m];
        for (int i = 0; i < m; i++)
        {
            rho[i, i] = 1.0;
            if (method == ModalCombinationMethod.Cqc)
            {
                for (int j = i + 1; j < m; j++)
                {
                    double c = ComputeCqcCorrelation(omegas[i], omegas[j], zetas[i], zetas[j]);
                    rho[i, j] = c;
                    rho[j, i] = c;
                }
            }
        }

        return rho;
    }

    private static double CombineWithMatrix(ReadOnlySpan<double> r, double[,] rho)
    {
        int m = r.Length;
        double sum = 0.0;
        for (int i = 0; i < m; i++)
        {
            double ri = r[i];
            sum += ri * ri;
            for (int j = i + 1; j < m; j++)
            {
                double cij = rho[i, j];
                if (cij != 0.0)
                {
                    sum += 2.0 * cij * ri * r[j];
                }
            }
        }

        return Math.Sqrt(Math.Max(sum, 0.0));
    }

    private static double[][] Allocate2D(int rows, int cols)
    {
        var arr = new double[rows][];
        for (int r = 0; r < rows; r++)
        {
            arr[r] = new double[cols];
        }

        return arr;
    }
}
