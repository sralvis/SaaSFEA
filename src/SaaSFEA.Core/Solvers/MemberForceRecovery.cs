using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers;

/// <summary>
/// Recovers exact multi-station internal forces (<c>N, Vy, Vz, T, My, Mz</c>) and local deflections
/// (<c>u, v, w</c>) along a 1D frame or truss member from solved nodal displacements, recovered clear-span
/// element displacements, local end forces, and resolved member loads.
/// </summary>
public static class MemberForceRecovery
{
    private static readonly double[] GaussPoints = [-0.7745966692414834, 0.0, 0.7745966692414834];
    private static readonly double[] GaussWeights = [0.5555555555555556, 0.8888888888888888, 0.5555555555555556];

    /// <summary>
    /// Computes the <see cref="MemberResult"/> (end forces plus <paramref name="stationCount"/> stations along <c>[0, L]</c>)
    /// for a single member and load case.
    /// </summary>
    public static MemberResult Recover(
        string memberId,
        FrameMemberType memberType,
        double totalLengthMeters,
        double startOffsetMeters,
        double endOffsetMeters,
        double elasticModulusPa,
        double shearModulusPa,
        double areaM2,
        double inertiaYM4,
        double inertiaZM4,
        double shearAreaYM2,
        double shearAreaZM2,
        double thermalExpansionAlpha,
        double phiY,
        double phiZ,
        ReadOnlySpan<double> dNodeLocal12,
        ReadOnlySpan<double> dElemClear12,
        ReadOnlySpan<double> fEndNodeLocal12,
        ReadOnlySpan<double> f0Clear12,
        ResolvedMemberLoads loads,
        int stationCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(memberId);
        ArgumentNullException.ThrowIfNull(loads);
        if (stationCount < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(stationCount), stationCount, "Station count must be at least 2.");
        }

        var endForces = new MemberEndForces(
            memberId,
            Force.FromNewtons(fEndNodeLocal12[0]),
            Force.FromNewtons(fEndNodeLocal12[1]),
            Force.FromNewtons(fEndNodeLocal12[2]),
            Moment.FromNewtonMeters(fEndNodeLocal12[3]),
            Moment.FromNewtonMeters(fEndNodeLocal12[4]),
            Moment.FromNewtonMeters(fEndNodeLocal12[5]),
            Force.FromNewtons(fEndNodeLocal12[6]),
            Force.FromNewtons(fEndNodeLocal12[7]),
            Force.FromNewtons(fEndNodeLocal12[8]),
            Moment.FromNewtonMeters(fEndNodeLocal12[9]),
            Moment.FromNewtonMeters(fEndNodeLocal12[10]),
            Moment.FromNewtonMeters(fEndNodeLocal12[11]));

        double clearEnd = totalLengthMeters - endOffsetMeters;
        double clearLen = clearEnd - startOffsetMeters;
        bool isTruss = memberType == FrameMemberType.Truss;

        // Collect sorted load breakpoints in clear-span coordinates [0, clearLen] for exact piecewise integration.
        var breakpoints = new List<double>();
        if (!isTruss || loads.PointLoads.Count > 0 || loads.DistributedLoads.Count > 0)
        {
            foreach (LocalPointLoad pl in loads.PointLoads)
            {
                double xc = pl.PositionMeters - startOffsetMeters;
                if (xc > 0.0 && xc < clearLen)
                {
                    breakpoints.Add(xc);
                }
            }

            foreach (LocalDistributedLoad dl in loads.DistributedLoads)
            {
                double xc1 = dl.StartPositionMeters - startOffsetMeters;
                double xc2 = dl.EndPositionMeters - startOffsetMeters;
                if (xc1 > 0.0 && xc1 < clearLen)
                {
                    breakpoints.Add(xc1);
                }

                if (xc2 > 0.0 && xc2 < clearLen)
                {
                    breakpoints.Add(xc2);
                }
            }

            breakpoints.Sort();
        }

        var stations = new MemberStationResult[stationCount];
        double ea = elasticModulusPa * areaM2;
        double eiy = elasticModulusPa * inertiaYM4;
        double eiz = elasticModulusPa * inertiaZM4;
        double gavy = phiY > 0.0 ? shearModulusPa * shearAreaYM2 : 0.0;
        double gavz = phiZ > 0.0 ? shearModulusPa * shearAreaZM2 : 0.0;
        double thermalAxialForce = ea * thermalExpansionAlpha * loads.UniformDeltaTKelvin;
        double thermalMz = eiz * thermalExpansionAlpha * loads.GradientYKelvinPerMeter;
        double thermalMy = eiy * thermalExpansionAlpha * loads.GradientZKelvinPerMeter;

        for (int i = 0; i < stationCount; i++)
        {
            double rel = (double)i / (stationCount - 1);
            double x = rel * totalLengthMeters;

            // 1. Exact internal forces at cut x via left-segment equilibrium [0, x]
            (double n, double vy, double vz, double t, double my, double mz) = EvaluateSectionForces(
                x, totalLengthMeters, fEndNodeLocal12, loads);

            if (isTruss)
            {
                vy = 0.0;
                vz = 0.0;
                t = 0.0;
                my = 0.0;
                mz = 0.0;
            }

            // 2. Local deflections (u, v, w) at x
            double u, v, w;
            if (x <= startOffsetMeters)
            {
                u = dNodeLocal12[0];
                v = dNodeLocal12[1] + (x * dNodeLocal12[5]);
                w = dNodeLocal12[2] - (x * dNodeLocal12[4]);
            }
            else if (x >= clearEnd)
            {
                double distFromJ = totalLengthMeters - x;
                u = dNodeLocal12[6];
                v = dNodeLocal12[7] - (distFromJ * dNodeLocal12[11]);
                w = dNodeLocal12[8] + (distFromJ * dNodeLocal12[10]);
            }
            else
            {
                double xc = x - startOffsetMeters;
                double xi = xc / clearLen;

                // Homogeneous deflection from clear-span element-end displacements
                u = ((1.0 - xi) * dElemClear12[0]) + (xi * dElemClear12[6]);

                if (isTruss)
                {
                    v = ((1.0 - xi) * dElemClear12[1]) + (xi * dElemClear12[7]);
                    w = ((1.0 - xi) * dElemClear12[2]) + (xi * dElemClear12[8]);
                }
                else
                {
                    (double n1y, double n2y, double n3y, double n4y) =
                        FrameElementStiffness.EvaluateDisplacementShapeFunctions(xi, clearLen, phiY);
                    v = (n1y * dElemClear12[1]) + (n2y * dElemClear12[5]) +
                        (n3y * dElemClear12[7]) + (n4y * dElemClear12[11]);

                    (double n1z, double n2z, double n3z, double n4z) =
                        FrameElementStiffness.EvaluateDisplacementShapeFunctions(xi, clearLen, phiZ);
                    w = (n1z * dElemClear12[2]) - (n2z * dElemClear12[4]) +
                        (n3z * dElemClear12[8]) - (n4z * dElemClear12[10]);
                }

                // Add fixed-fixed particular deflection due to in-span loads on the clear span.
                if (loads.PointLoads.Count > 0 || loads.DistributedLoads.Count > 0)
                {
                    (double up, double vp, double wp) = IntegrateParticularDeflection(
                        xc, startOffsetMeters, clearEnd, isTruss,
                        ea, eiy, eiz, gavy, gavz,
                        thermalAxialForce, thermalMy, thermalMz,
                        f0Clear12, loads, breakpoints);
                    u += up;
                    v += vp;
                    w += wp;
                }
            }

            stations[i] = new MemberStationResult(
                Length.FromMeters(x),
                rel,
                Force.FromNewtons(n),
                Force.FromNewtons(vy),
                Force.FromNewtons(vz),
                Moment.FromNewtonMeters(t),
                Moment.FromNewtonMeters(my),
                Moment.FromNewtonMeters(mz),
                Length.FromMeters(u),
                Length.FromMeters(v),
                Length.FromMeters(w));
        }

        return new MemberResult(memberId, Length.FromMeters(totalLengthMeters), endForces, stations);
    }

    private static (double N, double Vy, double Vz, double T, double My, double Mz) EvaluateSectionForces(
        double x,
        double totalLength,
        ReadOnlySpan<double> fEndNodeLocal12,
        ResolvedMemberLoads loads)
    {
        double fxi = fEndNodeLocal12[0];
        double fyi = fEndNodeLocal12[1];
        double fzi = fEndNodeLocal12[2];
        double mxi = fEndNodeLocal12[3];
        double myi = fEndNodeLocal12[4];
        double mzi = fEndNodeLocal12[5];

        double n = -fxi;
        double vy = fyi;
        double vz = fzi;
        double t = -mxi;
        double my = -myi - (fzi * x);
        double mz = -mzi + (fyi * x);

        bool atStart = x <= 1e-12;
        bool atEnd = x >= totalLength - 1e-12;

        foreach (LocalPointLoad pl in loads.PointLoads)
        {
            bool include = atStart
                ? false
                : atEnd
                    ? pl.PositionMeters < totalLength - 1e-12
                    : pl.PositionMeters <= x + 1e-12;

            if (!include)
            {
                continue;
            }

            double dx = x - pl.PositionMeters;
            n -= pl.Px;
            vy += pl.Py;
            vz += pl.Pz;
            t -= pl.Mx;
            my -= (pl.Pz * dx) + pl.My;
            mz += (pl.Py * dx) - pl.Mz;
        }

        foreach (LocalDistributedLoad dl in loads.DistributedLoads)
        {
            if (x <= dl.StartPositionMeters)
            {
                continue;
            }

            double segEnd = Math.Min(x, dl.EndPositionMeters);
            double a = dl.StartPositionMeters;
            double segLen = segEnd - a;
            if (segLen <= 0.0)
            {
                continue;
            }

            double dlLen = dl.EndPositionMeters - a;
            double tEnd = segLen / dlLen;

            double qx1 = dl.QxStart;
            double qx2 = qx1 + (tEnd * (dl.QxEnd - qx1));
            double qy1 = dl.QyStart;
            double qy2 = qy1 + (tEnd * (dl.QyEnd - qy1));
            double qz1 = dl.QzStart;
            double qz2 = qz1 + (tEnd * (dl.QzEnd - qz1));

            double rx = 0.5 * (qx1 + qx2) * segLen;
            double ry = 0.5 * (qy1 + qy2) * segLen;
            double rz = 0.5 * (qz1 + qz2) * segLen;

            // Moment of trapezoid [a, segEnd] about x:
            // integral_a^segEnd q(s) * (x - s) ds = (x - segEnd) * R + (segLen^2 / 6) * (2*q1 + q2)
            double armTail = x - segEnd;
            double momY = (armTail * ry) + ((segLen * segLen / 6.0) * ((2.0 * qy1) + qy2));
            double momZ = (armTail * rz) + ((segLen * segLen / 6.0) * ((2.0 * qz1) + qz2));

            n -= rx;
            vy += ry;
            vz += rz;
            my -= momZ;
            mz += momY;
        }

        return (n, vy, vz, t, my, mz);
    }

    private static (double Up, double Vp, double Wp) IntegrateParticularDeflection(
        double xc,
        double startOffset,
        double clearEnd,
        bool isTruss,
        double ea,
        double eiy,
        double eiz,
        double gavy,
        double gavz,
        double thermalAxialForce,
        double thermalMy,
        double thermalMz,
        ReadOnlySpan<double> f0Clear12,
        ResolvedMemberLoads loads,
        List<double> breakpoints)
    {
        double intAxial = 0.0;
        double intBendY = 0.0;
        double intShearY = 0.0;
        double intBendZ = 0.0;
        double intShearZ = 0.0;

        double sPrev = 0.0;
        for (int b = 0; b <= breakpoints.Count; b++)
        {
            double sNext = b < breakpoints.Count ? Math.Min(breakpoints[b], xc) : xc;
            if (sNext <= sPrev + 1e-14)
            {
                if (sNext >= xc)
                {
                    break;
                }

                continue;
            }

            double half = 0.5 * (sNext - sPrev);
            double mid = 0.5 * (sPrev + sNext);

            for (int g = 0; g < 3; g++)
            {
                double s = mid + (half * GaussPoints[g]);
                double weight = half * GaussWeights[g];

                (double np, double vyp, double vzp, double myp, double mzp) = EvaluateClearSpanParticularForces(
                    s, startOffset, clearEnd, f0Clear12, loads);

                intAxial += (np + thermalAxialForce) * weight;

                if (!isTruss)
                {
                    double arm = xc - s;
                    intBendY += arm * (mzp - thermalMz) * weight;
                    intShearY += vyp * weight;
                    intBendZ += arm * (myp + thermalMy) * weight;
                    intShearZ += vzp * weight;
                }
            }

            sPrev = sNext;
            if (sPrev >= xc)
            {
                break;
            }
        }

        double up = intAxial / ea;
        double vp = isTruss ? 0.0 : (intBendY / eiz) - (gavy > 0.0 ? intShearY / gavy : 0.0);
        double wp = isTruss ? 0.0 : (-intBendZ / eiy) - (gavz > 0.0 ? intShearZ / gavz : 0.0);
        return (up, vp, wp);
    }

    private static (double Np, double Vyp, double Vzp, double Myp, double Mzp) EvaluateClearSpanParticularForces(
        double s,
        double startOffset,
        double clearEnd,
        ReadOnlySpan<double> f0Clear12,
        ResolvedMemberLoads loads)
    {
        double fxi = f0Clear12[0];
        double fyi = f0Clear12[1];
        double fzi = f0Clear12[2];
        double myi = f0Clear12[4];
        double mzi = f0Clear12[5];

        double np = -fxi;
        double vyp = fyi;
        double vzp = fzi;
        double myp = -myi - (fzi * s);
        double mzp = -mzi + (fyi * s);

        double x = startOffset + s;

        foreach (LocalPointLoad pl in loads.PointLoads)
        {
            if (pl.PositionMeters < startOffset || pl.PositionMeters > clearEnd || pl.PositionMeters > x)
            {
                continue;
            }

            double dx = x - pl.PositionMeters;
            np -= pl.Px;
            vyp += pl.Py;
            vzp += pl.Pz;
            myp -= (pl.Pz * dx) + pl.My;
            mzp += (pl.Py * dx) - pl.Mz;
        }

        foreach (LocalDistributedLoad dl in loads.DistributedLoads)
        {
            double cStart = Math.Max(dl.StartPositionMeters, startOffset);
            double cEnd = Math.Min(Math.Min(dl.EndPositionMeters, clearEnd), x);
            if (cEnd <= cStart)
            {
                continue;
            }

            double dlLen = dl.EndPositionMeters - dl.StartPositionMeters;
            double t1 = (cStart - dl.StartPositionMeters) / dlLen;
            double t2 = (cEnd - dl.StartPositionMeters) / dlLen;
            double segLen = cEnd - cStart;

            double qx1 = dl.QxStart + (t1 * (dl.QxEnd - dl.QxStart));
            double qx2 = dl.QxStart + (t2 * (dl.QxEnd - dl.QxStart));
            double qy1 = dl.QyStart + (t1 * (dl.QyEnd - dl.QyStart));
            double qy2 = dl.QyStart + (t2 * (dl.QyEnd - dl.QyStart));
            double qz1 = dl.QzStart + (t1 * (dl.QzEnd - dl.QzStart));
            double qz2 = dl.QzStart + (t2 * (dl.QzEnd - dl.QzStart));

            double rx = 0.5 * (qx1 + qx2) * segLen;
            double ry = 0.5 * (qy1 + qy2) * segLen;
            double rz = 0.5 * (qz1 + qz2) * segLen;

            double armTail = x - cEnd;
            double momY = (armTail * ry) + ((segLen * segLen / 6.0) * ((2.0 * qy1) + qy2));
            double momZ = (armTail * rz) + ((segLen * segLen / 6.0) * ((2.0 * qz1) + qz2));

            np -= rx;
            vyp += ry;
            vzp += rz;
            myp -= momZ;
            mzp += momY;
        }

        return (np, vyp, vzp, myp, mzp);
    }
}
