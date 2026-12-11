using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Computes consistent 3D global equivalent nodal load vectors (<c>18</c> DOFs for 3-node triangles,
/// <c>24</c> DOFs for 4-node quadrilaterals) for shell elements under uniform, hydrostatic, and
/// nodal-varying <see cref="AreaPressureLoad"/> entries as well as element self-weight.
/// </summary>
public static class ShellLoadVectors
{
    // 3-point interior Hammer quadrature on reference triangle (exact for degree 2 polynomials).
    private static readonly (double L0, double L1, double L2)[] TriGauss3 =
    [
        (2.0 / 3.0, 1.0 / 6.0, 1.0 / 6.0),
        (1.0 / 6.0, 2.0 / 3.0, 1.0 / 6.0),
        (1.0 / 6.0, 1.0 / 6.0, 2.0 / 3.0),
    ];

    /// <summary>
    /// Computes the total consistent global equivalent nodal load vector <paramref name="fGlobal"/>
    /// (length <c>6 * frame.NodeCount</c>) for a single shell element in a given <see cref="LoadCase"/>,
    /// combining all matching <see cref="AreaPressureLoad"/> entries and gravity self-weight.
    /// </summary>
    public static void ComputeEquivalentNodalLoadsGlobal(
        ShellElement shell,
        IReadOnlyList<StructuralNode> nodes,
        ShellLocalFrame frame,
        Material material,
        LoadCase loadCase,
        double gravityMetersPerSecondSquared,
        IEnumerable<AreaPressureLoad> areaLoads,
        Span<double> fGlobal)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(loadCase);
        ArgumentNullException.ThrowIfNull(areaLoads);

        int n = frame.NodeCount;
        int nDof = n * 6;
        if (fGlobal.Length < nDof)
        {
            throw new ArgumentException($"Target global force span must have length at least {nDof}.", nameof(fGlobal));
        }

        Span<double> fLocal = stackalloc double[nDof];
        fLocal.Clear();

        // 1. Area pressure loads (uniform, hydrostatic, or nodal-varying)
        foreach (AreaPressureLoad load in areaLoads)
        {
            (double dx, double dy, double dz) = ResolveLocalDirection(load.Direction, frame);
            AccumulateSurfacePressureLocal(load, nodes, frame, dx, dy, dz, fLocal);
        }

        // 2. Shell self-weight acting along global -Y (consistent with FrameMember self-weight)
        if (loadCase.SelfWeightFactor != 0.0 &&
            material.DensityKgPerCubicMeter > 0.0 &&
            gravityMetersPerSecondSquared > 0.0)
        {
            double weightPerAreaPa =
                -loadCase.SelfWeightFactor *
                material.DensityKgPerCubicMeter *
                shell.Thickness.Meters *
                gravityMetersPerSecondSquared;

            (double lx, double ly, double lz) = frame.GlobalToLocalVector(0.0, weightPerAreaPa, 0.0);
            AccumulateUniformTractionLocal(frame, lx, ly, lz, fLocal);
        }

        // Transform local equivalent nodal loads to global 3D coordinates
        frame.LocalToGlobalDofs(fLocal, fGlobal);
    }

    private static (double X, double Y, double Z) ResolveLocalDirection(
        AreaLoadDirection direction,
        ShellLocalFrame frame) => direction switch
    {
        AreaLoadDirection.LocalNormal => (0.0, 0.0, 1.0),
        AreaLoadDirection.LocalX => (1.0, 0.0, 0.0),
        AreaLoadDirection.LocalY => (0.0, 1.0, 0.0),
        AreaLoadDirection.GlobalX => frame.GlobalToLocalVector(1.0, 0.0, 0.0),
        AreaLoadDirection.GlobalY => frame.GlobalToLocalVector(0.0, 1.0, 0.0),
        AreaLoadDirection.GlobalZ => frame.GlobalToLocalVector(0.0, 0.0, 1.0),
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unsupported AreaLoadDirection."),
    };

    private static void AccumulateSurfacePressureLocal(
        AreaPressureLoad load,
        IReadOnlyList<StructuralNode> nodes,
        ShellLocalFrame frame,
        double dirX,
        double dirY,
        double dirZ,
        Span<double> fLocal)
    {
        if (load.Distribution == AreaPressureDistribution.Uniform)
        {
            double p = load.Pressure.Pascals;
            AccumulateUniformTractionLocal(frame, p * dirX, p * dirY, p * dirZ, fLocal);
            return;
        }

        if (frame.NodeCount == 3)
        {
            double w = frame.AreaSquareMeters / 3.0;
            Span<double> shape = stackalloc double[3];

            for (int gp = 0; gp < 3; gp++)
            {
                shape[0] = TriGauss3[gp].L0;
                shape[1] = TriGauss3[gp].L1;
                shape[2] = TriGauss3[gp].L2;

                double gx = (shape[0] * nodes[0].X.Meters) + (shape[1] * nodes[1].X.Meters) + (shape[2] * nodes[2].X.Meters);
                double gy = (shape[0] * nodes[0].Y.Meters) + (shape[1] * nodes[1].Y.Meters) + (shape[2] * nodes[2].Y.Meters);
                double gz = (shape[0] * nodes[0].Z.Meters) + (shape[1] * nodes[1].Z.Meters) + (shape[2] * nodes[2].Z.Meters);

                double p = load.EvaluatePascals(gx, gy, gz, shape);
                double pw = p * w;
                for (int i = 0; i < 3; i++)
                {
                    double niw = shape[i] * pw;
                    int b = i * 6;
                    fLocal[b + 0] += niw * dirX;
                    fLocal[b + 1] += niw * dirY;
                    fLocal[b + 2] += niw * dirZ;
                }
            }
        }
        else
        {
            Span<double> shape = stackalloc double[4];

            for (int gp = 0; gp < 4; gp++)
            {
                double xi = Quad4ShellElement.Gauss2x2[gp].Xi;
                double eta = Quad4ShellElement.Gauss2x2[gp].Eta;

                Quad4ShellElement.ComputeQ4ShapeFunctions(xi, eta, shape);
                Quad4ShellElement.ComputeJacobian(frame, xi, eta, out _, out _, out _, out _, out double detJ);

                double gx = 0.0, gy = 0.0, gz = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    gx += shape[i] * nodes[i].X.Meters;
                    gy += shape[i] * nodes[i].Y.Meters;
                    gz += shape[i] * nodes[i].Z.Meters;
                }

                double p = load.EvaluatePascals(gx, gy, gz, shape);
                double pw = p * detJ;
                for (int i = 0; i < 4; i++)
                {
                    double niw = shape[i] * pw;
                    int b = i * 6;
                    fLocal[b + 0] += niw * dirX;
                    fLocal[b + 1] += niw * dirY;
                    fLocal[b + 2] += niw * dirZ;
                }
            }
        }
    }

    private static void AccumulateUniformTractionLocal(
        ShellLocalFrame frame,
        double tx,
        double ty,
        double tz,
        Span<double> fLocal)
    {
        if (frame.NodeCount == 3)
        {
            double thirdArea = frame.AreaSquareMeters / 3.0;
            double fx = tx * thirdArea;
            double fy = ty * thirdArea;
            double fz = tz * thirdArea;
            for (int i = 0; i < 3; i++)
            {
                int b = i * 6;
                fLocal[b + 0] += fx;
                fLocal[b + 1] += fy;
                fLocal[b + 2] += fz;
            }
        }
        else
        {
            Span<double> shape = stackalloc double[4];
            for (int gp = 0; gp < 4; gp++)
            {
                double xi = Quad4ShellElement.Gauss2x2[gp].Xi;
                double eta = Quad4ShellElement.Gauss2x2[gp].Eta;
                Quad4ShellElement.ComputeQ4ShapeFunctions(xi, eta, shape);
                Quad4ShellElement.ComputeJacobian(frame, xi, eta, out _, out _, out _, out _, out double detJ);

                for (int i = 0; i < 4; i++)
                {
                    double w = shape[i] * detJ;
                    int b = i * 6;
                    fLocal[b + 0] += w * tx;
                    fLocal[b + 1] += w * ty;
                    fLocal[b + 2] += w * tz;
                }
            }
        }
    }
}
