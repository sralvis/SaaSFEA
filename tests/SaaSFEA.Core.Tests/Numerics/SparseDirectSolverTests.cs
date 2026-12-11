using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Tests.Numerics;

public sealed class SparseDirectSolverTests
{
    [Theory]
    [InlineData(SparseFactorizationMode.Ldlt, true)]
    [InlineData(SparseFactorizationMode.Ldlt, false)]
    [InlineData(SparseFactorizationMode.Cholesky, true)]
    [InlineData(SparseFactorizationMode.Cholesky, false)]
    public void Solve_Spd2DGridSystem_MatchesExactSolutionToMachinePrecision(
        SparseFactorizationMode mode,
        bool useRcm)
    {
        const int nx = 12;
        const int ny = 12;
        int n = nx * ny;

        // Shuffle DOFs to exercise RCM permutation + unpermutation.
        int[] map = Enumerable.Range(0, n).ToArray();
        var rng = new Random(1234);
        for (int i = n - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (map[i], map[j]) = (map[j], map[i]);
        }

        var coo = new CooMatrixBuilder(n, n, n * 5);
        for (int iy = 0; iy < ny; iy++)
        {
            for (int ix = 0; ix < nx; ix++)
            {
                int u = map[(iy * nx) + ix];
                coo.Add(u, u, 4.5); // strictly diagonally dominant -> SPD
                if (ix + 1 < nx)
                {
                    coo.AddSymmetric(u, map[(iy * nx) + ix + 1], -1.0);
                }

                if (iy + 1 < ny)
                {
                    coo.AddSymmetric(u, map[((iy + 1) * nx) + ix], -1.0);
                }
            }
        }

        CsrMatrix a = coo.ToCsr();
        double[] expected = new double[n];
        for (int i = 0; i < n; i++)
        {
            expected[i] = Math.Sin(0.1 * i) + (0.01 * i);
        }

        double[] rhs = new double[n];
        a.Multiply(expected, rhs);

        var options = new SparseSolverOptions
        {
            FactorizationMode = mode,
            UseRcmReordering = useRcm,
        };

        SparseSolveResult result = SparseDirectSolver.Solve(a, rhs, options: options);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsSingular);
        Assert.True(result.IsPositiveDefinite);
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.Solution);
        Assert.True(result.RelativeResidualNorm < 1e-13, $"Residual too large: {result.RelativeResidualNorm}");

        for (int i = 0; i < n; i++)
        {
            Assert.Equal(expected[i], result.Solution[i], 10);
        }

        if (useRcm)
        {
            Assert.True(result.ReorderedBandwidth < result.OriginalBandwidth);
        }
    }

    [Fact]
    public void Factorize_ReusedAcrossMultipleLoadCases_SolvesInPlaceWithoutHeapResultAllocation()
    {
        // Fixed-free 3-spring chain: k1 = 1000, k2 = 2000, k3 = 4000.
        var coo = new CooMatrixBuilder(3, 3);
        coo.AddElementMatrix([-1, 0], [1000.0, -1000.0, -1000.0, 1000.0]);
        coo.AddElementMatrix([0, 1], [2000.0, -2000.0, -2000.0, 2000.0]);
        coo.AddElementMatrix([1, 2], [4000.0, -4000.0, -4000.0, 4000.0]);
        CsrMatrix k = coo.ToCsr();

        SparseFactorization factor = SparseDirectSolver.Factorize(k);
        Assert.True(factor.IsPositiveDefinite);
        Assert.False(factor.IsSingular);

        // Load case 1: 400 N at tip (node 3).
        // u1 = 400/1000 = 0.4, u2 = 0.4 + 400/2000 = 0.6, u3 = 0.6 + 400/4000 = 0.7.
        double[] sol = new double[3];
        SparseSolveResult r1 = factor.Solve([0.0, 0.0, 400.0], sol);
        Assert.True(r1.IsSuccess);
        Assert.Null(r1.Solution);
        Assert.Equal(0.4, sol[0], 12);
        Assert.Equal(0.6, sol[1], 12);
        Assert.Equal(0.7, sol[2], 12);

        // Load case 2: 200 N at node 2.
        // u1 = 200/1000 = 0.2, u2 = 0.2 + 200/2000 = 0.3, u3 = 0.3.
        SparseSolveResult r2 = factor.Solve([0.0, 200.0, 0.0], sol);
        Assert.True(r2.IsSuccess);
        Assert.Equal(0.2, sol[0], 12);
        Assert.Equal(0.3, sol[1], 12);
        Assert.Equal(0.3, sol[2], 12);
    }

    [Fact]
    public void Solve_SemiDefiniteFreeFloatingSpringChain_FailsInStrictModeAndSolvesConsistentLoadInSemiDefiniteMode()
    {
        // Unrestrained 3-node spring chain (rank 2, 1 rigid-body mode along Dx):
        // k1 = 100 between N1 and N2, k2 = 200 between N2 and N3.
        var coo = new CooMatrixBuilder(3, 3);
        coo.AddElementMatrix([0, 1], [100.0, -100.0, -100.0, 100.0]);
        coo.AddElementMatrix([1, 2], [200.0, -200.0, -200.0, 200.0]);
        CsrMatrix k = coo.ToCsr();

        DofMap dofMap = DofMap.CreateUniform(["N1", "N2", "N3"], [StructuralDof.Dx]);

        // Self-equilibrated axial tension: -100 N on N1, +100 N on N3.
        double[] balancedRhs = [-100.0, 0.0, 100.0];

        // 1. Default strict mode rejects singular system and reports unstable Node & DOF.
        SparseSolveResult strictResult = SparseDirectSolver.Solve(k, balancedRhs, dofMap);
        Assert.False(strictResult.IsSuccess);
        Assert.True(strictResult.IsSingular);
        Assert.False(strictResult.IsPositiveDefinite);
        Assert.Single(strictResult.Diagnostics);
        Assert.Equal(InstabilityKind.ZeroPivot, strictResult.Diagnostics[0].Kind);
        Assert.NotNull(strictResult.Diagnostics[0].NodeId);
        Assert.Equal(StructuralDof.Dx, strictResult.Diagnostics[0].Dof);

        // 2. Semi-definite particular solution mode solves balanced load accurately.
        var psdOptions = new SparseSolverOptions
        {
            FactorizationMode = SparseFactorizationMode.Ldlt,
            AllowSemiDefiniteParticularSolution = true,
        };
        SparseSolveResult psdResult = SparseDirectSolver.Solve(k, balancedRhs, dofMap, psdOptions);
        Assert.True(psdResult.IsSuccess);
        Assert.True(psdResult.IsSingular);
        Assert.NotNull(psdResult.Solution);
        Assert.Single(psdResult.Diagnostics);
        Assert.True(psdResult.RelativeResidualNorm < 1e-13, $"Residual too large: {psdResult.RelativeResidualNorm}");

        // Relative elongations are unique regardless of rigid-body shift:
        // u2 - u1 = 100 / 100 = 1.0, u3 - u2 = 100 / 200 = 0.5.
        Assert.Equal(1.0, psdResult.Solution[1] - psdResult.Solution[0], 11);
        Assert.Equal(0.5, psdResult.Solution[2] - psdResult.Solution[1], 11);

        // 3. Unbalanced (inconsistent) load fails even in semi-definite mode.
        double[] unbalancedRhs = [100.0, 0.0, 0.0];
        SparseSolveResult inconsistentResult = SparseDirectSolver.Solve(k, unbalancedRhs, dofMap, psdOptions);
        Assert.False(inconsistentResult.IsSuccess);
        Assert.Contains(inconsistentResult.Diagnostics, d => d.Kind == InstabilityKind.InconsistentRightHandSide);
    }

    [Fact]
    public void Solve_DisconnectedNodeAndMechanism_ReportsExactUnstableNodeAndDofEvenWithRcm()
    {
        // 3 nodes x 2 DOFs (Dx, Rz) = 6 DOFs.
        // N1: Dx=0, Rz=1 (stiff)
        // N2: Dx=2 (stiff), Rz=3 (ZERO stiffness -> rotational mechanism!)
        // N3: Dx=4 (ZERO stiffness -> disconnected!), Rz=5 (stiff)
        DofMap dofMap = DofMap.CreateUniform(["N1", "N2", "N3"], [StructuralDof.Dx, StructuralDof.Rz]);

        var coo = new CooMatrixBuilder(6, 6);
        coo.AddSymmetric(0, 0, 500.0);
        coo.AddSymmetric(1, 1, 300.0);
        coo.AddSymmetric(2, 2, 400.0);
        coo.AddSymmetric(0, 2, -150.0);
        coo.AddSymmetric(5, 5, 250.0);
        coo.AddSymmetric(1, 5, -50.0);
        // DOFs 3 (N2.Rz) and 4 (N3.Dx) have zero stiffness.

        CsrMatrix k = coo.ToCsr();
        double[] rhs = [10.0, 5.0, 20.0, 0.0, 0.0, 15.0];

        SparseSolveResult result = SparseDirectSolver.Solve(k, rhs, dofMap, new SparseSolverOptions
        {
            UseRcmReordering = true,
        });

        Assert.False(result.IsSuccess);
        Assert.True(result.IsSingular);
        Assert.Equal(2, result.Diagnostics.Count);

        Assert.Contains(result.Diagnostics, d =>
            d.NodeId == "N2" &&
            d.Dof == StructuralDof.Rz &&
            d.OriginalDofIndex == 3 &&
            d.Kind == InstabilityKind.ZeroPivot);

        Assert.Contains(result.Diagnostics, d =>
            d.NodeId == "N3" &&
            d.Dof == StructuralDof.Dx &&
            d.OriginalDofIndex == 4 &&
            d.Kind == InstabilityKind.ZeroPivot);
    }

    [Fact]
    public void Solve_NearZeroPivotMechanism_ReportsNearZeroPivotWithNodeAndDof()
    {
        // Nearly singular 2x2: [[1000, -1000], [-1000, 1000 + 1e-11]]
        // Schur pivot d_1 = 1e-11, relative ratio = 1e-14 < 1e-12 -> NearZeroPivot.
        var coo = new CooMatrixBuilder(2, 2);
        coo.AddSymmetric(0, 0, 1000.0);
        coo.AddSymmetric(0, 1, -1000.0);
        coo.AddSymmetric(1, 1, 1000.0 + 1e-11);
        CsrMatrix k = coo.ToCsr();

        DofMap dofMap = DofMap.CreateUniform(["N1", "N2"], [StructuralDof.Dy]);
        SparseSolveResult result = SparseDirectSolver.Solve(k, [1.0, 1.0], dofMap, new SparseSolverOptions
        {
            UseRcmReordering = false,
            RelativePivotTolerance = 1e-12,
            AbsolutePivotTolerance = 1e-14,
        });

        Assert.False(result.IsSuccess);
        Assert.True(result.IsSingular);
        Assert.Single(result.Diagnostics);
        Assert.Equal(InstabilityKind.NearZeroPivot, result.Diagnostics[0].Kind);
        Assert.Equal("N2", result.Diagnostics[0].NodeId);
        Assert.Equal(StructuralDof.Dy, result.Diagnostics[0].Dof);
    }

    [Fact]
    public void Solve_SymmetricIndefiniteMatrix_LdltSucceedsWhileCholeskyReportsNegativePivot()
    {
        // A = [[4, 2], [2, -3]] -> d_0 = 4, l_10 = 0.5, d_1 = -3 - 1 = -4 (indefinite, non-singular).
        var coo = new CooMatrixBuilder(2, 2);
        coo.AddSymmetric(0, 0, 4.0);
        coo.AddSymmetric(0, 1, 2.0);
        coo.AddSymmetric(1, 1, -3.0);
        CsrMatrix a = coo.ToCsr();

        DofMap dofMap = DofMap.CreateUniform(["J1", "J2"], [StructuralDof.Dz]);
        double[] expected = [2.0, -1.0];
        double[] rhs = new double[2];
        a.Multiply(expected, rhs);

        // LDL^T solves indefinite system accurately.
        SparseSolveResult ldltResult = SparseDirectSolver.Solve(a, rhs, dofMap, new SparseSolverOptions
        {
            FactorizationMode = SparseFactorizationMode.Ldlt,
            UseRcmReordering = false,
        });

        Assert.True(ldltResult.IsSuccess);
        Assert.False(ldltResult.IsSingular);
        Assert.False(ldltResult.IsPositiveDefinite);
        Assert.NotNull(ldltResult.Solution);
        Assert.Equal(expected[0], ldltResult.Solution[0], 12);
        Assert.Equal(expected[1], ldltResult.Solution[1], 12);

        // Cholesky rejects negative pivot and reports J2.Dz.
        SparseSolveResult cholResult = SparseDirectSolver.Solve(a, rhs, dofMap, new SparseSolverOptions
        {
            FactorizationMode = SparseFactorizationMode.Cholesky,
            UseRcmReordering = false,
        });

        Assert.False(cholResult.IsSuccess);
        Assert.False(cholResult.IsPositiveDefinite);
        Assert.Single(cholResult.Diagnostics);
        Assert.Equal(InstabilityKind.NegativePivot, cholResult.Diagnostics[0].Kind);
        Assert.Equal("J2", cholResult.Diagnostics[0].NodeId);
        Assert.Equal(StructuralDof.Dz, cholResult.Diagnostics[0].Dof);
    }
}
