using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Represents optional partial-release spring stiffnesses (in N/m for translations and N·m/rad for rotations)
/// at one end of a <see cref="FrameMember"/>. A <see langword="null"/> entry means no partial spring on that DOF;
/// a value of <c>0.0</c> denotes a full release, and a positive finite value denotes a semi-rigid series spring.
/// </summary>
public sealed record PartialEndReleaseStiffnesses(
    double? Kx = null,
    double? Ky = null,
    double? Kz = null,
    double? Krx = null,
    double? Kry = null,
    double? Krz = null)
{
    /// <summary>No partial releases on any DOF.</summary>
    public static PartialEndReleaseStiffnesses None { get; } = new();
}

/// <summary>
/// Holds the statically condensed <c>12x12</c> local stiffness matrix, condensed fixed-end force vector,
/// and exact back-substitution operator for recovering internal element-end displacements at released DOFs.
/// </summary>
public sealed class StaticCondensationResult
{
    private readonly double[] _condensedStiffness;
    private readonly double[] _condensedFixedEndForces;
    private readonly int[] _releasedIndices;
    private readonly int[] _retainedIndices;
    private readonly double[] _krrInv; // m x m
    private readonly double[] _krc;    // m x (12 - m)
    private readonly double[] _ks;     // m
    private readonly double[] _f0r;    // m
    private readonly bool[] _singularMode;

    internal StaticCondensationResult(
        double[] condensedStiffness,
        double[] condensedFixedEndForces,
        int[] releasedIndices,
        int[] retainedIndices,
        double[] krrInv,
        double[] krc,
        double[] ks,
        double[] f0r,
        bool[] singularMode)
    {
        _condensedStiffness = condensedStiffness;
        _condensedFixedEndForces = condensedFixedEndForces;
        _releasedIndices = releasedIndices;
        _retainedIndices = retainedIndices;
        _krrInv = krrInv;
        _krc = krc;
        _ks = ks;
        _f0r = f0r;
        _singularMode = singularMode;
    }

    /// <summary>Gets the condensed <c>12x12</c> row-major local stiffness matrix.</summary>
    public ReadOnlySpan<double> CondensedStiffness => _condensedStiffness;

    /// <summary>Gets the condensed 12-component local fixed-end force vector.</summary>
    public ReadOnlySpan<double> CondensedFixedEndForces => _condensedFixedEndForces;

    /// <summary>Gets whether any DOF was released (fully or partially).</summary>
    public bool HasReleases => _releasedIndices.Length > 0;

    /// <summary>
    /// Recovers the true internal clear-span element-end displacement vector <c>d_elem</c> (length 12)
    /// from the clear-span nodal displacement vector <paramref name="nodalClearDisplacements12"/>
    /// and the uncondensed fixed-end force vector <paramref name="uncondensedFixedEndForces12"/>
    /// for a given load case.
    /// </summary>
    /// <param name="nodalClearDisplacements12">Clear-span nodal displacements <c>H * d_node</c> (length 12).</param>
    /// <param name="uncondensedFixedEndForces12">Uncondensed clear-span fixed-end forces <c>f_0</c> for the load case (length 12).</param>
    /// <param name="elementClearDisplacements12">Destination span receiving the recovered clear-span element-end displacements (length 12).</param>
    public void RecoverElementDisplacements(
        ReadOnlySpan<double> nodalClearDisplacements12,
        ReadOnlySpan<double> uncondensedFixedEndForces12,
        Span<double> elementClearDisplacements12)
    {
        if (nodalClearDisplacements12.Length < 12 ||
            uncondensedFixedEndForces12.Length < 12 ||
            elementClearDisplacements12.Length < 12)
        {
            throw new ArgumentException("Displacement and force spans must have length at least 12.");
        }

        nodalClearDisplacements12[..12].CopyTo(elementClearDisplacements12);
        int m = _releasedIndices.Length;
        if (m == 0)
        {
            return;
        }

        int nc = _retainedIndices.Length;
        Span<double> rhs = stackalloc double[m];
        for (int a = 0; a < m; a++)
        {
            int ra = _releasedIndices[a];
            double val = (_ks[a] * nodalClearDisplacements12[ra]) - uncondensedFixedEndForces12[ra];
            int krcRow = a * nc;
            for (int b = 0; b < nc; b++)
            {
                val -= _krc[krcRow + b] * nodalClearDisplacements12[_retainedIndices[b]];
            }

            rhs[a] = val;
        }

        for (int a = 0; a < m; a++)
        {
            int ra = _releasedIndices[a];
            if (_singularMode[a])
            {
                elementClearDisplacements12[ra] = nodalClearDisplacements12[ra];
                continue;
            }

            double sum = 0.0;
            int invRow = a * m;
            for (int b = 0; b < m; b++)
            {
                sum += _krrInv[invRow + b] * rhs[b];
            }

            elementClearDisplacements12[ra] = sum;
        }
    }

    /// <summary>
    /// Condenses an arbitrary uncondensed clear-span fixed-end force vector <paramref name="uncondensedFixedEndForces12"/>
    /// using the precomputed condensation operator from this result.
    /// </summary>
    /// <param name="uncondensedFixedEndForces12">Uncondensed clear-span fixed-end forces <c>f_0</c> (length 12).</param>
    /// <param name="condensedFixedEndForces12">Destination span for condensed fixed-end forces (length 12).</param>
    public void CondenseForceVector(
        ReadOnlySpan<double> uncondensedFixedEndForces12,
        Span<double> condensedFixedEndForces12)
    {
        if (uncondensedFixedEndForces12.Length < 12 || condensedFixedEndForces12.Length < 12)
        {
            throw new ArgumentException("Force vector spans must have length at least 12.");
        }

        if (_releasedIndices.Length == 0)
        {
            uncondensedFixedEndForces12[..12].CopyTo(condensedFixedEndForces12);
            return;
        }

        int m = _releasedIndices.Length;
        int nc = _retainedIndices.Length;

        // Solve (K_rr + K_s) * z = f_0r
        Span<double> z = stackalloc double[m];
        for (int a = 0; a < m; a++)
        {
            if (_singularMode[a])
            {
                z[a] = 0.0;
                continue;
            }

            double sum = 0.0;
            int invRow = a * m;
            for (int b = 0; b < m; b++)
            {
                sum += _krrInv[invRow + b] * uncondensedFixedEndForces12[_releasedIndices[b]];
            }

            z[a] = sum;
        }

        condensedFixedEndForces12[..12].Clear();

        // Retained DOFs: f_c_cond = f_0c - K_cr * z  (where K_cr = K_rc^T)
        for (int b = 0; b < nc; b++)
        {
            int cb = _retainedIndices[b];
            double val = uncondensedFixedEndForces12[cb];
            for (int a = 0; a < m; a++)
            {
                val -= _krc[(a * nc) + b] * z[a];
            }

            condensedFixedEndForces12[cb] = val;
        }

        // Released/partial DOFs: f_r_cond = K_s * z (zero for full releases where K_s = 0)
        for (int a = 0; a < m; a++)
        {
            condensedFixedEndForces12[_releasedIndices[a]] = _ks[a] * z[a];
        }
    }
}

/// <summary>
/// Performs exact static condensation of <c>12x12</c> frame stiffness matrices and fixed-end force vectors
/// for full end releases (<see cref="EndReleases"/>) and partial semi-rigid end springs
/// (<see cref="PartialEndReleaseStiffnesses"/>).
/// </summary>
public static class StaticCondensation
{
    private const double RelativePivotTolerance = 1e-12;

    /// <summary>
    /// Condenses a <c>12x12</c> clear-span local stiffness matrix and optional fixed-end force vector
    /// for full and/or partial end releases at nodes I and J.
    /// </summary>
    /// <param name="kLocal12x12">Uncondensed row-major <c>12x12</c> local stiffness matrix.</param>
    /// <param name="fixedEndForces12">Optional uncondensed 12-component fixed-end force vector (zeros if empty).</param>
    /// <param name="startReleases">Full end-release flags at start node I.</param>
    /// <param name="endReleases">Full end-release flags at end node J.</param>
    /// <param name="startPartialStiffness">Optional partial release spring stiffnesses at start node I.</param>
    /// <param name="endPartialStiffness">Optional partial release spring stiffnesses at end node J.</param>
    /// <returns>A <see cref="StaticCondensationResult"/> containing condensed stiffness, forces, and recovery data.</returns>
    public static StaticCondensationResult Condense(
        ReadOnlySpan<double> kLocal12x12,
        ReadOnlySpan<double> fixedEndForces12,
        EndReleases startReleases,
        EndReleases endReleases,
        PartialEndReleaseStiffnesses? startPartialStiffness = null,
        PartialEndReleaseStiffnesses? endPartialStiffness = null)
    {
        ArgumentNullException.ThrowIfNull(startReleases);
        ArgumentNullException.ThrowIfNull(endReleases);
        if (kLocal12x12.Length < 144)
        {
            throw new ArgumentException("Stiffness matrix span must have length at least 144.", nameof(kLocal12x12));
        }

        if (!fixedEndForces12.IsEmpty && fixedEndForces12.Length < 12)
        {
            throw new ArgumentException("Fixed-end force vector must be empty or have length at least 12.", nameof(fixedEndForces12));
        }

        // Determine released/partial DOFs and their series spring stiffnesses (0.0 = full release).
        Span<bool> isReleased = stackalloc bool[12];
        Span<double> springK = stackalloc double[12];

        PopulateEndFlags(0, startReleases, startPartialStiffness, isReleased, springK);
        PopulateEndFlags(6, endReleases, endPartialStiffness, isReleased, springK);

        int releasedCount = 0;
        for (int i = 0; i < 12; i++)
        {
            if (isReleased[i])
            {
                releasedCount++;
            }
        }

        var f0 = new double[12];
        if (!fixedEndForces12.IsEmpty)
        {
            fixedEndForces12[..12].CopyTo(f0);
        }

        if (releasedCount == 0)
        {
            var kCopy = new double[144];
            kLocal12x12[..144].CopyTo(kCopy);
            return new StaticCondensationResult(
                kCopy, f0, [], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], [], [], [], [], []);
        }

        int retainedCount = 12 - releasedCount;
        var releasedIdx = new int[releasedCount];
        var retainedIdx = new int[retainedCount];
        var ks = new double[releasedCount];
        var f0r = new double[releasedCount];

        int ri = 0;
        int ci = 0;
        for (int i = 0; i < 12; i++)
        {
            if (isReleased[i])
            {
                releasedIdx[ri] = i;
                ks[ri] = springK[i];
                f0r[ri] = f0[i];
                ri++;
            }
            else
            {
                retainedIdx[ci++] = i;
            }
        }

        // Build M = K_rr + diag(K_s) (m x m) and K_rc (m x nc)
        int m = releasedCount;
        int nc = retainedCount;
        var mat = new double[m * m];
        var krc = new double[m * nc];
        double maxDiag = 0.0;

        for (int a = 0; a < m; a++)
        {
            int ra = releasedIdx[a];
            for (int b = 0; b < m; b++)
            {
                double val = kLocal12x12[(ra * 12) + releasedIdx[b]];
                if (a == b)
                {
                    val += ks[a];
                    double absVal = Math.Abs(val);
                    if (absVal > maxDiag)
                    {
                        maxDiag = absVal;
                    }
                }

                mat[(a * m) + b] = val;
            }

            for (int b = 0; b < nc; b++)
            {
                krc[(a * nc) + b] = kLocal12x12[(ra * 12) + retainedIdx[b]];
            }
        }

        // Invert M = (K_rr + K_s) using Gauss-Jordan with partial pivoting and rank-deficiency guard.
        var krrInv = new double[m * m];
        var singularMode = new bool[m];
        InvertWithRankGuard(mat, m, maxDiag, krrInv, singularMode);

        // Assemble condensed 12x12 stiffness matrix:
        // K_cond[c, c] = K_cc - K_cr * M^-1 * K_rc
        // K_cond[c, r] = K_cr * M^-1 * K_s
        // K_cond[r, c] = K_s * M^-1 * K_rc
        // K_cond[r, r] = K_s - K_s * M^-1 * K_s
        var kCond = new double[144];

        // Precompute W = M^-1 * K_rc (m x nc)
        var w = new double[m * nc];
        for (int a = 0; a < m; a++)
        {
            for (int b = 0; b < nc; b++)
            {
                double sum = 0.0;
                for (int p = 0; p < m; p++)
                {
                    sum += krrInv[(a * m) + p] * krc[(p * nc) + b];
                }

                w[(a * nc) + b] = sum;
            }
        }

        // K_cond[c, c]
        for (int i = 0; i < nc; i++)
        {
            int ciIdx = retainedIdx[i];
            for (int j = 0; j < nc; j++)
            {
                int cjIdx = retainedIdx[j];
                double val = kLocal12x12[(ciIdx * 12) + cjIdx];
                for (int a = 0; a < m; a++)
                {
                    val -= krc[(a * nc) + i] * w[(a * nc) + j];
                }

                kCond[(ciIdx * 12) + cjIdx] = val;
            }
        }

        // K_cond[c, r] and K_cond[r, c]
        for (int a = 0; a < m; a++)
        {
            double ksa = ks[a];
            if (ksa == 0.0)
            {
                continue;
            }

            int raIdx = releasedIdx[a];
            for (int j = 0; j < nc; j++)
            {
                int cjIdx = retainedIdx[j];
                double val = ksa * w[(a * nc) + j];
                kCond[(raIdx * 12) + cjIdx] = val;
                kCond[(cjIdx * 12) + raIdx] = val;
            }
        }

        // K_cond[r, r]
        for (int a = 0; a < m; a++)
        {
            double ksa = ks[a];
            if (ksa == 0.0)
            {
                continue;
            }

            int raIdx = releasedIdx[a];
            for (int b = 0; b < m; b++)
            {
                double ksb = ks[b];
                if (ksb == 0.0)
                {
                    continue;
                }

                int rbIdx = releasedIdx[b];
                double val = (a == b ? ksa : 0.0) - (ksa * krrInv[(a * m) + b] * ksb);
                kCond[(raIdx * 12) + rbIdx] = val;
            }
        }

        var f0Cond = new double[12];
        var result = new StaticCondensationResult(
            kCond, f0Cond, releasedIdx, retainedIdx, krrInv, krc, ks, f0r, singularMode);

        result.CondenseForceVector(f0, f0Cond);
        return result;
    }

    private static void PopulateEndFlags(
        int offset,
        EndReleases releases,
        PartialEndReleaseStiffnesses? partial,
        Span<bool> isReleased,
        Span<double> springK)
    {
        SetDof(offset + 0, releases.ReleaseFx, partial?.Kx, isReleased, springK);
        SetDof(offset + 1, releases.ReleaseFy, partial?.Ky, isReleased, springK);
        SetDof(offset + 2, releases.ReleaseFz, partial?.Kz, isReleased, springK);
        SetDof(offset + 3, releases.ReleaseMx, partial?.Krx, isReleased, springK);
        SetDof(offset + 4, releases.ReleaseMy, partial?.Kry, isReleased, springK);
        SetDof(offset + 5, releases.ReleaseMz, partial?.Krz, isReleased, springK);
    }

    private static void SetDof(
        int dof,
        bool fullRelease,
        double? partialK,
        Span<bool> isReleased,
        Span<double> springK)
    {
        if (fullRelease)
        {
            isReleased[dof] = true;
            springK[dof] = 0.0;
        }
        else if (partialK.HasValue)
        {
            double k = partialK.Value;
            if (!double.IsFinite(k) || k < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(partialK), k, "Partial release stiffness must be finite and non-negative.");
            }

            isReleased[dof] = true;
            springK[dof] = k;
        }
    }

    private static void InvertWithRankGuard(
        double[] matrix,
        int n,
        double maxDiag,
        double[] inverse,
        bool[] singularMode)
    {
        double tol = Math.Max(maxDiag * RelativePivotTolerance, 1e-18);
        var aug = new double[n * 2 * n];

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                aug[(i * 2 * n) + j] = matrix[(i * n) + j];
            }

            aug[(i * 2 * n) + n + i] = 1.0;
        }

        for (int col = 0; col < n; col++)
        {
            int pivotRow = col;
            double bestAbs = Math.Abs(aug[(col * 2 * n) + col]);
            for (int r = col + 1; r < n; r++)
            {
                double v = Math.Abs(aug[(r * 2 * n) + col]);
                if (v > bestAbs)
                {
                    bestAbs = v;
                    pivotRow = r;
                }
            }

            if (bestAbs <= tol)
            {
                singularMode[col] = true;
                for (int j = 0; j < 2 * n; j++)
                {
                    aug[(col * 2 * n) + j] = 0.0;
                }

                continue;
            }

            if (pivotRow != col)
            {
                for (int j = 0; j < 2 * n; j++)
                {
                    (aug[(col * 2 * n) + j], aug[(pivotRow * 2 * n) + j]) =
                        (aug[(pivotRow * 2 * n) + j], aug[(col * 2 * n) + j]);
                }
            }

            double pivot = aug[(col * 2 * n) + col];
            double invPivot = 1.0 / pivot;
            for (int j = 0; j < 2 * n; j++)
            {
                aug[(col * 2 * n) + j] *= invPivot;
            }

            for (int r = 0; r < n; r++)
            {
                if (r == col)
                {
                    continue;
                }

                double factor = aug[(r * 2 * n) + col];
                if (factor == 0.0)
                {
                    continue;
                }

                for (int j = 0; j < 2 * n; j++)
                {
                    aug[(r * 2 * n) + j] -= factor * aug[(col * 2 * n) + j];
                }
            }
        }

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                inverse[(i * n) + j] = aug[(i * 2 * n) + n + j];
            }
        }
    }
}
