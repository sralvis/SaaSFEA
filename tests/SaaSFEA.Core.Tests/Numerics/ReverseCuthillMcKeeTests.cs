using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Tests.Numerics;

public sealed class ReverseCuthillMcKeeTests
{
    [Fact]
    public void Rcm_DramaticallyReducesBandwidthAndProfileOnScrambled2DGrid()
    {
        const int nx = 10;
        const int ny = 10;
        int n = nx * ny;

        // Deterministic pseudo-random permutation of grid node indices to create a wide bandwidth.
        int[] scramble = new int[n];
        for (int i = 0; i < n; i++)
        {
            scramble[i] = i;
        }

        var rng = new Random(42);
        for (int i = n - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (scramble[i], scramble[j]) = (scramble[j], scramble[i]);
        }

        var coo = new CooMatrixBuilder(n, n, n * 5);
        for (int iy = 0; iy < ny; iy++)
        {
            for (int ix = 0; ix < nx; ix++)
            {
                int u = scramble[(iy * nx) + ix];
                coo.Add(u, u, 4.0);
                if (ix + 1 < nx)
                {
                    int v = scramble[(iy * nx) + ix + 1];
                    coo.AddSymmetric(u, v, -1.0);
                }

                if (iy + 1 < ny)
                {
                    int v = scramble[((iy + 1) * nx) + ix];
                    coo.AddSymmetric(u, v, -1.0);
                }
            }
        }

        CsrMatrix matrix = coo.ToCsr();
        DofOrdering ordering = ReverseCuthillMcKee.ComputeOrdering(matrix);

        // Verify valid bijection.
        var seen = new bool[n];
        for (int i = 0; i < n; i++)
        {
            int oldIdx = ordering.Permutation[i];
            Assert.InRange(oldIdx, 0, n - 1);
            Assert.False(seen[oldIdx]);
            seen[oldIdx] = true;
            Assert.Equal(i, ordering.InversePermutation[oldIdx]);
        }

        // Scrambled 10x10 grid has bandwidth ~90; RCM should bring it down near ~10-12.
        Assert.True(ordering.OriginalBandwidth > 60, $"Expected scrambled bandwidth > 60, got {ordering.OriginalBandwidth}");
        Assert.True(ordering.ReorderedBandwidth <= 14, $"Expected RCM bandwidth <= 14, got {ordering.ReorderedBandwidth}");
        Assert.True(ordering.ReorderedProfile < ordering.OriginalProfile / 3,
            $"Expected significant profile reduction: {ordering.OriginalProfile} -> {ordering.ReorderedProfile}");

        // Verify PermuteSymmetric matches reported bandwidth and profile.
        CsrMatrix permuted = matrix.PermuteSymmetric(ordering.Permutation, ordering.InversePermutation);
        Assert.Equal(ordering.ReorderedBandwidth, permuted.ComputeHalfBandwidth());
        Assert.Equal(ordering.ReorderedProfile, permuted.ComputeProfile());
        Assert.True(permuted.IsSymmetric());
    }

    [Fact]
    public void Rcm_HandlesDisconnectedComponentsAndIsolatedVertices()
    {
        // Component 1: chain 0 - 4 - 2 - 6
        // Component 2: chain 1 - 5
        // Isolated vertices: 3, 7
        var coo = new CooMatrixBuilder(8, 8);
        for (int i = 0; i < 8; i++)
        {
            coo.Add(i, i, 2.0);
        }

        coo.AddSymmetric(0, 4, -1.0);
        coo.AddSymmetric(4, 2, -1.0);
        coo.AddSymmetric(2, 6, -1.0);
        coo.AddSymmetric(1, 5, -1.0);

        CsrMatrix matrix = coo.ToCsr();
        DofOrdering ordering = ReverseCuthillMcKee.ComputeOrdering(matrix);

        Assert.Equal(4, ordering.OriginalBandwidth);
        Assert.Equal(1, ordering.ReorderedBandwidth);

        // All 8 vertices accounted for.
        int[] sorted = ordering.Permutation.ToArray();
        Array.Sort(sorted);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], sorted);
    }
}
