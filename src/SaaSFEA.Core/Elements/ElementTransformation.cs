using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Represents an orthonormal 3D local coordinate system <c>(x, y, z)</c> for a 1D structural member
/// and provides exact local-to-global transformation operations for vectors and <c>12x12</c> stiffness matrices.
/// </summary>
/// <remarks>
/// <para>
/// Global Y is the default vertical (up) axis. For a non-vertical member without an orientation K-node,
/// local <c>x</c> runs from start node I to end node J, local <c>z</c> is horizontal (<c>x × GlobalY</c>),
/// and local <c>y = z × x</c> lies in the vertical plane pointing upward.
/// </para>
/// <para>
/// For a vertical column parallel to Global Y (<c>|e_x · GlobalY| &gt;= 1 - 1e-8</c>), default local <c>z</c>
/// aligns with <c>+GlobalZ</c> and local <c>y = z × x</c> (so <c>e_y = -GlobalX</c> when pointing upward along
/// <c>+GlobalY</c>, and <c>e_y = +GlobalX</c> when pointing downward along <c>-GlobalY</c>).
/// </para>
/// <para>
/// When an optional orientation K-node is supplied, the local <c>x-y</c> plane contains nodes I, J, and K
/// with <c>e_y</c> directed toward K. Any non-zero <see cref="FrameMember.RollAngle"/> (<c>β</c>) then rotates
/// <c>(e_y, e_z)</c> right-handedly about the local <c>+x</c> axis.
/// </para>
/// </remarks>
public readonly struct ElementTransformation
{
    private const double VerticalParallelThreshold = 1.0 - 1e-8;
    private const double CollinearSineTolerance = 1e-8;

    /// <summary>Gets the total node-to-node member length in meters.</summary>
    public double LengthMeters { get; }

    /// <summary>Gets the global X component of the unit local X axis (<c>R_00</c>).</summary>
    public double ExX { get; }

    /// <summary>Gets the global Y component of the unit local X axis (<c>R_01</c>).</summary>
    public double ExY { get; }

    /// <summary>Gets the global Z component of the unit local X axis (<c>R_02</c>).</summary>
    public double ExZ { get; }

    /// <summary>Gets the global X component of the unit local Y axis (<c>R_10</c>).</summary>
    public double EyX { get; }

    /// <summary>Gets the global Y component of the unit local Y axis (<c>R_11</c>).</summary>
    public double EyY { get; }

    /// <summary>Gets the global Z component of the unit local Y axis (<c>R_12</c>).</summary>
    public double EyZ { get; }

    /// <summary>Gets the global X component of the unit local Z axis (<c>R_20</c>).</summary>
    public double EzX { get; }

    /// <summary>Gets the global Y component of the unit local Z axis (<c>R_21</c>).</summary>
    public double EzY { get; }

    /// <summary>Gets the global Z component of the unit local Z axis (<c>R_22</c>).</summary>
    public double EzZ { get; }

    private ElementTransformation(
        double lengthMeters,
        double exX, double exY, double exZ,
        double eyX, double eyY, double eyZ,
        double ezX, double ezY, double ezZ)
    {
        LengthMeters = lengthMeters;
        ExX = exX;
        ExY = exY;
        ExZ = exZ;
        EyX = eyX;
        EyY = eyY;
        EyZ = eyZ;
        EzX = ezX;
        EzY = ezY;
        EzZ = ezZ;
    }

    /// <summary>
    /// Computes the exact 3D local-to-global transformation for a member connecting
    /// <paramref name="startNode"/> and <paramref name="endNode"/>.
    /// </summary>
    /// <param name="startNode">Start (I) node.</param>
    /// <param name="endNode">End (J) node.</param>
    /// <param name="rollAngle">Optional roll angle <c>β</c> about the local <c>+x</c> axis.</param>
    /// <param name="orientationNode">Optional K-node defining the base local <c>x-y</c> plane.</param>
    /// <returns>An orthonormal right-handed <see cref="ElementTransformation"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="startNode"/> or <paramref name="endNode"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the member has zero length or the K-node is collinear with I-J.</exception>
    public static ElementTransformation Create(
        StructuralNode startNode,
        StructuralNode endNode,
        Angle rollAngle = default,
        StructuralNode? orientationNode = null)
    {
        ArgumentNullException.ThrowIfNull(startNode);
        ArgumentNullException.ThrowIfNull(endNode);

        double dx = endNode.X.Meters - startNode.X.Meters;
        double dy = endNode.Y.Meters - startNode.Y.Meters;
        double dz = endNode.Z.Meters - startNode.Z.Meters;
        double length = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));

        if (length <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentException(
                $"Member between nodes '{startNode.Id}' and '{endNode.Id}' has zero or near-zero length ({length:E3} m).");
        }

        double exX = dx / length;
        double exY = dy / length;
        double exZ = dz / length;

        double ez0X, ez0Y, ez0Z;

        if (orientationNode is not null)
        {
            double px = orientationNode.X.Meters - startNode.X.Meters;
            double py = orientationNode.Y.Meters - startNode.Y.Meters;
            double pz = orientationNode.Z.Meters - startNode.Z.Meters;
            double pLen = Math.Sqrt((px * px) + (py * py) + (pz * pz));
            if (pLen <= GeometryGuard.DefaultLengthToleranceMeters)
            {
                throw new ArgumentException(
                    $"Orientation K-node '{orientationNode.Id}' coincides with start node '{startNode.Id}'.",
                    nameof(orientationNode));
            }

            // z0 = normalize(ex x p)
            double cx = (exY * pz) - (exZ * py);
            double cy = (exZ * px) - (exX * pz);
            double cz = (exX * py) - (exY * px);
            double cLen = Math.Sqrt((cx * cx) + (cy * cy) + (cz * cz));

            if (cLen / pLen <= CollinearSineTolerance)
            {
                throw new ArgumentException(
                    $"Orientation K-node '{orientationNode.Id}' is collinear with member axis '{startNode.Id}'-'{endNode.Id}'.",
                    nameof(orientationNode));
            }

            ez0X = cx / cLen;
            ez0Y = cy / cLen;
            ez0Z = cz / cLen;
        }
        else if (Math.Abs(exY) >= VerticalParallelThreshold)
        {
            // Vertical column parallel to Global Y: default local Z = +Global Z.
            ez0X = 0.0;
            ez0Y = 0.0;
            ez0Z = 1.0;
        }
        else
        {
            // Non-vertical member: z0 = normalize(ex x GlobalY) = normalize(-exZ, 0, exX)
            double cx = -exZ;
            double cz = exX;
            double cLen = Math.Sqrt((cx * cx) + (cz * cz));
            ez0X = cx / cLen;
            ez0Y = 0.0;
            ez0Z = cz / cLen;
        }

        // y0 = z0 x ex (guaranteed unit length and right-handed)
        double ey0X = (ez0Y * exZ) - (ez0Z * exY);
        double ey0Y = (ez0Z * exX) - (ez0X * exZ);
        double ey0Z = (ez0X * exY) - (ez0Y * exX);

        double beta = rollAngle.Radians;
        double eyX, eyY, eyZ, ezX, ezY, ezZ;
        if (beta == 0.0)
        {
            eyX = ey0X;
            eyY = ey0Y;
            eyZ = ey0Z;
            ezX = ez0X;
            ezY = ez0Y;
            ezZ = ez0Z;
        }
        else
        {
            double c = Math.Cos(beta);
            double s = Math.Sin(beta);
            eyX = (c * ey0X) + (s * ez0X);
            eyY = (c * ey0Y) + (s * ez0Y);
            eyZ = (c * ey0Z) + (s * ez0Z);

            ezX = (-s * ey0X) + (c * ez0X);
            ezY = (-s * ey0Y) + (c * ez0Y);
            ezZ = (-s * ey0Z) + (c * ez0Z);
        }

        return new ElementTransformation(length, exX, exY, exZ, eyX, eyY, eyZ, ezX, ezY, ezZ);
    }

    /// <summary>
    /// Writes the <c>3x3</c> direction cosine matrix <c>R</c> (row-major, mapping global to local) into <paramref name="r3x3"/>.
    /// </summary>
    /// <param name="r3x3">Destination span of length at least 9.</param>
    public void WriteRotationMatrix3x3(Span<double> r3x3)
    {
        if (r3x3.Length < 9)
        {
            throw new ArgumentException("Destination span must have length at least 9.", nameof(r3x3));
        }

        r3x3[0] = ExX;
        r3x3[1] = ExY;
        r3x3[2] = ExZ;
        r3x3[3] = EyX;
        r3x3[4] = EyY;
        r3x3[5] = EyZ;
        r3x3[6] = EzX;
        r3x3[7] = EzY;
        r3x3[8] = EzZ;
    }

    /// <summary>
    /// Writes the <c>12x12</c> block-diagonal transformation matrix <c>T = diag(R, R, R, R)</c> (row-major)
    /// into <paramref name="t12x12"/>.
    /// </summary>
    /// <param name="t12x12">Destination span of length at least 144.</param>
    public void WriteTransformationMatrix12x12(Span<double> t12x12)
    {
        if (t12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(t12x12));
        }

        t12x12[..144].Clear();
        Span<double> r = stackalloc double[9];
        WriteRotationMatrix3x3(r);

        for (int block = 0; block < 4; block++)
        {
            int offset = block * 3;
            for (int i = 0; i < 3; i++)
            {
                int row = (offset + i) * 12 + offset;
                t12x12[row] = r[i * 3];
                t12x12[row + 1] = r[(i * 3) + 1];
                t12x12[row + 2] = r[(i * 3) + 2];
            }
        }
    }

    /// <summary>
    /// Transforms a 3D vector from global coordinates to local coordinates (<c>v_local = R * v_global</c>).
    /// </summary>
    public (double LocalX, double LocalY, double LocalZ) GlobalToLocalVector(double gx, double gy, double gz) =>
        (
            (ExX * gx) + (ExY * gy) + (ExZ * gz),
            (EyX * gx) + (EyY * gy) + (EyZ * gz),
            (EzX * gx) + (EzY * gy) + (EzZ * gz)
        );

    /// <summary>
    /// Transforms a 3D vector from local coordinates to global coordinates (<c>v_global = R^T * v_local</c>).
    /// </summary>
    public (double GlobalX, double GlobalY, double GlobalZ) LocalToGlobalVector(double lx, double ly, double lz) =>
        (
            (ExX * lx) + (EyX * ly) + (EzX * lz),
            (ExY * lx) + (EyY * ly) + (EzY * lz),
            (ExZ * lx) + (EyZ * ly) + (EzZ * lz)
        );

    /// <summary>
    /// Transforms a 12-component element vector from global coordinates to local coordinates (<c>v_loc = T * v_glob</c>).
    /// </summary>
    public void GlobalToLocalVector12(ReadOnlySpan<double> globalVec12, Span<double> localVec12)
    {
        if (globalVec12.Length < 12 || localVec12.Length < 12)
        {
            throw new ArgumentException("Vector spans must have length at least 12.");
        }

        for (int block = 0; block < 4; block++)
        {
            int o = block * 3;
            double gx = globalVec12[o];
            double gy = globalVec12[o + 1];
            double gz = globalVec12[o + 2];
            localVec12[o] = (ExX * gx) + (ExY * gy) + (ExZ * gz);
            localVec12[o + 1] = (EyX * gx) + (EyY * gy) + (EyZ * gz);
            localVec12[o + 2] = (EzX * gx) + (EzY * gy) + (EzZ * gz);
        }
    }

    /// <summary>
    /// Transforms a 12-component element vector from local coordinates to global coordinates (<c>v_glob = T^T * v_loc</c>).
    /// </summary>
    public void LocalToGlobalVector12(ReadOnlySpan<double> localVec12, Span<double> globalVec12)
    {
        if (localVec12.Length < 12 || globalVec12.Length < 12)
        {
            throw new ArgumentException("Vector spans must have length at least 12.");
        }

        for (int block = 0; block < 4; block++)
        {
            int o = block * 3;
            double lx = localVec12[o];
            double ly = localVec12[o + 1];
            double lz = localVec12[o + 2];
            globalVec12[o] = (ExX * lx) + (EyX * ly) + (EzX * lz);
            globalVec12[o + 1] = (ExY * lx) + (EyY * ly) + (EzY * lz);
            globalVec12[o + 2] = (ExZ * lx) + (EyZ * ly) + (EzZ * lz);
        }
    }

    /// <summary>
    /// Transforms a <c>12x12</c> local stiffness matrix to global coordinates via <c>K_global = T^T * K_local * T</c>
    /// using <c>3x3</c> block multiplication with zero heap allocations.
    /// </summary>
    /// <param name="kLocal12x12">Row-major <c>12x12</c> local stiffness matrix (length 144).</param>
    /// <param name="kGlobal12x12">Destination row-major <c>12x12</c> global stiffness matrix (length 144).</param>
    public void TransformStiffnessToGlobal12x12(ReadOnlySpan<double> kLocal12x12, Span<double> kGlobal12x12)
    {
        if (kLocal12x12.Length < 144 || kGlobal12x12.Length < 144)
        {
            throw new ArgumentException("Stiffness matrix spans must have length at least 144.");
        }

        Span<double> r = stackalloc double[9];
        WriteRotationMatrix3x3(r);

        // Compute block-by-block: for each 3x3 block (bi, bj), K_g[bi, bj] = R^T * K_l[bi, bj] * R.
        Span<double> temp = stackalloc double[9];

        for (int bi = 0; bi < 4; bi++)
        {
            int rowBase = bi * 3;
            for (int bj = 0; bj < 4; bj++)
            {
                int colBase = bj * 3;

                // temp = K_l[bi, bj] * R
                for (int i = 0; i < 3; i++)
                {
                    int kRow = (rowBase + i) * 12 + colBase;
                    double k0 = kLocal12x12[kRow];
                    double k1 = kLocal12x12[kRow + 1];
                    double k2 = kLocal12x12[kRow + 2];

                    temp[i * 3] = (k0 * r[0]) + (k1 * r[3]) + (k2 * r[6]);
                    temp[(i * 3) + 1] = (k0 * r[1]) + (k1 * r[4]) + (k2 * r[7]);
                    temp[(i * 3) + 2] = (k0 * r[2]) + (k1 * r[5]) + (k2 * r[8]);
                }

                // K_g[bi, bj] = R^T * temp
                for (int i = 0; i < 3; i++)
                {
                    double r0i = r[i];
                    double r1i = r[3 + i];
                    double r2i = r[6 + i];
                    int gRow = (rowBase + i) * 12 + colBase;

                    kGlobal12x12[gRow] = (r0i * temp[0]) + (r1i * temp[3]) + (r2i * temp[6]);
                    kGlobal12x12[gRow + 1] = (r0i * temp[1]) + (r1i * temp[4]) + (r2i * temp[7]);
                    kGlobal12x12[gRow + 2] = (r0i * temp[2]) + (r1i * temp[5]) + (r2i * temp[8]);
                }
            }
        }
    }
}
