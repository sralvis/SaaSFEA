using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Represents the local 3D orthonormal coordinate frame, projected 2D nodal coordinates,
/// surface area, and local-to-global 3D transformation operators for a 3-node or 4-node flat shell element.
/// </summary>
public sealed class ShellLocalFrame
{
    /// <summary>Gets the number of corner nodes (3 for triangle, 4 for quadrilateral).</summary>
    public int NodeCount { get; }

    /// <summary>Gets the local X unit vector in global coordinates (row 0 of <c>R</c>).</summary>
    public (double X, double Y, double Z) AxisX { get; }

    /// <summary>Gets the local Y unit vector in global coordinates (row 1 of <c>R</c>).</summary>
    public (double X, double Y, double Z) AxisY { get; }

    /// <summary>Gets the local Z outward normal unit vector in global coordinates (row 2 of <c>R</c>).</summary>
    public (double X, double Y, double Z) AxisZ { get; }

    /// <summary>Gets the element centroid in global coordinates (meters).</summary>
    public (double X, double Y, double Z) CentroidGlobal { get; }

    /// <summary>Gets the projected local X coordinates of the corner nodes relative to the centroid (meters).</summary>
    public double[] LocalX { get; }

    /// <summary>Gets the projected local Y coordinates of the corner nodes relative to the centroid (meters).</summary>
    public double[] LocalY { get; }

    /// <summary>Gets the projected planar surface area of the element in m².</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Gets the maximum out-of-plane node offset from the mean plane in meters (0 for perfectly flat shells).</summary>
    public double MaxWarpingMeters { get; }

    private readonly double _r00, _r01, _r02;
    private readonly double _r10, _r11, _r12;
    private readonly double _r20, _r21, _r22;

    private ShellLocalFrame(
        int nodeCount,
        (double X, double Y, double Z) axisX,
        (double X, double Y, double Z) axisY,
        (double X, double Y, double Z) axisZ,
        (double X, double Y, double Z) centroidGlobal,
        double[] localX,
        double[] localY,
        double areaSquareMeters,
        double maxWarpingMeters)
    {
        NodeCount = nodeCount;
        AxisX = axisX;
        AxisY = axisY;
        AxisZ = axisZ;
        CentroidGlobal = centroidGlobal;
        LocalX = localX;
        LocalY = localY;
        AreaSquareMeters = areaSquareMeters;
        MaxWarpingMeters = maxWarpingMeters;

        _r00 = axisX.X; _r01 = axisX.Y; _r02 = axisX.Z;
        _r10 = axisY.X; _r11 = axisY.Y; _r12 = axisY.Z;
        _r20 = axisZ.X; _r21 = axisZ.Y; _r22 = axisZ.Z;
    }

    /// <summary>
    /// Constructs a <see cref="ShellLocalFrame"/> for a 3-node triangle or 4-node quadrilateral element.
    /// </summary>
    /// <param name="nodes">Ordered corner nodes (3 or 4).</param>
    /// <param name="materialAngle">Optional in-plane rotation angle of the local X-axis about local Z.</param>
    public static ShellLocalFrame Create(IReadOnlyList<StructuralNode> nodes, Angle? materialAngle = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        int n = nodes.Count;
        if (n is not (3 or 4))
        {
            throw new ArgumentException("ShellLocalFrame requires 3 or 4 corner nodes.", nameof(nodes));
        }

        double cx = 0.0, cy = 0.0, cz = 0.0;
        for (int i = 0; i < n; i++)
        {
            cx += nodes[i].X.Meters;
            cy += nodes[i].Y.Meters;
            cz += nodes[i].Z.Meters;
        }

        cx /= n;
        cy /= n;
        cz /= n;

        double e3x, e3y, e3z;
        double refX, refY, refZ;

        if (n == 3)
        {
            double u1x = nodes[1].X.Meters - nodes[0].X.Meters;
            double u1y = nodes[1].Y.Meters - nodes[0].Y.Meters;
            double u1z = nodes[1].Z.Meters - nodes[0].Z.Meters;

            double u2x = nodes[2].X.Meters - nodes[0].X.Meters;
            double u2y = nodes[2].Y.Meters - nodes[0].Y.Meters;
            double u2z = nodes[2].Z.Meters - nodes[0].Z.Meters;

            e3x = (u1y * u2z) - (u1z * u2y);
            e3y = (u1z * u2x) - (u1x * u2z);
            e3z = (u1x * u2y) - (u1y * u2x);

            refX = u1x;
            refY = u1y;
            refZ = u1z;
        }
        else
        {
            // Mean normal from diagonals d13 x d24
            double d13x = nodes[2].X.Meters - nodes[0].X.Meters;
            double d13y = nodes[2].Y.Meters - nodes[0].Y.Meters;
            double d13z = nodes[2].Z.Meters - nodes[0].Z.Meters;

            double d24x = nodes[3].X.Meters - nodes[1].X.Meters;
            double d24y = nodes[3].Y.Meters - nodes[1].Y.Meters;
            double d24z = nodes[3].Z.Meters - nodes[1].Z.Meters;

            e3x = (d13y * d24z) - (d13z * d24y);
            e3y = (d13z * d24x) - (d13x * d24z);
            e3z = (d13x * d24y) - (d13y * d24x);

            // Symmetric mid-side axis from edge 4-1 midpoint to edge 2-3 midpoint
            refX = 0.5 * ((nodes[1].X.Meters + nodes[2].X.Meters) - (nodes[0].X.Meters + nodes[3].X.Meters));
            refY = 0.5 * ((nodes[1].Y.Meters + nodes[2].Y.Meters) - (nodes[0].Y.Meters + nodes[3].Y.Meters));
            refZ = 0.5 * ((nodes[1].Z.Meters + nodes[2].Z.Meters) - (nodes[0].Z.Meters + nodes[3].Z.Meters));
        }

        double e3Len = Math.Sqrt((e3x * e3x) + (e3y * e3y) + (e3z * e3z));
        if (e3Len <= 1e-14)
        {
            throw new ArgumentException("Shell element nodes are collinear or degenerate (zero area).");
        }

        e3x /= e3Len;
        e3y /= e3Len;
        e3z /= e3Len;

        // Project ref vector onto plane orthogonal to e3
        double dot = (refX * e3x) + (refY * e3y) + (refZ * e3z);
        double e1x = refX - (dot * e3x);
        double e1y = refY - (dot * e3y);
        double e1z = refZ - (dot * e3z);
        double e1Len = Math.Sqrt((e1x * e1x) + (e1y * e1y) + (e1z * e1z));
        if (e1Len <= 1e-14)
        {
            // Fallback to edge 1-2
            refX = nodes[1].X.Meters - nodes[0].X.Meters;
            refY = nodes[1].Y.Meters - nodes[0].Y.Meters;
            refZ = nodes[1].Z.Meters - nodes[0].Z.Meters;
            dot = (refX * e3x) + (refY * e3y) + (refZ * e3z);
            e1x = refX - (dot * e3x);
            e1y = refY - (dot * e3y);
            e1z = refZ - (dot * e3z);
            e1Len = Math.Sqrt((e1x * e1x) + (e1y * e1y) + (e1z * e1z));
        }

        e1x /= e1Len;
        e1y /= e1Len;
        e1z /= e1Len;

        // e2 = e3 x e1
        double e2x = (e3y * e1z) - (e3z * e1y);
        double e2y = (e3z * e1x) - (e3x * e1z);
        double e2z = (e3x * e1y) - (e3y * e1x);

        // Apply optional in-plane material angle rotation about e3
        double theta = materialAngle?.Radians ?? 0.0;
        if (Math.Abs(theta) > 1e-15)
        {
            double c = Math.Cos(theta);
            double s = Math.Sin(theta);
            double ne1x = (c * e1x) + (s * e2x);
            double ne1y = (c * e1y) + (s * e2y);
            double ne1z = (c * e1z) + (s * e2z);
            double ne2x = (-s * e1x) + (c * e2x);
            double ne2y = (-s * e1y) + (c * e2y);
            double ne2z = (-s * e1z) + (c * e2z);
            e1x = ne1x; e1y = ne1y; e1z = ne1z;
            e2x = ne2x; e2y = ne2y; e2z = ne2z;
        }

        var localX = new double[n];
        var localY = new double[n];
        double maxWarp = 0.0;

        for (int i = 0; i < n; i++)
        {
            double dx = nodes[i].X.Meters - cx;
            double dy = nodes[i].Y.Meters - cy;
            double dz = nodes[i].Z.Meters - cz;

            localX[i] = (e1x * dx) + (e1y * dy) + (e1z * dz);
            localY[i] = (e2x * dx) + (e2y * dy) + (e2z * dz);
            double lz = Math.Abs((e3x * dx) + (e3y * dy) + (e3z * dz));
            if (lz > maxWarp)
            {
                maxWarp = lz;
            }
        }

        // Compute planar polygon area via shoelace formula
        double twiceArea = 0.0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            twiceArea += (localX[i] * localY[j]) - (localX[j] * localY[i]);
        }

        double area = 0.5 * twiceArea;
        if (area <= 1e-14)
        {
            throw new ArgumentException("Shell element projected area must be strictly positive (check node ordering).");
        }

        return new ShellLocalFrame(
            n,
            (e1x, e1y, e1z),
            (e2x, e2y, e2z),
            (e3x, e3y, e3z),
            (cx, cy, cz),
            localX,
            localY,
            area,
            maxWarp);
    }

    /// <summary>
    /// Transforms a 3D vector from global coordinates to element local coordinates (<c>v_local = R * v_global</c>).
    /// </summary>
    public (double X, double Y, double Z) GlobalToLocalVector(double gx, double gy, double gz) =>
        (
            (_r00 * gx) + (_r01 * gy) + (_r02 * gz),
            (_r10 * gx) + (_r11 * gy) + (_r12 * gz),
            (_r20 * gx) + (_r21 * gy) + (_r22 * gz)
        );

    /// <summary>
    /// Transforms a 3D vector from element local coordinates to global coordinates (<c>v_global = R^T * v_local</c>).
    /// </summary>
    public (double X, double Y, double Z) LocalToGlobalVector(double lx, double ly, double lz) =>
        (
            (_r00 * lx) + (_r10 * ly) + (_r20 * lz),
            (_r01 * lx) + (_r11 * ly) + (_r21 * lz),
            (_r02 * lx) + (_r12 * ly) + (_r22 * lz)
        );

    /// <summary>
    /// Transforms a nodal DOF vector from global to local coordinates (<c>d_local = T * d_global</c>)
    /// for all <c>6 * NodeCount</c> DOFs.
    /// </summary>
    public void GlobalToLocalDofs(ReadOnlySpan<double> globalDofs, Span<double> localDofs)
    {
        int dofCount = NodeCount * 6;
        if (globalDofs.Length < dofCount || localDofs.Length < dofCount)
        {
            throw new ArgumentException($"Expected vectors of length at least {dofCount}.");
        }

        for (int blk = 0; blk < NodeCount * 2; blk++)
        {
            int b = blk * 3;
            double g0 = globalDofs[b];
            double g1 = globalDofs[b + 1];
            double g2 = globalDofs[b + 2];

            localDofs[b] = (_r00 * g0) + (_r01 * g1) + (_r02 * g2);
            localDofs[b + 1] = (_r10 * g0) + (_r11 * g1) + (_r12 * g2);
            localDofs[b + 2] = (_r20 * g0) + (_r21 * g1) + (_r22 * g2);
        }
    }

    /// <summary>
    /// Transforms a nodal force/load vector from local to global coordinates (<c>f_global = T^T * f_local</c>)
    /// for all <c>6 * NodeCount</c> DOFs.
    /// </summary>
    public void LocalToGlobalDofs(ReadOnlySpan<double> localDofs, Span<double> globalDofs)
    {
        int dofCount = NodeCount * 6;
        if (localDofs.Length < dofCount || globalDofs.Length < dofCount)
        {
            throw new ArgumentException($"Expected vectors of length at least {dofCount}.");
        }

        for (int blk = 0; blk < NodeCount * 2; blk++)
        {
            int b = blk * 3;
            double l0 = localDofs[b];
            double l1 = localDofs[b + 1];
            double l2 = localDofs[b + 2];

            globalDofs[b] = (_r00 * l0) + (_r10 * l1) + (_r20 * l2);
            globalDofs[b + 1] = (_r01 * l0) + (_r11 * l1) + (_r21 * l2);
            globalDofs[b + 2] = (_r02 * l0) + (_r12 * l1) + (_r22 * l2);
        }
    }

    /// <summary>
    /// Transforms a local element stiffness matrix to global 3D coordinates (<c>K_global = T^T * K_local * T</c>)
    /// using 3x3 block-diagonal similarity products <c>R^T * K_ab * R</c>.
    /// </summary>
    public void TransformStiffnessToGlobal(ReadOnlySpan<double> kLocal, Span<double> kGlobal)
    {
        int n = NodeCount * 6;
        int n2 = n * n;
        if (kLocal.Length < n2 || kGlobal.Length < n2)
        {
            throw new ArgumentException($"Expected stiffness matrices of length at least {n2}.");
        }

        int blocks = NodeCount * 2;
        Span<double> temp = stackalloc double[9];

        for (int bi = 0; bi < blocks; bi++)
        {
            int rowBase = bi * 3;
            for (int bj = 0; bj < blocks; bj++)
            {
                int colBase = bj * 3;

                // temp = K_ab * R  (3x3)
                for (int r = 0; r < 3; r++)
                {
                    int kRow = (rowBase + r) * n + colBase;
                    double k0 = kLocal[kRow];
                    double k1 = kLocal[kRow + 1];
                    double k2 = kLocal[kRow + 2];

                    temp[(r * 3) + 0] = (k0 * _r00) + (k1 * _r10) + (k2 * _r20);
                    temp[(r * 3) + 1] = (k0 * _r01) + (k1 * _r11) + (k2 * _r21);
                    temp[(r * 3) + 2] = (k0 * _r02) + (k1 * _r12) + (k2 * _r22);
                }

                // K_global_ab = R^T * temp
                for (int c = 0; c < 3; c++)
                {
                    double t0 = temp[0 + c];
                    double t1 = temp[3 + c];
                    double t2 = temp[6 + c];

                    kGlobal[((rowBase + 0) * n) + colBase + c] = (_r00 * t0) + (_r10 * t1) + (_r20 * t2);
                    kGlobal[((rowBase + 1) * n) + colBase + c] = (_r01 * t0) + (_r11 * t1) + (_r21 * t2);
                    kGlobal[((rowBase + 2) * n) + colBase + c] = (_r02 * t0) + (_r12 * t1) + (_r22 * t2);
                }
            }
        }
    }
}
