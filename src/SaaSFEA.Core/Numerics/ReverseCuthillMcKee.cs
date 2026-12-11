using System.Buffers;

namespace SaaSFEA.Core.Numerics;

/// <summary>
/// Represents a symmetric DOF permutation and its bandwidth/profile reduction metrics.
/// </summary>
public sealed class DofOrdering
{
    private readonly int[] _permutation;
    private readonly int[] _inversePermutation;

    /// <summary>
    /// Initializes a new <see cref="DofOrdering"/>.
    /// </summary>
    /// <param name="permutation">Maps new index to original index (<c>perm[newIdx] = oldIdx</c>).</param>
    /// <param name="inversePermutation">Maps original index to new index (<c>invPerm[oldIdx] = newIdx</c>).</param>
    /// <param name="originalBandwidth">Half-bandwidth before reordering.</param>
    /// <param name="reorderedBandwidth">Half-bandwidth after reordering.</param>
    /// <param name="originalProfile">Lower-triangle profile before reordering.</param>
    /// <param name="reorderedProfile">Lower-triangle profile after reordering.</param>
    public DofOrdering(
        int[] permutation,
        int[] inversePermutation,
        int originalBandwidth,
        int reorderedBandwidth,
        long originalProfile,
        long reorderedProfile)
    {
        ArgumentNullException.ThrowIfNull(permutation);
        ArgumentNullException.ThrowIfNull(inversePermutation);
        if (permutation.Length != inversePermutation.Length)
        {
            throw new ArgumentException("Permutation and inverse permutation must have identical lengths.");
        }

        _permutation = permutation;
        _inversePermutation = inversePermutation;
        OriginalBandwidth = originalBandwidth;
        ReorderedBandwidth = reorderedBandwidth;
        OriginalProfile = originalProfile;
        ReorderedProfile = reorderedProfile;
    }

    /// <summary>Gets the dimension of the ordering.</summary>
    public int Dimension => _permutation.Length;

    /// <summary>Gets the permutation mapping new DOF index to original DOF index.</summary>
    public ReadOnlySpan<int> Permutation => _permutation;

    /// <summary>Gets the inverse permutation mapping original DOF index to new DOF index.</summary>
    public ReadOnlySpan<int> InversePermutation => _inversePermutation;

    /// <summary>Gets the matrix half-bandwidth prior to reordering.</summary>
    public int OriginalBandwidth { get; }

    /// <summary>Gets the matrix half-bandwidth after reordering.</summary>
    public int ReorderedBandwidth { get; }

    /// <summary>Gets the lower-triangle skyline profile prior to reordering.</summary>
    public long OriginalProfile { get; }

    /// <summary>Gets the lower-triangle skyline profile after reordering.</summary>
    public long ReorderedProfile { get; }

    /// <summary>
    /// Creates an identity ordering for a system of dimension <paramref name="n"/>.
    /// </summary>
    /// <param name="n">System dimension.</param>
    /// <param name="bandwidth">Matrix half-bandwidth.</param>
    /// <param name="profile">Matrix lower-triangle profile.</param>
    /// <returns>The identity <see cref="DofOrdering"/>.</returns>
    public static DofOrdering Identity(int n, int bandwidth, long profile)
    {
        var perm = new int[n];
        var inv = new int[n];
        for (int i = 0; i < n; i++)
        {
            perm[i] = i;
            inv[i] = i;
        }

        return new DofOrdering(perm, inv, bandwidth, bandwidth, profile, profile);
    }
}

/// <summary>
/// Implements the Reverse Cuthill-McKee (RCM) graph reordering algorithm with George-Liu
/// pseudo-peripheral starting vertex discovery to reduce sparse matrix bandwidth and fill-in.
/// </summary>
public static class ReverseCuthillMcKee
{
    /// <summary>
    /// Computes a bandwidth- and profile-reducing symmetric permutation for a square <see cref="CsrMatrix"/>.
    /// Handles disconnected components and isolated vertices automatically.
    /// </summary>
    /// <param name="matrix">Square sparse matrix whose sparsity graph is to be reordered.</param>
    /// <returns>A <see cref="DofOrdering"/> containing the permutation and bandwidth metrics.</returns>
    public static DofOrdering ComputeOrdering(CsrMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (!matrix.IsSquare)
        {
            throw new ArgumentException("Matrix must be square for Reverse Cuthill-McKee reordering.", nameof(matrix));
        }

        int n = matrix.Rows;
        int origBandwidth = matrix.ComputeHalfBandwidth();
        long origProfile = matrix.ComputeProfile();

        if (n <= 2)
        {
            return DofOrdering.Identity(n, origBandwidth, origProfile);
        }

        // Build symmetrized adjacency list (excluding self-loops) in pooled arrays.
        ReadOnlySpan<int> rowPtr = matrix.RowPointers;
        ReadOnlySpan<int> colIdx = matrix.ColumnIndices;

        int[] deg = ArrayPool<int>.Shared.Rent(n);
        int[] adjPtr = ArrayPool<int>.Shared.Rent(n + 1);
        int[] adjCursor = ArrayPool<int>.Shared.Rent(n);
        int[] visited = ArrayPool<int>.Shared.Rent(n);
        int[] bfsQueue = ArrayPool<int>.Shared.Rent(n);
        int[] level = ArrayPool<int>.Shared.Rent(n);
        int[] neighborBuf = ArrayPool<int>.Shared.Rent(n);
        int[]? adjIdx = null;

        try
        {
            Array.Clear(deg, 0, n);
            Array.Clear(visited, 0, n);

            // Count undirected off-diagonal edges.
            for (int r = 0; r < n; r++)
            {
                int start = rowPtr[r];
                int end = rowPtr[r + 1];
                for (int p = start; p < end; p++)
                {
                    int c = colIdx[p];
                    if (c != r)
                    {
                        deg[r]++;
                    }
                }
            }

            adjPtr[0] = 0;
            for (int r = 0; r < n; r++)
            {
                adjPtr[r + 1] = adjPtr[r] + deg[r];
                adjCursor[r] = adjPtr[r];
            }

            int totalEdges = adjPtr[n];
            adjIdx = ArrayPool<int>.Shared.Rent(Math.Max(totalEdges, 1));

            for (int r = 0; r < n; r++)
            {
                int start = rowPtr[r];
                int end = rowPtr[r + 1];
                for (int p = start; p < end; p++)
                {
                    int c = colIdx[p];
                    if (c != r)
                    {
                        adjIdx[adjCursor[r]++] = c;
                    }
                }
            }

            var permutation = new int[n];
            var inversePermutation = new int[n];
            int placed = 0;
            int bfsStamp = 0;

            for (int seed = 0; seed < n; seed++)
            {
                if (visited[seed] != 0)
                {
                    continue;
                }

                // Isolated vertex.
                if (deg[seed] == 0)
                {
                    visited[seed] = 1;
                    permutation[placed++] = seed;
                    continue;
                }

                // Find pseudo-peripheral node in this connected component using George-Liu algorithm.
                int startNode = FindPseudoPeripheralNode(
                    seed, deg, adjPtr, adjIdx, bfsQueue, level, visited, ref bfsStamp);

                // Run Cuthill-McKee BFS from startNode.
                int compStart = placed;
                int qHead = 0;
                int qTail = 0;

                visited[startNode] = 1;
                bfsQueue[qTail++] = startNode;

                while (qHead < qTail)
                {
                    int u = bfsQueue[qHead++];
                    permutation[placed++] = u;

                    int nCount = 0;
                    int aStart = adjPtr[u];
                    int aEnd = adjPtr[u + 1];
                    for (int p = aStart; p < aEnd; p++)
                    {
                        int v = adjIdx[p];
                        if (visited[v] == 0)
                        {
                            visited[v] = 1;
                            neighborBuf[nCount++] = v;
                        }
                    }

                    // Sort unvisited neighbors by ascending degree (tie-break by index for determinism).
                    if (nCount > 1)
                    {
                        SortNeighborsByDegree(neighborBuf, nCount, deg);
                    }

                    for (int i = 0; i < nCount; i++)
                    {
                        bfsQueue[qTail++] = neighborBuf[i];
                    }
                }

                // Reverse this component's ordering (Reverse Cuthill-McKee).
                int compLen = placed - compStart;
                Array.Reverse(permutation, compStart, compLen);
            }

            for (int newIdx = 0; newIdx < n; newIdx++)
            {
                inversePermutation[permutation[newIdx]] = newIdx;
            }

            // Compute reordered bandwidth and profile without allocating a full permuted matrix.
            int newBandwidth = 0;
            long newProfile = 0;
            for (int newRow = 0; newRow < n; newRow++)
            {
                int oldRow = permutation[newRow];
                int minCol = newRow;
                int start = rowPtr[oldRow];
                int end = rowPtr[oldRow + 1];

                for (int p = start; p < end; p++)
                {
                    int newCol = inversePermutation[colIdx[p]];
                    int diff = Math.Abs(newRow - newCol);
                    if (diff > newBandwidth)
                    {
                        newBandwidth = diff;
                    }

                    if (newCol < minCol)
                    {
                        minCol = newCol;
                    }
                }

                newProfile += newRow - minCol;
            }

            return new DofOrdering(
                permutation,
                inversePermutation,
                origBandwidth,
                newBandwidth,
                origProfile,
                newProfile);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(deg);
            ArrayPool<int>.Shared.Return(adjPtr);
            ArrayPool<int>.Shared.Return(adjCursor);
            ArrayPool<int>.Shared.Return(visited);
            ArrayPool<int>.Shared.Return(bfsQueue);
            ArrayPool<int>.Shared.Return(level);
            ArrayPool<int>.Shared.Return(neighborBuf);
            if (adjIdx is not null)
            {
                ArrayPool<int>.Shared.Return(adjIdx);
            }
        }
    }

    private static int FindPseudoPeripheralNode(
        int start,
        int[] deg,
        int[] adjPtr,
        int[] adjIdx,
        int[] bfsQueue,
        int[] level,
        int[] permanentVisited,
        ref int stamp)
    {
        int current = start;
        int bestDepth = -1;

        // Limit iterations to guarantee O(E) worst-case runtime.
        for (int iter = 0; iter < 8; iter++)
        {
            stamp++;
            int marker = -stamp; // negative markers distinguish temporary BFS from permanentVisited == 1

            int qHead = 0;
            int qTail = 0;
            bfsQueue[qTail++] = current;
            permanentVisited[current] = marker;
            level[current] = 0;

            int maxLevel = 0;
            int lastLevelStart = 0;

            while (qHead < qTail)
            {
                int u = bfsQueue[qHead++];
                int nextLevel = level[u] + 1;
                int aStart = adjPtr[u];
                int aEnd = adjPtr[u + 1];

                for (int p = aStart; p < aEnd; p++)
                {
                    int v = adjIdx[p];
                    if (permanentVisited[v] != marker && permanentVisited[v] != 1)
                    {
                        permanentVisited[v] = marker;
                        level[v] = nextLevel;
                        if (nextLevel > maxLevel)
                        {
                            maxLevel = nextLevel;
                            lastLevelStart = qTail;
                        }

                        bfsQueue[qTail++] = v;
                    }
                }
            }

            // Pick minimum-degree node in the last level set.
            int candidate = bfsQueue[lastLevelStart];
            int minDeg = deg[candidate];
            for (int i = lastLevelStart + 1; i < qTail; i++)
            {
                int node = bfsQueue[i];
                if (deg[node] < minDeg || (deg[node] == minDeg && node < candidate))
                {
                    minDeg = deg[node];
                    candidate = node;
                }
            }

            // Reset temporary marks back to 0 so component remains unvisited for main RCM pass.
            for (int i = 0; i < qTail; i++)
            {
                permanentVisited[bfsQueue[i]] = 0;
            }

            if (maxLevel <= bestDepth)
            {
                break;
            }

            bestDepth = maxLevel;
            current = candidate;
        }

        return current;
    }

    private static void SortNeighborsByDegree(int[] buffer, int count, int[] deg)
    {
        // Insertion sort is fastest for small vertex degrees typical in FEA meshes.
        for (int i = 1; i < count; i++)
        {
            int key = buffer[i];
            int keyDeg = deg[key];
            int j = i - 1;

            while (j >= 0 && (deg[buffer[j]] > keyDeg || (deg[buffer[j]] == keyDeg && buffer[j] > key)))
            {
                buffer[j + 1] = buffer[j];
                j--;
            }

            buffer[j + 1] = key;
        }
    }
}
