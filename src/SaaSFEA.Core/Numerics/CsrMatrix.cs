using System.Buffers;

namespace SaaSFEA.Core.Numerics;

/// <summary>
/// Immutable Compressed Sparse Row (CSR) matrix optimized for zero-allocation numerical kernels
/// in Blazor WebAssembly. Column indices within each row are strictly sorted in ascending order.
/// </summary>
public sealed class CsrMatrix
{
    private readonly int[] _rowPointers;
    private readonly int[] _columnIndices;
    private readonly double[] _values;

    /// <summary>
    /// Initializes a new <see cref="CsrMatrix"/> from validated CSR arrays.
    /// </summary>
    /// <param name="rows">Number of rows (non-negative).</param>
    /// <param name="cols">Number of columns (non-negative).</param>
    /// <param name="rowPointers">Row pointer array of length <c>rows + 1</c>.</param>
    /// <param name="columnIndices">Sorted column index array of length <c>rowPointers[rows]</c>.</param>
    /// <param name="values">Non-zero value array matching <paramref name="columnIndices"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when dimensions are negative.</exception>
    /// <exception cref="ArgumentException">Thrown when CSR arrays are inconsistent or unsorted.</exception>
    public CsrMatrix(int rows, int cols, int[] rowPointers, int[] columnIndices, double[] values)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(cols);
        ArgumentNullException.ThrowIfNull(rowPointers);
        ArgumentNullException.ThrowIfNull(columnIndices);
        ArgumentNullException.ThrowIfNull(values);

        if (rowPointers.Length != rows + 1)
        {
            throw new ArgumentException($"RowPointers length must be {rows + 1}.", nameof(rowPointers));
        }

        if (rowPointers[0] != 0)
        {
            throw new ArgumentException("RowPointers[0] must be 0.", nameof(rowPointers));
        }

        int nnz = rowPointers[rows];
        if (columnIndices.Length != nnz || values.Length != nnz)
        {
            throw new ArgumentException($"ColumnIndices and Values lengths must equal {nnz}.", nameof(columnIndices));
        }

        for (int r = 0; r < rows; r++)
        {
            int start = rowPointers[r];
            int end = rowPointers[r + 1];
            if (end < start || end > nnz)
            {
                throw new ArgumentException($"Invalid row pointer bounds at row {r}.", nameof(rowPointers));
            }

            int prevCol = -1;
            for (int p = start; p < end; p++)
            {
                int c = columnIndices[p];
                if ((uint)c >= (uint)cols)
                {
                    throw new ArgumentException($"Column index {c} out of range [0, {cols}).", nameof(columnIndices));
                }

                if (c <= prevCol)
                {
                    throw new ArgumentException(
                        $"Column indices in row {r} must be strictly ascending without duplicates.",
                        nameof(columnIndices));
                }

                prevCol = c;
            }
        }

        Rows = rows;
        Cols = cols;
        _rowPointers = rowPointers;
        _columnIndices = columnIndices;
        _values = values;
    }

    /// <summary>Gets the number of rows in the matrix.</summary>
    public int Rows { get; }

    /// <summary>Gets the number of columns in the matrix.</summary>
    public int Cols { get; }

    /// <summary>Gets whether the matrix is square (<c>Rows == Cols</c>).</summary>
    public bool IsSquare => Rows == Cols;

    /// <summary>Gets the number of stored non-zero entries.</summary>
    public int NonZeroCount => _values.Length;

    /// <summary>Gets a read-only span over the CSR row pointer array.</summary>
    public ReadOnlySpan<int> RowPointers => _rowPointers;

    /// <summary>Gets a read-only span over the CSR column index array.</summary>
    public ReadOnlySpan<int> ColumnIndices => _columnIndices;

    /// <summary>Gets a read-only span over the CSR non-zero value array.</summary>
    public ReadOnlySpan<double> Values => _values;

    /// <summary>
    /// Retrieves the matrix entry at (<paramref name="row"/>, <paramref name="col"/>),
    /// returning <c>0.0</c> if the entry is structurally zero.
    /// </summary>
    /// <param name="row">Zero-based row index.</param>
    /// <param name="col">Zero-based column index.</param>
    /// <returns>The value at (<paramref name="row"/>, <paramref name="col"/>).</returns>
    public double GetValue(int row, int col)
    {
        if ((uint)row >= (uint)Rows)
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }

        if ((uint)col >= (uint)Cols)
        {
            throw new ArgumentOutOfRangeException(nameof(col));
        }

        int start = _rowPointers[row];
        int length = _rowPointers[row + 1] - start;
        int idx = _columnIndices.AsSpan(start, length).BinarySearch(col);
        return idx >= 0 ? _values[start + idx] : 0.0;
    }

    /// <summary>
    /// Extracts the main diagonal of a square matrix into <paramref name="diagonal"/>.
    /// </summary>
    /// <param name="diagonal">Destination span of length <see cref="Rows"/>.</param>
    public void ExtractDiagonal(Span<double> diagonal)
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException("Matrix must be square to extract its diagonal.");
        }

        if (diagonal.Length != Rows)
        {
            throw new ArgumentException($"Destination span length must equal {Rows}.", nameof(diagonal));
        }

        for (int r = 0; r < Rows; r++)
        {
            int start = _rowPointers[r];
            int length = _rowPointers[r + 1] - start;
            int idx = _columnIndices.AsSpan(start, length).BinarySearch(r);
            diagonal[r] = idx >= 0 ? _values[start + idx] : 0.0;
        }
    }

    /// <summary>
    /// Computes the sparse matrix-vector product <c>y = A * x</c>.
    /// </summary>
    /// <param name="x">Input vector of length <see cref="Cols"/>.</param>
    /// <param name="y">Output vector of length <see cref="Rows"/>.</param>
    public void Multiply(ReadOnlySpan<double> x, Span<double> y)
    {
        if (x.Length != Cols)
        {
            throw new ArgumentException($"Input vector length must equal {Cols}.", nameof(x));
        }

        if (y.Length != Rows)
        {
            throw new ArgumentException($"Output vector length must equal {Rows}.", nameof(y));
        }

        for (int r = 0; r < Rows; r++)
        {
            double sum = 0.0;
            int end = _rowPointers[r + 1];
            for (int p = _rowPointers[r]; p < end; p++)
            {
                sum += _values[p] * x[_columnIndices[p]];
            }

            y[r] = sum;
        }
    }

    /// <summary>
    /// Computes the relative Euclidean residual norm <c>||b - A * x||_2 / max(||b||_2, 1e-30)</c>.
    /// </summary>
    /// <param name="x">Candidate solution vector of length <see cref="Cols"/>.</param>
    /// <param name="b">Right-hand side vector of length <see cref="Rows"/>.</param>
    /// <returns>The relative Euclidean residual norm.</returns>
    public double ComputeRelativeResidualNorm(ReadOnlySpan<double> x, ReadOnlySpan<double> b)
    {
        if (x.Length != Cols)
        {
            throw new ArgumentException($"Solution vector length must equal {Cols}.", nameof(x));
        }

        if (b.Length != Rows)
        {
            throw new ArgumentException($"Right-hand side vector length must equal {Rows}.", nameof(b));
        }

        double residualSq = 0.0;
        double rhsSq = 0.0;

        for (int r = 0; r < Rows; r++)
        {
            double ax = 0.0;
            int end = _rowPointers[r + 1];
            for (int p = _rowPointers[r]; p < end; p++)
            {
                ax += _values[p] * x[_columnIndices[p]];
            }

            double diff = b[r] - ax;
            residualSq += diff * diff;
            rhsSq += b[r] * b[r];
        }

        double rhsNorm = Math.Sqrt(rhsSq);
        return Math.Sqrt(residualSq) / Math.Max(rhsNorm, 1e-30);
    }

    /// <summary>
    /// Computes the half-bandwidth <c>max(|i - j|)</c> over all stored entries in a square matrix.
    /// </summary>
    /// <returns>The half-bandwidth (0 for a diagonal or empty matrix).</returns>
    public int ComputeHalfBandwidth()
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException("Matrix must be square to compute bandwidth.");
        }

        int maxDiff = 0;
        for (int r = 0; r < Rows; r++)
        {
            int start = _rowPointers[r];
            int end = _rowPointers[r + 1];
            if (start == end)
            {
                continue;
            }

            int leftDiff = Math.Abs(r - _columnIndices[start]);
            int rightDiff = Math.Abs(_columnIndices[end - 1] - r);
            if (leftDiff > maxDiff)
            {
                maxDiff = leftDiff;
            }

            if (rightDiff > maxDiff)
            {
                maxDiff = rightDiff;
            }
        }

        return maxDiff;
    }

    /// <summary>
    /// Computes the lower-triangle skyline profile <c>sum_i (i - min_{j &lt;= i, A_ij != 0} j)</c>.
    /// </summary>
    /// <returns>The skyline profile (envelope size excluding diagonal).</returns>
    public long ComputeProfile()
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException("Matrix must be square to compute profile.");
        }

        long profile = 0;
        for (int r = 0; r < Rows; r++)
        {
            int start = _rowPointers[r];
            int end = _rowPointers[r + 1];
            if (start < end && _columnIndices[start] < r)
            {
                profile += r - _columnIndices[start];
            }
        }

        return profile;
    }

    /// <summary>
    /// Forms the symmetrically permuted matrix <c>B = P * A * P^T</c> such that
    /// <c>B[newRow, newCol] = A[permutation[newRow], permutation[newCol]]</c>.
    /// </summary>
    /// <param name="permutation">Permutation array mapping new index to old index.</param>
    /// <param name="inversePermutation">Inverse permutation mapping old index to new index.</param>
    /// <returns>The symmetrically permuted <see cref="CsrMatrix"/> with sorted column indices.</returns>
    public CsrMatrix PermuteSymmetric(ReadOnlySpan<int> permutation, ReadOnlySpan<int> inversePermutation)
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException("Matrix must be square to apply symmetric permutation.");
        }

        int n = Rows;
        if (permutation.Length != n || inversePermutation.Length != n)
        {
            throw new ArgumentException($"Permutation arrays must have length {n}.", nameof(permutation));
        }

        var newRowPointers = new int[n + 1];
        for (int newRow = 0; newRow < n; newRow++)
        {
            int oldRow = permutation[newRow];
            newRowPointers[newRow + 1] = newRowPointers[newRow] + (_rowPointers[oldRow + 1] - _rowPointers[oldRow]);
        }

        int nnz = newRowPointers[n];
        var newCols = new int[nnz];
        var newVals = new double[nnz];

        for (int newRow = 0; newRow < n; newRow++)
        {
            int oldRow = permutation[newRow];
            int oldStart = _rowPointers[oldRow];
            int oldEnd = _rowPointers[oldRow + 1];
            int destStart = newRowPointers[newRow];
            int count = oldEnd - oldStart;

            for (int k = 0; k < count; k++)
            {
                newCols[destStart + k] = inversePermutation[_columnIndices[oldStart + k]];
                newVals[destStart + k] = _values[oldStart + k];
            }

            // Sort column indices and corresponding values within this row.
            if (count > 1)
            {
                Array.Sort(newCols, newVals, destStart, count);
            }
        }

        return new CsrMatrix(n, n, newRowPointers, newCols, newVals);
    }

    /// <summary>
    /// Verifies that the matrix is numerically symmetric within <paramref name="tolerance"/>.
    /// </summary>
    /// <param name="tolerance">Absolute tolerance for <c>|A_ij - A_ji|</c>.</param>
    /// <returns><see langword="true"/> if symmetric within tolerance; otherwise <see langword="false"/>.</returns>
    public bool IsSymmetric(double tolerance = 1e-10)
    {
        if (!IsSquare)
        {
            return false;
        }

        for (int r = 0; r < Rows; r++)
        {
            int end = _rowPointers[r + 1];
            for (int p = _rowPointers[r]; p < end; p++)
            {
                int c = _columnIndices[p];
                if (c <= r)
                {
                    continue;
                }

                double transposed = GetValue(c, r);
                if (Math.Abs(_values[p] - transposed) > tolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    internal static CsrMatrix CreateTrusted(int rows, int cols, int[] rowPointers, int[] columnIndices, double[] values)
    {
        return new CsrMatrix(rows, cols, rowPointers, columnIndices, values);
    }
}
