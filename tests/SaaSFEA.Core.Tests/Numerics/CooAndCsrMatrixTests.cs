using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Tests.Numerics;

public sealed class CooAndCsrMatrixTests
{
    [Fact]
    public void CooToCsr_SumsDuplicatesAndSortsColumns()
    {
        var coo = new CooMatrixBuilder(3, 3);
        coo.Add(0, 2, 1.5);
        coo.Add(0, 0, 4.0);
        coo.Add(0, 2, 2.5); // duplicate (0, 2) -> sums to 4.0
        coo.Add(1, 1, 5.0);
        coo.Add(2, 0, 4.0);
        coo.Add(2, 2, 6.0);
        coo.Add(1, 0, 3.0);
        coo.Add(1, 0, -3.0); // cancels out to 0.0 -> dropped

        CsrMatrix csr = coo.ToCsr();

        Assert.Equal(3, csr.Rows);
        Assert.Equal(3, csr.Cols);
        Assert.Equal(5, csr.NonZeroCount);
        Assert.Equal(4.0, csr.GetValue(0, 0), 12);
        Assert.Equal(0.0, csr.GetValue(0, 1), 12);
        Assert.Equal(4.0, csr.GetValue(0, 2), 12);
        Assert.Equal(0.0, csr.GetValue(1, 0), 12);
        Assert.Equal(5.0, csr.GetValue(1, 1), 12);
        Assert.Equal(4.0, csr.GetValue(2, 0), 12);
        Assert.Equal(6.0, csr.GetValue(2, 2), 12);
        Assert.True(csr.IsSymmetric());
    }

    [Fact]
    public void CooAddElementMatrix_SkipsRestrainedNegativeDofsAndAssemblesCorrectly()
    {
        // Two 1D spring elements: k1 = 100 between node 0 (fixed -> -1) and node 1 (DOF 0),
        // k2 = 200 between node 1 (DOF 0) and node 2 (DOF 1).
        var coo = new CooMatrixBuilder(2, 2);
        double[] k1 = [100.0, -100.0, -100.0, 100.0];
        double[] k2 = [200.0, -200.0, -200.0, 200.0];

        coo.AddElementMatrix([-1, 0], k1);
        coo.AddElementMatrix([0, 1], k2);

        CsrMatrix csr = coo.ToCsr();

        Assert.Equal(300.0, csr.GetValue(0, 0), 12);
        Assert.Equal(-200.0, csr.GetValue(0, 1), 12);
        Assert.Equal(-200.0, csr.GetValue(1, 0), 12);
        Assert.Equal(200.0, csr.GetValue(1, 1), 12);

        double[] x = [2.0, 3.0];
        double[] y = new double[2];
        csr.Multiply(x, y);

        Assert.Equal(0.0, y[0], 12);   // 300*2 - 200*3 = 0
        Assert.Equal(200.0, y[1], 12); // -200*2 + 200*3 = 200
    }

    [Fact]
    public void CsrMatrix_ExtractDiagonalAndMetrics_AreAccurate()
    {
        var coo = new CooMatrixBuilder(4, 4);
        coo.AddSymmetric(0, 0, 10.0);
        coo.AddSymmetric(1, 1, 20.0);
        coo.AddSymmetric(2, 2, 30.0);
        coo.AddSymmetric(3, 3, 40.0);
        coo.AddSymmetric(0, 3, -5.0);

        CsrMatrix csr = coo.ToCsr();
        double[] diag = new double[4];
        csr.ExtractDiagonal(diag);

        Assert.Equal([10.0, 20.0, 30.0, 40.0], diag);
        Assert.Equal(3, csr.ComputeHalfBandwidth());
        Assert.Equal(3, csr.ComputeProfile());
    }
}
