using System.Buffers;
using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Solvers.Dynamics;

/// <summary>
/// Specifies the iterative algorithm used to solve the sparse generalized symmetric eigenvalue problem
/// <c>A * φ = λ * B * φ</c>.
/// </summary>
public enum EigenSolverMethod
{
    /// <summary>
    /// Bathe-Wilson Subspace Iteration with shift-and-invert and <c>A_σ</c>-orthonormal Ritz projection.
    /// Highly robust for repeated eigenvalues, rigid-body modes, and semi-definite mass matrices.
    /// </summary>
    SubspaceIteration = 0,

    /// <summary>
    /// Shift-and-Invert Symmetric Lanczos with full two-pass <c>A_σ</c>-reorthogonalization and
    /// invariant-subspace restart for repeated/clustered eigenvalues.
    /// </summary>
    Lanczos = 1,
}

/// <summary>
/// Controls which eigenvalues are selected from the transformed spectrum <c>μ = 1 / (λ - σ)</c>.
/// </summary>
internal enum EigenSelectionMode
{
    /// <summary>Select smallest algebraic eigenvalues <c>λ &gt;= σ</c> (largest positive <c>μ</c>), used for Modal Analysis.</summary>
    SmallestFromShift = 0,

    /// <summary>Select smallest positive eigenvalues <c>λ &gt; 0</c> (largest positive <c>μ</c>), used for Linear Buckling.</summary>
    SmallestPositive = 1,

    /// <summary>Select smallest-magnitude eigenvalues <c>|λ|</c> (largest <c>|μ|</c>), including negative buckling factors.</summary>
    SmallestMagnitude = 2,
}

/// <summary>
/// Represents a single converged eigenpair from <see cref="GeneralizedEigenSolver"/>.
/// </summary>
internal sealed record GeneralizedEigenPair(
    double Eigenvalue,
    double[] Eigenvector,
    double ResidualNorm);

/// <summary>
/// Result returned by <see cref="GeneralizedEigenSolver"/>.
/// </summary>
internal sealed record GeneralizedEigenResult(
    bool IsSuccess,
    bool Converged,
    int Iterations,
    double AppliedShift,
    IReadOnlyList<GeneralizedEigenPair> Pairs,
    IReadOnlyList<SolverDiagnostic> Diagnostics);

/// <summary>
/// Pure managed C# sparse generalized symmetric eigenvalue solver for <c>A * φ = λ * B * φ</c>
/// supporting both Bathe-Wilson Subspace Iteration and Shift-and-Invert Lanczos with full
/// <c>A_σ</c>-reorthogonalization. Uses <see cref="SparseDirectSolver"/> for shift-and-invert solves
/// and cyclic Jacobi for dense projected eigenproblems.
/// </summary>
internal static class GeneralizedEigenSolver
{
    private const double MuZeroTolerance = 1e-13;

    /// <summary>
    /// Solves <c>A * φ = λ * B * φ</c> for up to <paramref name="requestedModes"/> eigenpairs.
    /// </summary>
    public static GeneralizedEigenResult Solve(
        CsrMatrix matrixA,
        CsrMatrix matrixB,
        int requestedModes,
        EigenSolverMethod method,
        EigenSelectionMode selectionMode,
        DofMap? dofMap = null,
        double? explicitShift = null,
        int maxIterations = 200,
        double convergenceTolerance = 1e-8,
        SparseSolverOptions? sparseOptions = null)
    {
        ArgumentNullException.ThrowIfNull(matrixA);
        ArgumentNullException.ThrowIfNull(matrixB);

        int n = matrixA.Rows;
        if (!matrixA.IsSquare || !matrixB.IsSquare || matrixB.Rows != n)
        {
            throw new ArgumentException("Matrices A and B must be square and have identical dimensions.");
        }

        if (requestedModes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requestedModes), requestedModes, "Requested mode count must be positive.");
        }

        if (n == 0)
        {
            return new GeneralizedEigenResult(true, true, 0, 0.0, [], []);
        }

        sparseOptions ??= SparseSolverOptions.Default;

        // 1. Obtain a strictly positive-definite shifted factorization of A_sigma = A - sigma * B.
        if (!TryFactorizeShifted(
            matrixA,
            matrixB,
            selectionMode,
            dofMap,
            explicitShift,
            sparseOptions,
            out CsrMatrix? shiftedA,
            out SparseFactorization? factorization,
            out double appliedShift,
            out IReadOnlyList<SolverDiagnostic> factorDiagnostics))
        {
            return new GeneralizedEigenResult(false, false, 0, appliedShift, [], factorDiagnostics);
        }

        int targetModes = Math.Min(requestedModes, n);

        return method == EigenSolverMethod.Lanczos
            ? SolveLanczos(matrixA, matrixB, shiftedA!, factorization!, appliedShift, targetModes, selectionMode, maxIterations, convergenceTolerance, factorDiagnostics)
            : SolveSubspaceIteration(matrixA, matrixB, shiftedA!, factorization!, appliedShift, targetModes, selectionMode, maxIterations, convergenceTolerance, factorDiagnostics);
    }

    private static bool TryFactorizeShifted(
        CsrMatrix matrixA,
        CsrMatrix matrixB,
        EigenSelectionMode selectionMode,
        DofMap? dofMap,
        double? explicitShift,
        SparseSolverOptions baseOptions,
        out CsrMatrix? shiftedA,
        out SparseFactorization? factorization,
        out double appliedShift,
        out IReadOnlyList<SolverDiagnostic> diagnostics)
    {
        var spdOptions = baseOptions with
        {
            RequirePositiveDefinite = true,
            AllowSemiDefiniteParticularSolution = false,
        };

        if (explicitShift.HasValue)
        {
            appliedShift = explicitShift.Value;
            shiftedA = appliedShift == 0.0 ? matrixA : BuildLinearCombination(matrixA, matrixB, -appliedShift);
            factorization = SparseDirectSolver.Factorize(shiftedA, dofMap, spdOptions);
            diagnostics = factorization.Diagnostics;
            return !factorization.HasFatalFailure && factorization.IsPositiveDefinite;
        }

        // First try zero shift (fast path for well-supported structures).
        appliedShift = 0.0;
        shiftedA = matrixA;
        factorization = SparseDirectSolver.Factorize(matrixA, dofMap, spdOptions);
        diagnostics = factorization.Diagnostics;
        if (!factorization.HasFatalFailure && factorization.IsPositiveDefinite)
        {
            return true;
        }

        // For buckling, K_E must be strictly positive definite at zero shift.
        if (selectionMode != EigenSelectionMode.SmallestFromShift)
        {
            return false;
        }

        // Auto negative shift for free-free or partially unconstrained modal systems (e.g. NAFEMS FV12).
        double baseNegShift = EstimateNegativeShift(matrixA, matrixB);
        double candidate = baseNegShift;

        for (int attempt = 0; attempt < 5; attempt++)
        {
            appliedShift = candidate;
            shiftedA = BuildLinearCombination(matrixA, matrixB, -appliedShift);
            factorization = SparseDirectSolver.Factorize(shiftedA, dofMap, spdOptions);
            diagnostics = factorization.Diagnostics;
            if (!factorization.HasFatalFailure && factorization.IsPositiveDefinite)
            {
                return true;
            }

            candidate *= 10.0;
        }

        return false;
    }

    private static double EstimateNegativeShift(CsrMatrix matrixK, CsrMatrix matrixM)
    {
        int n = matrixK.Rows;
        double[] diagK = ArrayPool<double>.Shared.Rent(n);
        double[] diagM = ArrayPool<double>.Shared.Rent(n);
        try
        {
            matrixK.ExtractDiagonal(diagK.AsSpan(0, n));
            matrixM.ExtractDiagonal(diagM.AsSpan(0, n));

            double sumK = 0.0;
            double sumM = 0.0;
            double minPositiveRatio = double.PositiveInfinity;

            for (int i = 0; i < n; i++)
            {
                if (diagK[i] > 0.0)
                {
                    sumK += diagK[i];
                }

                if (diagM[i] > 0.0)
                {
                    sumM += diagM[i];
                    if (diagK[i] > 0.0)
                    {
                        double ratio = diagK[i] / diagM[i];
                        if (ratio < minPositiveRatio)
                        {
                            minPositiveRatio = ratio;
                        }
                    }
                }
            }

            if (sumM <= 0.0)
            {
                return -1.0;
            }

            double avgRatio = sumK / sumM;
            double scale = double.IsFinite(minPositiveRatio)
                ? Math.Min(minPositiveRatio * 1e-3, avgRatio * 1e-4)
                : avgRatio * 1e-4;

            return -Math.Clamp(scale, 1e-2, 1e4);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(diagK);
            ArrayPool<double>.Shared.Return(diagM);
        }
    }

    private static CsrMatrix BuildLinearCombination(CsrMatrix a, CsrMatrix b, double beta)
    {
        int n = a.Rows;
        var coo = new CooMatrixBuilder(n, n, a.NonZeroCount + b.NonZeroCount);

        ReadOnlySpan<int> aRowPtr = a.RowPointers;
        ReadOnlySpan<int> aColIdx = a.ColumnIndices;
        ReadOnlySpan<double> aVals = a.Values;
        for (int r = 0; r < n; r++)
        {
            int end = aRowPtr[r + 1];
            for (int p = aRowPtr[r]; p < end; p++)
            {
                coo.Add(r, aColIdx[p], aVals[p]);
            }
        }

        ReadOnlySpan<int> bRowPtr = b.RowPointers;
        ReadOnlySpan<int> bColIdx = b.ColumnIndices;
        ReadOnlySpan<double> bVals = b.Values;
        for (int r = 0; r < n; r++)
        {
            int end = bRowPtr[r + 1];
            for (int p = bRowPtr[r]; p < end; p++)
            {
                double val = beta * bVals[p];
                if (val != 0.0)
                {
                    coo.Add(r, bColIdx[p], val);
                }
            }
        }

        return coo.ToCsr();
    }

    // =========================================================================
    // 1. Bathe-Wilson Subspace Iteration (with A_sigma-orthonormal Ritz projection)
    // =========================================================================

    private static GeneralizedEigenResult SolveSubspaceIteration(
        CsrMatrix matrixA,
        CsrMatrix matrixB,
        CsrMatrix shiftedA,
        SparseFactorization factorization,
        double shift,
        int targetModes,
        EigenSelectionMode selectionMode,
        int maxIterations,
        double convergenceTolerance,
        IReadOnlyList<SolverDiagnostic> diagnostics)
    {
        int n = matrixA.Rows;
        int q = Math.Min(n, Math.Max(2 * targetModes, targetModes + 8));

        // Columns stored as double[q][n] for cache-friendly vector operations.
        double[][] xCols = CreateInitialSubspace(matrixA, matrixB, n, q);
        double[][] yCols = AllocateColumns(q, n);
        double[][] xBarCols = AllocateColumns(q, n);
        double[][] bxBarCols = AllocateColumns(q, n);

        // Initial Y = B * X
        for (int j = 0; j < q; j++)
        {
            matrixB.Multiply(xCols[j], yCols[j]);
        }

        double[] prevMu = new double[targetModes];
        Array.Fill(prevMu, double.NaN);

        int activeQ = q;
        double[] currentMu = new double[q];
        bool converged = false;
        int iter;

        for (iter = 1; iter <= maxIterations; iter++)
        {
            // 1. Solve A_sigma * xBar_j = y_j (note: A_sigma * xBar_j == y_j is known!)
            for (int j = 0; j < activeQ; j++)
            {
                SparseSolveResult sr = factorization.Solve(yCols[j], xBarCols[j]);
                if (!sr.IsSuccess)
                {
                    return new GeneralizedEigenResult(false, false, iter, shift, [], sr.Diagnostics);
                }
            }

            // 2. Two-pass Modified Gram-Schmidt in A_sigma-inner product:
            //    maintain yCols[j] = A_sigma * xBarCols[j] in lockstep so X_bar^T * A_sigma * X_bar = I.
            int kept = 0;
            for (int j = 0; j < activeQ; j++)
            {
                double[] xj = xBarCols[j];
                double[] yj = yCols[j];

                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < kept; i++)
                    {
                        double h = Dot(xBarCols[i], yj);
                        Axpy(-h, xBarCols[i], xj);
                        Axpy(-h, yCols[i], yj);
                    }
                }

                double normSq = Dot(xj, yj);
                if (normSq <= 1e-26)
                {
                    continue;
                }

                double invNorm = 1.0 / Math.Sqrt(normSq);
                Scale(xj, invNorm);
                Scale(yj, invNorm);

                if (kept != j)
                {
                    (xBarCols[kept], xBarCols[j]) = (xBarCols[j], xBarCols[kept]);
                    (yCols[kept], yCols[j]) = (yCols[j], yCols[kept]);
                }

                kept++;
            }

            if (kept == 0)
            {
                return new GeneralizedEigenResult(true, true, iter, shift, [], diagnostics);
            }

            activeQ = kept;

            // 3. Compute Z_B = B * X_bar and projected symmetric matrix H = X_bar^T * B * X_bar
            for (int j = 0; j < activeQ; j++)
            {
                matrixB.Multiply(xBarCols[j], bxBarCols[j]);
            }

            var hMat = new double[activeQ * activeQ];
            for (int i = 0; i < activeQ; i++)
            {
                for (int j = i; j < activeQ; j++)
                {
                    double val = Dot(xBarCols[i], bxBarCols[j]);
                    hMat[(i * activeQ) + j] = val;
                    hMat[(j * activeQ) + i] = val;
                }
            }

            // 4. Solve standard dense symmetric eigenproblem H * Q = Q * diag(mu)
            (double[] evals, double[] evecs) = SolveSymmetricJacobi(hMat, activeQ);

            // Order Ritz pairs according to selectionMode
            int[] order = OrderMuIndices(evals, selectionMode);

            // 5. Rotate X_new = X_bar * Q and Y_new = B * X_new = Z_B * Q
            for (int col = 0; col < activeQ; col++)
            {
                int src = order[col];
                currentMu[col] = evals[src];
                double[] xOut = xCols[col];
                double[] yOut = yCols[col];
                Array.Clear(xOut);
                Array.Clear(yOut);

                for (int r = 0; r < activeQ; r++)
                {
                    double qVal = evecs[(r * activeQ) + src];
                    if (qVal != 0.0)
                    {
                        Axpy(qVal, xBarCols[r], xOut);
                        Axpy(qVal, bxBarCols[r], yOut);
                    }
                }
            }

            // 6. Check eigenvalue convergence on the requested target modes
            int checkCount = CountSelectableModes(currentMu, activeQ, targetModes, selectionMode);
            if (iter > 1 && checkCount > 0)
            {
                double maxRelChange = 0.0;
                for (int k = 0; k < checkCount; k++)
                {
                    double cur = currentMu[k];
                    double prev = prevMu[k];
                    double rel = double.IsNaN(prev)
                        ? 1.0
                        : Math.Abs(cur - prev) / Math.Max(Math.Abs(cur), 1e-15);
                    if (rel > maxRelChange)
                    {
                        maxRelChange = rel;
                    }
                }

                // Because Rayleigh-Ritz eigenvalues converge quadratically (~O(e^2)) relative to
                // eigenvector residuals (~O(e)), tighten the eigenvalue stagnation gate so both
                // eigenvalues and eigenvectors meet the requested tolerance.
                double evalTol = Math.Max(Math.Min(convergenceTolerance * 1e-3, convergenceTolerance * convergenceTolerance), 1e-13);
                if (maxRelChange <= evalTol)
                {
                    converged = true;
                    break;
                }
            }

            for (int k = 0; k < Math.Min(targetModes, activeQ); k++)
            {
                prevMu[k] = currentMu[k];
            }

            // Full-space solve (activeQ == n) is exact; allow a second pass for iterative refinement of high-mode residuals.
            if (activeQ == n && iter >= 2)
            {
                converged = true;
                break;
            }
        }

        // 7. Build final sorted eigenpairs with exact Rayleigh quotients and residual norms.
        var pairs = ExtractFinalPairs(
            matrixA, matrixB, xCols, currentMu, activeQ, targetModes, shift, selectionMode);

        return new GeneralizedEigenResult(true, converged, iter, shift, pairs, diagnostics);
    }

    // =========================================================================
    // 2. Shift-and-Invert Symmetric Lanczos (A_sigma-inner product, full reorth)
    // =========================================================================

    private static GeneralizedEigenResult SolveLanczos(
        CsrMatrix matrixA,
        CsrMatrix matrixB,
        CsrMatrix shiftedA,
        SparseFactorization factorization,
        double shift,
        int targetModes,
        EigenSelectionMode selectionMode,
        int maxIterations,
        double convergenceTolerance,
        IReadOnlyList<SolverDiagnostic> diagnostics)
    {
        int n = matrixA.Rows;
        int maxSteps = Math.Min(n, Math.Max(Math.Min(maxIterations, Math.Max((4 * targetModes) + 20, 48)), targetModes + 8));

        var vBasis = new List<double[]>(maxSteps);
        var wBasis = new List<double[]>(maxSteps); // w_j = A_sigma * v_j
        var alpha = new double[maxSteps];
        var beta = new double[maxSteps];

        var rng = new Random(20260411);
        double[] v0 = new double[n];
        double[] w0 = new double[n];
        if (!TryBuildNormalizedStartVector(shiftedA, vBasis, wBasis, rng, v0, w0))
        {
            return new GeneralizedEigenResult(true, true, 0, shift, [], diagnostics);
        }

        vBasis.Add(v0);
        wBasis.Add(w0);

        double[] rB = new double[n];
        double[] z = new double[n];
        double[] prevMu = new double[targetModes];
        Array.Fill(prevMu, double.NaN);

        int stepsCompleted = 0;
        bool converged = false;

        for (int j = 0; j < maxSteps; j++)
        {
            stepsCompleted = j + 1;

            // 1. rB = B * v_j, solve A_sigma * z = rB (so A_sigma * z == rB)
            matrixB.Multiply(vBasis[j], rB);
            SparseSolveResult sr = factorization.Solve(rB, z);
            if (!sr.IsSuccess)
            {
                return new GeneralizedEigenResult(false, false, stepsCompleted, shift, [], sr.Diagnostics);
            }

            // 2. alpha_j = <z, v_j>_{A_sigma} = v_j^T * rB
            alpha[j] = Dot(vBasis[j], rB);

            // 3. Full two-pass A_sigma-reorthogonalization against v_0 .. v_j
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i <= j; i++)
                {
                    double h = Dot(vBasis[i], rB);
                    Axpy(-h, vBasis[i], z);
                    Axpy(-h, wBasis[i], rB);
                }
            }

            double normSq = Dot(z, rB);
            double bVal = normSq > 0.0 ? Math.Sqrt(normSq) : 0.0;
            beta[j] = bVal;

            // Check convergence periodically once we have enough Krylov vectors
            bool atEnd = j == maxSteps - 1;
            bool checkNow = atEnd || (stepsCompleted >= targetModes + 6 && (stepsCompleted % 4 == 0));

            if (checkNow)
            {
                double[] tDense = BuildTridiagonalDense(alpha, beta, stepsCompleted);
                (double[] evals, _) = SolveSymmetricJacobi(tDense, stepsCompleted);
                int[] order = OrderMuIndices(evals, selectionMode);
                int checkCount = CountSelectableModesOrdered(evals, order, targetModes, selectionMode);

                if (checkCount >= targetModes)
                {
                    double maxRel = 0.0;
                    for (int k = 0; k < targetModes; k++)
                    {
                        double cur = evals[order[k]];
                        double prev = prevMu[k];
                        double rel = double.IsNaN(prev)
                            ? 1.0
                            : Math.Abs(cur - prev) / Math.Max(Math.Abs(cur), 1e-15);
                        if (rel > maxRel)
                        {
                            maxRel = rel;
                        }

                        prevMu[k] = cur;
                    }

                    if (maxRel <= convergenceTolerance)
                    {
                        converged = true;
                        break;
                    }
                }
            }

            if (atEnd)
            {
                break;
            }

            if (bVal <= 1e-13)
            {
                // Invariant subspace reached (e.g. repeated eigenvalues or rank(B) < n):
                // inject a fresh A_sigma-orthogonal vector with beta[j] = 0.
                beta[j] = 0.0;
                var vNext = new double[n];
                var wNext = new double[n];
                if (!TryBuildNormalizedStartVector(shiftedA, vBasis, wBasis, rng, vNext, wNext))
                {
                    converged = true;
                    break;
                }

                vBasis.Add(vNext);
                wBasis.Add(wNext);
            }
            else
            {
                double invB = 1.0 / bVal;
                var vNext = new double[n];
                var wNext = new double[n];
                for (int r = 0; r < n; r++)
                {
                    vNext[r] = z[r] * invB;
                    wNext[r] = rB[r] * invB;
                }

                vBasis.Add(vNext);
                wBasis.Add(wNext);
            }
        }

        // Final tridiagonal eigendecomposition and Ritz vector reconstruction
        double[] tFinal = BuildTridiagonalDense(alpha, beta, stepsCompleted);
        (double[] finalEvals, double[] finalEvecs) = SolveSymmetricJacobi(tFinal, stepsCompleted);
        int[] finalOrder = OrderMuIndices(finalEvals, selectionMode);

        int take = Math.Min(stepsCompleted, targetModes + 4);
        var ritzCols = new double[take][];
        var ritzMu = new double[take];
        for (int k = 0; k < take; k++)
        {
            int src = finalOrder[k];
            ritzMu[k] = finalEvals[src];
            var vec = new double[n];
            for (int r = 0; r < stepsCompleted; r++)
            {
                double coeff = finalEvecs[(r * stepsCompleted) + src];
                if (coeff != 0.0)
                {
                    Axpy(coeff, vBasis[r], vec);
                }
            }

            ritzCols[k] = vec;
        }

        var pairs = ExtractFinalPairs(
            matrixA, matrixB, ritzCols, ritzMu, take, targetModes, shift, selectionMode);

        // Verify residual convergence if Krylov loop hit maxSteps
        if (!converged && pairs.Count > 0)
        {
            converged = pairs.All(p => p.ResidualNorm <= Math.Max(convergenceTolerance * 100.0, 1e-6));
        }

        return new GeneralizedEigenResult(true, converged, stepsCompleted, shift, pairs, diagnostics);
    }

    private static bool TryBuildNormalizedStartVector(
        CsrMatrix shiftedA,
        List<double[]> vBasis,
        List<double[]> wBasis,
        Random rng,
        double[] vOut,
        double[] wOut)
    {
        int n = shiftedA.Rows;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            for (int i = 0; i < n; i++)
            {
                vOut[i] = (rng.NextDouble() * 2.0) - 1.0;
            }

            shiftedA.Multiply(vOut, wOut);

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < vBasis.Count; i++)
                {
                    double h = Dot(vBasis[i], wOut);
                    Axpy(-h, vBasis[i], vOut);
                    Axpy(-h, wBasis[i], wOut);
                }
            }

            double normSq = Dot(vOut, wOut);
            if (normSq > 1e-26)
            {
                double invNorm = 1.0 / Math.Sqrt(normSq);
                Scale(vOut, invNorm);
                Scale(wOut, invNorm);
                return true;
            }
        }

        return false;
    }

    private static double[] BuildTridiagonalDense(double[] alpha, double[] beta, int m)
    {
        var t = new double[m * m];
        for (int i = 0; i < m; i++)
        {
            t[(i * m) + i] = alpha[i];
            if (i + 1 < m)
            {
                t[(i * m) + (i + 1)] = beta[i];
                t[((i + 1) * m) + i] = beta[i];
            }
        }

        return t;
    }

    // =========================================================================
    // 3. Final Pair Extraction, Residual Check, Ordering & Initial Subspace
    // =========================================================================

    private static List<GeneralizedEigenPair> ExtractFinalPairs(
        CsrMatrix matrixA,
        CsrMatrix matrixB,
        double[][] vectors,
        double[] muValues,
        int availableCount,
        int targetModes,
        double shift,
        EigenSelectionMode selectionMode)
    {
        int n = matrixA.Rows;
        double maxAbsMu = 0.0;
        for (int k = 0; k < availableCount; k++)
        {
            double abs = Math.Abs(muValues[k]);
            if (abs > maxAbsMu)
            {
                maxAbsMu = abs;
            }
        }

        double muCutoff = Math.Max(MuZeroTolerance * maxAbsMu, 1e-20);
        var pairs = new List<GeneralizedEigenPair>(targetModes);
        double[] aPhi = new double[n];
        double[] bPhi = new double[n];

        for (int k = 0; k < availableCount && pairs.Count < targetModes; k++)
        {
            double mu = muValues[k];
            if (selectionMode == EigenSelectionMode.SmallestFromShift && mu <= muCutoff)
            {
                continue;
            }

            if (selectionMode == EigenSelectionMode.SmallestPositive && mu <= muCutoff)
            {
                continue;
            }

            if (selectionMode == EigenSelectionMode.SmallestMagnitude && Math.Abs(mu) <= muCutoff)
            {
                continue;
            }

            double[] phi = (double[])vectors[k].Clone();
            matrixA.Multiply(phi, aPhi);
            matrixB.Multiply(phi, bPhi);

            // Refine eigenvalue via exact Rayleigh quotient (phi^T A phi) / (phi^T B phi)
            double num = Dot(phi, aPhi);
            double den = Dot(phi, bPhi);
            double lambda = Math.Abs(den) > 1e-30 ? num / den : shift + (1.0 / mu);

            // Residual norm: ||A*phi - lambda*B*phi||_2 / (||A*phi||_2 + |lambda|*||B*phi||_2)
            double resSq = 0.0;
            double normASq = 0.0;
            double normBSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                double diff = aPhi[i] - (lambda * bPhi[i]);
                resSq += diff * diff;
                normASq += aPhi[i] * aPhi[i];
                normBSq += bPhi[i] * bPhi[i];
            }

            double denom = Math.Sqrt(normASq) + (Math.Abs(lambda) * Math.Sqrt(normBSq));
            double relRes = denom > 1e-30 ? Math.Sqrt(resSq) / denom : 0.0;

            pairs.Add(new GeneralizedEigenPair(lambda, phi, relRes));
        }

        // Final deterministic sort by eigenvalue
        if (selectionMode == EigenSelectionMode.SmallestMagnitude)
        {
            pairs.Sort((a, b) => Math.Abs(a.Eigenvalue).CompareTo(Math.Abs(b.Eigenvalue)));
        }
        else
        {
            pairs.Sort((a, b) => a.Eigenvalue.CompareTo(b.Eigenvalue));
        }

        return pairs;
    }

    private static int[] OrderMuIndices(double[] mu, EigenSelectionMode mode)
    {
        int m = mu.Length;
        var indices = new int[m];
        for (int i = 0; i < m; i++)
        {
            indices[i] = i;
        }

        Array.Sort(indices, (i, j) =>
        {
            double a = mu[i];
            double b = mu[j];
            return mode switch
            {
                EigenSelectionMode.SmallestMagnitude => Math.Abs(b).CompareTo(Math.Abs(a)),
                // Descending mu: largest positive mu first
                _ => b.CompareTo(a),
            };
        });

        return indices;
    }

    private static int CountSelectableModes(double[] sortedMu, int count, int targetModes, EigenSelectionMode mode)
    {
        double maxAbs = 0.0;
        for (int i = 0; i < count; i++)
        {
            double abs = Math.Abs(sortedMu[i]);
            if (abs > maxAbs) maxAbs = abs;
        }

        double cutoff = Math.Max(MuZeroTolerance * maxAbs, 1e-20);
        int valid = 0;
        for (int i = 0; i < count && valid < targetModes; i++)
        {
            bool ok = mode == EigenSelectionMode.SmallestMagnitude
                ? Math.Abs(sortedMu[i]) > cutoff
                : sortedMu[i] > cutoff;
            if (ok) valid++;
        }

        return valid;
    }

    private static int CountSelectableModesOrdered(double[] mu, int[] order, int targetModes, EigenSelectionMode mode)
    {
        double maxAbs = 0.0;
        for (int i = 0; i < mu.Length; i++)
        {
            double abs = Math.Abs(mu[i]);
            if (abs > maxAbs) maxAbs = abs;
        }

        double cutoff = Math.Max(MuZeroTolerance * maxAbs, 1e-20);
        int valid = 0;
        for (int i = 0; i < order.Length && valid < targetModes; i++)
        {
            double val = mu[order[i]];
            bool ok = mode == EigenSelectionMode.SmallestMagnitude
                ? Math.Abs(val) > cutoff
                : val > cutoff;
            if (ok) valid++;
        }

        return valid;
    }

    private static double[][] CreateInitialSubspace(CsrMatrix matrixA, CsrMatrix matrixB, int n, int q)
    {
        double[][] cols = AllocateColumns(q, n);
        double[] diagA = new double[n];
        double[] diagB = new double[n];
        matrixA.ExtractDiagonal(diagA);
        matrixB.ExtractDiagonal(diagB);

        // Bathe's starting vector heuristic:
        // Column 0 = diagonal of B (or uniform ones), followed by unit vectors at DOFs with
        // smallest |A_ii / B_ii| ratios, plus deterministic pseudo-random vectors for full symmetry excitation.
        int filled = 0;
        bool hasDiagB = false;
        for (int i = 0; i < n; i++)
        {
            if (Math.Abs(diagB[i]) > 0.0)
            {
                cols[0][i] = Math.Abs(diagB[i]);
                hasDiagB = true;
            }
        }

        if (!hasDiagB)
        {
            Array.Fill(cols[0], 1.0);
        }

        filled = 1;

        var candidates = new List<(int Dof, double Ratio)>();
        for (int i = 0; i < n; i++)
        {
            double absB = Math.Abs(diagB[i]);
            if (absB > 1e-30)
            {
                candidates.Add((i, Math.Abs(diagA[i]) / absB));
            }
        }

        candidates.Sort((a, b) => a.Ratio.CompareTo(b.Ratio));

        int unitCount = Math.Min(candidates.Count, Math.Max(0, q - 2));
        for (int k = 0; k < unitCount && filled < q; k++)
        {
            cols[filled][candidates[k].Dof] = 1.0;
            filled++;
        }

        var rng = new Random(20260411);
        for (; filled < q; filled++)
        {
            for (int i = 0; i < n; i++)
            {
                cols[filled][i] = (rng.NextDouble() * 2.0) - 1.0;
            }
        }

        return cols;
    }

    // =========================================================================
    // 4. Dense Symmetric Cyclic Jacobi Eigensolver (row-major n x n)
    // =========================================================================

    /// <summary>
    /// Computes all eigenvalues and orthonormal eigenvectors of a dense symmetric <c>n × n</c> matrix
    /// using cyclic Jacobi rotations to machine precision.
    /// </summary>
    internal static (double[] Eigenvalues, double[] Eigenvectors) SolveSymmetricJacobi(
        double[] symmetricMatrix,
        int n,
        int maxSweeps = 60)
    {
        var a = (double[])symmetricMatrix.Clone();
        var v = new double[n * n];
        for (int i = 0; i < n; i++)
        {
            v[(i * n) + i] = 1.0;
        }

        if (n <= 1)
        {
            return (n == 1 ? [a[0]] : [], v);
        }

        for (int sweep = 0; sweep < maxSweeps; sweep++)
        {
            double offNormSq = 0.0;
            double diagNormSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                double dii = a[(i * n) + i];
                diagNormSq += dii * dii;
                for (int j = i + 1; j < n; j++)
                {
                    double aij = a[(i * n) + j];
                    offNormSq += aij * aij;
                }
            }

            if (offNormSq <= 1e-30 * Math.Max(diagNormSq, 1e-30))
            {
                break;
            }

            double threshold = sweep < 3 ? 0.2 * Math.Sqrt(offNormSq) / (n * n) : 0.0;

            for (int p = 0; p < n - 1; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    double apq = a[(p * n) + q];
                    double absApq = Math.Abs(apq);
                    if (absApq <= threshold)
                    {
                        continue;
                    }

                    double app = a[(p * n) + p];
                    double aqq = a[(q * n) + q];
                    if (absApq <= 1e-16 * (Math.Abs(app) + Math.Abs(aqq)))
                    {
                        a[(p * n) + q] = 0.0;
                        a[(q * n) + p] = 0.0;
                        continue;
                    }

                    double tau = (aqq - app) / (2.0 * apq);
                    double t = tau >= 0.0
                        ? 1.0 / (tau + Math.Sqrt(1.0 + (tau * tau)))
                        : -1.0 / (-tau + Math.Sqrt(1.0 + (tau * tau)));

                    double c = 1.0 / Math.Sqrt(1.0 + (t * t));
                    double s = t * c;
                    double h = t * apq;

                    a[(p * n) + p] = app - h;
                    a[(q * n) + q] = aqq + h;
                    a[(p * n) + q] = 0.0;
                    a[(q * n) + p] = 0.0;

                    for (int r = 0; r < n; r++)
                    {
                        if (r == p || r == q)
                        {
                            continue;
                        }

                        double arp = a[(r * n) + p];
                        double arq = a[(r * n) + q];
                        double nrp = (c * arp) - (s * arq);
                        double nrq = (s * arp) + (c * arq);
                        a[(r * n) + p] = nrp;
                        a[(p * n) + r] = nrp;
                        a[(r * n) + q] = nrq;
                        a[(q * n) + r] = nrq;
                    }

                    for (int r = 0; r < n; r++)
                    {
                        double vrp = v[(r * n) + p];
                        double vrq = v[(r * n) + q];
                        v[(r * n) + p] = (c * vrp) - (s * vrq);
                        v[(r * n) + q] = (s * vrp) + (c * vrq);
                    }
                }
            }
        }

        var eigenvalues = new double[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[(i * n) + i];
        }

        return (eigenvalues, v);
    }

    private static double[][] AllocateColumns(int count, int length)
    {
        var cols = new double[count][];
        for (int i = 0; i < count; i++)
        {
            cols[i] = new double[length];
        }

        return cols;
    }

    private static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        double sum = 0.0;
        for (int i = 0; i < x.Length; i++)
        {
            sum += x[i] * y[i];
        }

        return sum;
    }

    private static void Axpy(double alpha, ReadOnlySpan<double> x, Span<double> y)
    {
        for (int i = 0; i < x.Length; i++)
        {
            y[i] += alpha * x[i];
        }
    }

    private static void Scale(Span<double> x, double factor)
    {
        for (int i = 0; i < x.Length; i++)
        {
            x[i] *= factor;
        }
    }
}
