using System.Buffers;

namespace SaaSFEA.Core.Numerics;

/// <summary>
/// High-performance Coordinate (COO) triplet accumulator that assembles finite-element
/// stiffness contributions into a sorted <see cref="CsrMatrix"/> using <see cref="ArrayPool{T}"/>
/// temporary workspaces to minimize GC pressure in Blazor WebAssembly.
/// </summary>
public sealed class CooMatrixBuilder
{
    private int[] _rows;
    private int[] _cols;
    private double[] _values;
    private int _count;

    /// <summary>
    /// Initializes a new <see cref="CooMatrixBuilder"/> for a matrix of the specified dimensions.
    /// </summary>
    /// <param name="rows">Number of rows (non-negative).</param>
    /// <param name="cols">Number of columns (non-negative).</param>
    /// <param name="initialCapacity">Initial triplet storage capacity.</param>
    public CooMatrixBuilder(int rows, int cols, int initialCapacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(cols);
        ArgumentOutOfRangeException.ThrowIfNegative(initialCapacity);

        Rows = rows;
        Cols = cols;

        int cap = Math.Max(initialCapacity, 16);
        _rows = new int[cap];
        _cols = new int[cap];
        _values = new double[cap];
    }

    /// <summary>Gets the number of rows in the target matrix.</summary>
    public int Rows { get; }

    /// <summary>Gets the number of columns in the target matrix.</summary>
    public int Cols { get; }

    /// <summary>Gets the number of accumulated COO triplets (before duplicate summation).</summary>
    public int TripletCount => _count;

    /// <summary>
    /// Accumulates a single value at (<paramref name="row"/>, <paramref name="col"/>).
    /// Duplicate entries are summed during <see cref="ToCsr"/>.
    /// </summary>
    /// <param name="row">Zero-based row index.</param>
    /// <param name="col">Zero-based column index.</param>
    /// <param name="value">Finite scalar value to add.</param>
    public void Add(int row, int col, double value)
    {
        if ((uint)row >= (uint)Rows)
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }

        if ((uint)col >= (uint)Cols)
        {
            throw new ArgumentOutOfRangeException(nameof(col));
        }

        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Matrix entry must be finite.");
        }

        if (value == 0.0)
        {
            return;
        }

        EnsureCapacity(_count + 1);
        _rows[_count] = row;
        _cols[_count] = col;
        _values[_count] = value;
        _count++;
    }

    /// <summary>
    /// Accumulates a symmetric contribution at (<paramref name="row"/>, <paramref name="col"/>)
    /// and, when <paramref name="row"/> differs from <paramref name="col"/>, also at (<paramref name="col"/>, <paramref name="row"/>).
    /// </summary>
    /// <param name="row">Zero-based row index.</param>
    /// <param name="col">Zero-based column index.</param>
    /// <param name="value">Finite scalar value to add symmetrically.</param>
    public void AddSymmetric(int row, int col, double value)
    {
        Add(row, col, value);
        if (row != col)
        {
            Add(col, row, value);
        }
    }

    /// <summary>
    /// Scatters a dense row-major element matrix into the global COO builder.
    /// Negative DOF indices in <paramref name="dofIndices"/> (e.g., restrained DOFs) are skipped automatically.
    /// </summary>
    /// <param name="dofIndices">Global DOF indices of length <c>m</c>.</param>
    /// <param name="elementMatrixRowMajor">Row-major dense matrix of length <c>m * m</c>.</param>
    public void AddElementMatrix(ReadOnlySpan<int> dofIndices, ReadOnlySpan<double> elementMatrixRowMajor)
    {
        int m = dofIndices.Length;
        if (elementMatrixRowMajor.Length != m * m)
        {
            throw new ArgumentException(
                $"Element matrix length must equal {m * m} for {m} DOFs.",
                nameof(elementMatrixRowMajor));
        }

        for (int i = 0; i < m; i++)
        {
            int gi = dofIndices[i];
            if (gi < 0)
            {
                continue;
            }

            int rowOffset = i * m;
            for (int j = 0; j < m; j++)
            {
                int gj = dofIndices[j];
                if (gj < 0)
                {
                    continue;
                }

                double val = elementMatrixRowMajor[rowOffset + j];
                if (val != 0.0)
                {
                    Add(gi, gj, val);
                }
            }
        }
    }

    /// <summary>
    /// Clears all accumulated triplets while retaining the underlying buffer capacity.
    /// </summary>
    public void Clear()
    {
        _count = 0;
    }

    /// <summary>
    /// Assembles all accumulated COO triplets into a sorted <see cref="CsrMatrix"/>,
    /// summing duplicate (<c>row</c>, <c>col</c>) entries and dropping entries whose absolute value
    /// is strictly less than or equal to <paramref name="dropTolerance"/>.
    /// </summary>
    /// <param name="dropTolerance">
    /// Optional non-negative threshold; summed entries with <c>|v| &lt;= dropTolerance</c> are omitted
    /// (except exact zero entries are always omitted when <c>dropTolerance == 0.0</c>).
    /// </param>
    /// <returns>The assembled <see cref="CsrMatrix"/>.</returns>
    public CsrMatrix ToCsr(double dropTolerance = 0.0)
    {
        if (dropTolerance < 0.0 || !double.IsFinite(dropTolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(dropTolerance), "Drop tolerance must be finite and non-negative.");
        }

        int rows = Rows;
        int nnzRaw = _count;
        if (nnzRaw == 0)
        {
            return new CsrMatrix(rows, Cols, new int[rows + 1], [], []);
        }

        int[] rowCounts = ArrayPool<int>.Shared.Rent(rows + 1);
        int[] tempCols = ArrayPool<int>.Shared.Rent(nnzRaw);
        double[] tempVals = ArrayPool<double>.Shared.Rent(nnzRaw);
        int[] writeOffsets = ArrayPool<int>.Shared.Rent(rows);

        try
        {
            Array.Clear(rowCounts, 0, rows + 1);

            // 1. Counting sort by row.
            for (int i = 0; i < nnzRaw; i++)
            {
                rowCounts[_rows[i] + 1]++;
            }

            for (int r = 0; r < rows; r++)
            {
                rowCounts[r + 1] += rowCounts[r];
                writeOffsets[r] = rowCounts[r];
            }

            for (int i = 0; i < nnzRaw; i++)
            {
                int r = _rows[i];
                int pos = writeOffsets[r]++;
                tempCols[pos] = _cols[i];
                tempVals[pos] = _values[i];
            }

            // 2. Sort columns within each row and compress duplicates in-place.
            var finalRowPtr = new int[rows + 1];
            int writePos = 0;

            for (int r = 0; r < rows; r++)
            {
                int start = rowCounts[r];
                int end = rowCounts[r + 1];
                int len = end - start;

                if (len > 1)
                {
                    Array.Sort(tempCols, tempVals, start, len);
                }

                int p = start;
                while (p < end)
                {
                    int col = tempCols[p];
                    double sum = tempVals[p];
                    p++;

                    while (p < end && tempCols[p] == col)
                    {
                        sum += tempVals[p];
                        p++;
                    }

                    if (Math.Abs(sum) > dropTolerance)
                    {
                        tempCols[writePos] = col;
                        tempVals[writePos] = sum;
                        writePos++;
                    }
                }

                finalRowPtr[r + 1] = writePos;
            }

            var finalCols = new int[writePos];
            var finalVals = new double[writePos];
            Array.Copy(tempCols, 0, finalCols, 0, writePos);
            Array.Copy(tempVals, 0, finalVals, 0, writePos);

            return CsrMatrix.CreateTrusted(rows, Cols, finalRowPtr, finalCols, finalVals);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rowCounts);
            ArrayPool<int>.Shared.Return(tempCols);
            ArrayPool<double>.Shared.Return(tempVals);
            ArrayPool<int>.Shared.Return(writeOffsets);
        }
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _rows.Length)
        {
            return;
        }

        int newCap = Math.Max(_rows.Length * 2, required);
        Array.Resize(ref _rows, newCap);
        Array.Resize(ref _cols, newCap);
        Array.Resize(ref _values, newCap);
    }
}
