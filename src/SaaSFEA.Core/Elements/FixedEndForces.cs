using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Represents a concentrated point force/moment resolved into member local coordinates at position <see cref="PositionMeters"/>
/// measured from start node I along the total node-to-node member axis.
/// </summary>
/// <param name="PositionMeters">Distance from start node I in meters (<c>[0, L]</c>).</param>
/// <param name="Px">Local X axial force component in Newtons.</param>
/// <param name="Py">Local Y transverse force component in Newtons.</param>
/// <param name="Pz">Local Z transverse force component in Newtons.</param>
/// <param name="Mx">Local X torsional moment component in N·m.</param>
/// <param name="My">Local Y bending moment component in N·m.</param>
/// <param name="Mz">Local Z bending moment component in N·m.</param>
public readonly record struct LocalPointLoad(
    double PositionMeters,
    double Px,
    double Py,
    double Pz,
    double Mx,
    double My,
    double Mz);

/// <summary>
/// Represents a uniform or linear (trapezoidal) distributed line load segment resolved into member local coordinates
/// over <c>[StartPositionMeters, EndPositionMeters]</c> measured from start node I.
/// </summary>
/// <param name="StartPositionMeters">Start distance from node I in meters.</param>
/// <param name="EndPositionMeters">End distance from node I in meters (&gt; StartPositionMeters).</param>
/// <param name="QxStart">Local X distributed intensity at start in N/m.</param>
/// <param name="QxEnd">Local X distributed intensity at end in N/m.</param>
/// <param name="QyStart">Local Y distributed intensity at start in N/m.</param>
/// <param name="QyEnd">Local Y distributed intensity at end in N/m.</param>
/// <param name="QzStart">Local Z distributed intensity at start in N/m.</param>
/// <param name="QzEnd">Local Z distributed intensity at end in N/m.</param>
public readonly record struct LocalDistributedLoad(
    double StartPositionMeters,
    double EndPositionMeters,
    double QxStart,
    double QxEnd,
    double QyStart,
    double QyEnd,
    double QzStart,
    double QzEnd);

/// <summary>
/// Represents aggregated local member loads (point, distributed, self-weight, and thermal) for a single load case.
/// </summary>
public sealed class ResolvedMemberLoads
{
    /// <summary>Gets all resolved point loads along the member.</summary>
    public IReadOnlyList<LocalPointLoad> PointLoads { get; }

    /// <summary>Gets all resolved distributed load segments (including self-weight) along the member.</summary>
    public IReadOnlyList<LocalDistributedLoad> DistributedLoads { get; }

    /// <summary>Gets the total uniform axial temperature change <c>ΔT</c> in Kelvin.</summary>
    public double UniformDeltaTKelvin { get; }

    /// <summary>Gets the total thermal gradient along local Y (<c>dT/dy</c>) in K/m.</summary>
    public double GradientYKelvinPerMeter { get; }

    /// <summary>Gets the total thermal gradient along local Z (<c>dT/dz</c>) in K/m.</summary>
    public double GradientZKelvinPerMeter { get; }

    /// <summary>
    /// Initializes a new <see cref="ResolvedMemberLoads"/> instance.
    /// </summary>
    public ResolvedMemberLoads(
        IReadOnlyList<LocalPointLoad> pointLoads,
        IReadOnlyList<LocalDistributedLoad> distributedLoads,
        double uniformDeltaTKelvin = 0.0,
        double gradientYKelvinPerMeter = 0.0,
        double gradientZKelvinPerMeter = 0.0)
    {
        PointLoads = pointLoads ?? throw new ArgumentNullException(nameof(pointLoads));
        DistributedLoads = distributedLoads ?? throw new ArgumentNullException(nameof(distributedLoads));
        UniformDeltaTKelvin = uniformDeltaTKelvin;
        GradientYKelvinPerMeter = gradientYKelvinPerMeter;
        GradientZKelvinPerMeter = gradientZKelvinPerMeter;
    }

    /// <summary>Gets an empty load set.</summary>
    public static ResolvedMemberLoads Empty { get; } = new([], []);
}

/// <summary>
/// Computes exact consistent fixed-end force vectors (<c>f_0 = -F_eq</c>) for 2D/3D frame and truss elements
/// under point forces/moments, uniform and trapezoidal partial/full distributed loads, projected gravity/wind loads,
/// member self-weight, and uniform/gradient thermal loads, accounting for Timoshenko shear deformation and rigid offsets.
/// </summary>
public static class FixedEndForces
{
    // 3-point Gauss-Legendre quadrature on [-1, 1]: exact for polynomials up to degree 5
    // (trapezoidal linear load * cubic Timoshenko shape function = degree 4).
    private static readonly double[] GaussPoints = [-0.7745966692414834, 0.0, 0.7745966692414834];
    private static readonly double[] GaussWeights = [0.5555555555555556, 0.8888888888888888, 0.5555555555555556];

    /// <summary>
    /// Resolves all model loads for a member and load case (point, distributed, thermal, and self-weight)
    /// into the member's local coordinate system.
    /// </summary>
    public static ResolvedMemberLoads ResolveLoads(
        FrameMember member,
        Material material,
        CrossSection section,
        ElementTransformation transform,
        LoadCase loadCase,
        double gravityMetersPerSecondSquared,
        IEnumerable<MemberPointLoad> pointLoads,
        IEnumerable<MemberDistributedLoad> distributedLoads,
        IEnumerable<MemberThermalLoad> thermalLoads)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(loadCase);

        double totalLength = transform.LengthMeters;
        var localPoints = new List<LocalPointLoad>();
        var localDists = new List<LocalDistributedLoad>();

        foreach (MemberPointLoad pl in pointLoads)
        {
            double x = pl.RelativePosition * totalLength;
            (double px, double py, double pz) = ResolveDirectionVector(pl.Direction, pl.ForceMagnitude.Newtons, transform);
            (double mx, double my, double mz) = ResolveDirectionVector(pl.Direction, pl.MomentMagnitude.NewtonMeters, transform);
            localPoints.Add(new LocalPointLoad(x, px, py, pz, mx, my, mz));
        }

        foreach (MemberDistributedLoad dl in distributedLoads)
        {
            double x1 = dl.StartRelativePosition * totalLength;
            double x2 = dl.EndRelativePosition * totalLength;
            double projFactor = dl.IsProjected ? ComputeProjectionFactor(dl.Direction, transform) : 1.0;

            (double qx1, double qy1, double qz1) = ResolveDirectionVector(dl.Direction, dl.StartIntensity.NewtonsPerMeter * projFactor, transform);
            (double qx2, double qy2, double qz2) = ResolveDirectionVector(dl.Direction, dl.EndIntensity.NewtonsPerMeter * projFactor, transform);

            localDists.Add(new LocalDistributedLoad(x1, x2, qx1, qx2, qy1, qy2, qz1, qz2));
        }

        if (loadCase.SelfWeightFactor != 0.0 && material.DensityKgPerCubicMeter > 0.0 && gravityMetersPerSecondSquared > 0.0)
        {
            double wGlobalY = -loadCase.SelfWeightFactor * material.DensityKgPerCubicMeter * section.Area.SquareMeters * gravityMetersPerSecondSquared;
            (double qx, double qy, double qz) = transform.GlobalToLocalVector(0.0, wGlobalY, 0.0);
            localDists.Add(new LocalDistributedLoad(0.0, totalLength, qx, qx, qy, qy, qz, qz));
        }

        double deltaT = 0.0;
        double gradY = 0.0;
        double gradZ = 0.0;
        foreach (MemberThermalLoad tl in thermalLoads)
        {
            deltaT += tl.UniformTemperatureChangeKelvin;
            gradY += tl.GradientYKelvinPerMeter;
            gradZ += tl.GradientZKelvinPerMeter;
        }

        return new ResolvedMemberLoads(localPoints, localDists, deltaT, gradY, gradZ);
    }

    /// <summary>
    /// Computes the uncondensed clear-span fixed-end force vector <paramref name="f0Clear12"/> (forces exerted
    /// by the clear-span end faces I' and J' on the flexible element) and any direct rigid-zone nodal fixed-end
    /// forces <paramref name="f0RigidNodal12"/> for loads falling within the start/end rigid offsets.
    /// </summary>
    /// <remarks>
    /// Consistent sign convention: <c>f_end = K_local * d_local + f_0</c>, so the equivalent nodal load vector
    /// assembled onto the global right-hand side is <c>F_eq = -f_0</c>.
    /// </remarks>
    public static void ComputeClearSpanFixedEndForces(
        ResolvedMemberLoads loads,
        FrameMemberType memberType,
        double totalLengthMeters,
        double startOffsetMeters,
        double endOffsetMeters,
        double elasticModulusPa,
        double areaM2,
        double inertiaYM4,
        double inertiaZM4,
        double thermalExpansionAlpha,
        double phiY,
        double phiZ,
        Span<double> f0Clear12,
        Span<double> f0RigidNodal12)
    {
        ArgumentNullException.ThrowIfNull(loads);
        if (f0Clear12.Length < 12 || f0RigidNodal12.Length < 12)
        {
            throw new ArgumentException("Fixed-end force spans must have length at least 12.");
        }

        f0Clear12[..12].Clear();
        f0RigidNodal12[..12].Clear();

        double a = startOffsetMeters;
        double b = endOffsetMeters;
        double clearEnd = totalLengthMeters - b;
        double clearLen = clearEnd - a;
        bool isTruss = memberType == FrameMemberType.Truss;

        // 1. Point loads
        foreach (LocalPointLoad pl in loads.PointLoads)
        {
            if (pl.PositionMeters < a)
            {
                // Inside start rigid zone: transfers directly to node I (fixed-end reaction = -load).
                AccumulateRigidStartPointLoad(pl.PositionMeters, pl.Px, pl.Py, pl.Pz, pl.Mx, pl.My, pl.Mz, f0RigidNodal12);
            }
            else if (pl.PositionMeters > clearEnd)
            {
                // Inside end rigid zone: transfers directly to node J.
                double distFromJ = totalLengthMeters - pl.PositionMeters;
                AccumulateRigidEndPointLoad(distFromJ, pl.Px, pl.Py, pl.Pz, pl.Mx, pl.My, pl.Mz, f0RigidNodal12);
            }
            else
            {
                double xc = pl.PositionMeters - a;
                AccumulateClearPointLoad(xc, clearLen, isTruss, phiY, phiZ, pl.Px, pl.Py, pl.Pz, pl.Mx, pl.My, pl.Mz, f0Clear12);
            }
        }

        // 2. Distributed loads (uniform / trapezoidal / partial-span / self-weight)
        foreach (LocalDistributedLoad dl in loads.DistributedLoads)
        {
            double x1 = dl.StartPositionMeters;
            double x2 = dl.EndPositionMeters;
            if (x2 <= x1)
            {
                continue;
            }

            // Start rigid-zone clip: [x1, min(x2, a)]
            if (x1 < a)
            {
                double segEnd = Math.Min(x2, a);
                IntegrateRigidStartDistributed(dl, x1, segEnd, f0RigidNodal12);
            }

            // Clear-span clip: [max(x1, a), min(x2, clearEnd)]
            double cStart = Math.Max(x1, a);
            double cEnd = Math.Min(x2, clearEnd);
            if (cEnd > cStart)
            {
                IntegrateClearDistributed(dl, cStart, cEnd, a, clearLen, isTruss, phiY, phiZ, f0Clear12);
            }

            // End rigid-zone clip: [max(x1, clearEnd), x2]
            if (x2 > clearEnd)
            {
                double segStart = Math.Max(x1, clearEnd);
                IntegrateRigidEndDistributed(dl, segStart, x2, totalLengthMeters, f0RigidNodal12);
            }
        }

        // 3. Thermal loads (uniform axial expansion + Y/Z thermal bending gradients)
        if (loads.UniformDeltaTKelvin != 0.0 && thermalExpansionAlpha != 0.0)
        {
            double axialForce = elasticModulusPa * areaM2 * thermalExpansionAlpha * loads.UniformDeltaTKelvin;
            // Fixed ends push inward against expansion: +x at I, -x at J.
            f0Clear12[0] += axialForce;
            f0Clear12[6] -= axialForce;
        }

        if (!isTruss && thermalExpansionAlpha != 0.0)
        {
            if (loads.GradientYKelvinPerMeter != 0.0)
            {
                double mz = elasticModulusPa * inertiaZM4 * thermalExpansionAlpha * loads.GradientYKelvinPerMeter;
                f0Clear12[5] -= mz;
                f0Clear12[11] += mz;
            }

            if (loads.GradientZKelvinPerMeter != 0.0)
            {
                double my = elasticModulusPa * inertiaYM4 * thermalExpansionAlpha * loads.GradientZKelvinPerMeter;
                f0Clear12[4] += my;
                f0Clear12[10] -= my;
            }
        }
    }

    private static void AccumulateClearPointLoad(
        double xc,
        double clearLen,
        bool isTruss,
        double phiY,
        double phiZ,
        double px,
        double py,
        double pz,
        double mx,
        double my,
        double mz,
        Span<double> f0)
    {
        double xi = Math.Clamp(xc / clearLen, 0.0, 1.0);
        double oneMinusXi = 1.0 - xi;

        // Axial (f_0 = -F_eq)
        f0[0] -= px * oneMinusXi;
        f0[6] -= px * xi;

        if (isTruss)
        {
            // Truss carries no bending/torsion: lump transverse loads simply-supported to ends.
            f0[1] -= py * oneMinusXi;
            f0[7] -= py * xi;
            f0[2] -= pz * oneMinusXi;
            f0[8] -= pz * xi;
            return;
        }

        // Torsion
        f0[3] -= mx * oneMinusXi;
        f0[9] -= mx * xi;

        // Bending in X-Y plane (about Z: Py and Mz)
        if (py != 0.0)
        {
            (double n1, double n2, double n3, double n4) =
                FrameElementStiffness.EvaluateDisplacementShapeFunctions(xi, clearLen, phiY);
            f0[1] -= py * n1;
            f0[5] -= py * n2;
            f0[7] -= py * n3;
            f0[11] -= py * n4;
        }

        if (mz != 0.0)
        {
            (double t1, double t2, double t3, double t4) =
                FrameElementStiffness.EvaluateRotationShapeFunctions(xi, clearLen, phiY);
            f0[1] -= mz * t1;
            f0[5] -= mz * t2;
            f0[7] -= mz * t3;
            f0[11] -= mz * t4;
        }

        // Bending in X-Z plane (about Y: Pz and My; θy = -dw/dx)
        if (pz != 0.0)
        {
            (double n1, double n2, double n3, double n4) =
                FrameElementStiffness.EvaluateDisplacementShapeFunctions(xi, clearLen, phiZ);
            f0[2] -= pz * n1;
            f0[4] += pz * n2;
            f0[8] -= pz * n3;
            f0[10] += pz * n4;
        }

        if (my != 0.0)
        {
            (double t1, double t2, double t3, double t4) =
                FrameElementStiffness.EvaluateRotationShapeFunctions(xi, clearLen, phiZ);
            f0[2] += my * t1;
            f0[4] -= my * t2;
            f0[8] += my * t3;
            f0[10] -= my * t4;
        }
    }

    private static void IntegrateClearDistributed(
        LocalDistributedLoad dl,
        double segStart,
        double segEnd,
        double startOffset,
        double clearLen,
        bool isTruss,
        double phiY,
        double phiZ,
        Span<double> f0)
    {
        double halfSpan = 0.5 * (segEnd - segStart);
        double mid = 0.5 * (segStart + segEnd);
        double dlLen = dl.EndPositionMeters - dl.StartPositionMeters;

        for (int g = 0; g < 3; g++)
        {
            double x = mid + (halfSpan * GaussPoints[g]);
            double w = halfSpan * GaussWeights[g];
            double t = (x - dl.StartPositionMeters) / dlLen;

            double qx = dl.QxStart + (t * (dl.QxEnd - dl.QxStart));
            double qy = dl.QyStart + (t * (dl.QyEnd - dl.QyStart));
            double qz = dl.QzStart + (t * (dl.QzEnd - dl.QzStart));

            AccumulateClearPointLoad(
                x - startOffset, clearLen, isTruss, phiY, phiZ,
                qx * w, qy * w, qz * w, 0.0, 0.0, 0.0, f0);
        }
    }

    private static void AccumulateRigidStartPointLoad(
        double xFromI,
        double px,
        double py,
        double pz,
        double mx,
        double my,
        double mz,
        Span<double> f0Rigid)
    {
        // Equivalent nodal force at I: F_eq = (px, py, pz), M_eq = (mx, my - x*pz, mz + x*py); f_0 = -F_eq.
        f0Rigid[0] -= px;
        f0Rigid[1] -= py;
        f0Rigid[2] -= pz;
        f0Rigid[3] -= mx;
        f0Rigid[4] -= my - (xFromI * pz);
        f0Rigid[5] -= mz + (xFromI * py);
    }

    private static void AccumulateRigidEndPointLoad(
        double distFromJ,
        double px,
        double py,
        double pz,
        double mx,
        double my,
        double mz,
        Span<double> f0Rigid)
    {
        // Position relative to J is (-distFromJ, 0, 0); r x F = (0, +distFromJ * pz, -distFromJ * py).
        f0Rigid[6] -= px;
        f0Rigid[7] -= py;
        f0Rigid[8] -= pz;
        f0Rigid[9] -= mx;
        f0Rigid[10] -= my + (distFromJ * pz);
        f0Rigid[11] -= mz - (distFromJ * py);
    }

    private static void IntegrateRigidStartDistributed(
        LocalDistributedLoad dl,
        double segStart,
        double segEnd,
        Span<double> f0Rigid)
    {
        double halfSpan = 0.5 * (segEnd - segStart);
        double mid = 0.5 * (segStart + segEnd);
        double dlLen = dl.EndPositionMeters - dl.StartPositionMeters;

        for (int g = 0; g < 3; g++)
        {
            double x = mid + (halfSpan * GaussPoints[g]);
            double w = halfSpan * GaussWeights[g];
            double t = (x - dl.StartPositionMeters) / dlLen;

            double qx = dl.QxStart + (t * (dl.QxEnd - dl.QxStart));
            double qy = dl.QyStart + (t * (dl.QyEnd - dl.QyStart));
            double qz = dl.QzStart + (t * (dl.QzEnd - dl.QzStart));

            AccumulateRigidStartPointLoad(x, qx * w, qy * w, qz * w, 0.0, 0.0, 0.0, f0Rigid);
        }
    }

    private static void IntegrateRigidEndDistributed(
        LocalDistributedLoad dl,
        double segStart,
        double segEnd,
        double totalLength,
        Span<double> f0Rigid)
    {
        double halfSpan = 0.5 * (segEnd - segStart);
        double mid = 0.5 * (segStart + segEnd);
        double dlLen = dl.EndPositionMeters - dl.StartPositionMeters;

        for (int g = 0; g < 3; g++)
        {
            double x = mid + (halfSpan * GaussPoints[g]);
            double w = halfSpan * GaussWeights[g];
            double t = (x - dl.StartPositionMeters) / dlLen;

            double qx = dl.QxStart + (t * (dl.QxEnd - dl.QxStart));
            double qy = dl.QyStart + (t * (dl.QyEnd - dl.QyStart));
            double qz = dl.QzStart + (t * (dl.QzEnd - dl.QzStart));

            AccumulateRigidEndPointLoad(totalLength - x, qx * w, qy * w, qz * w, 0.0, 0.0, 0.0, f0Rigid);
        }
    }

    private static (double Lx, double Ly, double Lz) ResolveDirectionVector(
        LoadDirection direction,
        double magnitude,
        ElementTransformation transform) => direction switch
        {
            LoadDirection.LocalX => (magnitude, 0.0, 0.0),
            LoadDirection.LocalY => (0.0, magnitude, 0.0),
            LoadDirection.LocalZ => (0.0, 0.0, magnitude),
            LoadDirection.GlobalX => transform.GlobalToLocalVector(magnitude, 0.0, 0.0),
            LoadDirection.GlobalY => transform.GlobalToLocalVector(0.0, magnitude, 0.0),
            LoadDirection.GlobalZ => transform.GlobalToLocalVector(0.0, 0.0, magnitude),
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unsupported load direction."),
        };

    private static double ComputeProjectionFactor(LoadDirection direction, ElementTransformation transform)
    {
        double dot = direction switch
        {
            LoadDirection.GlobalX => transform.ExX,
            LoadDirection.GlobalY => transform.ExY,
            LoadDirection.GlobalZ => transform.ExZ,
            _ => 0.0,
        };

        double sinSq = Math.Max(0.0, 1.0 - (dot * dot));
        return Math.Sqrt(sinSq);
    }
}
