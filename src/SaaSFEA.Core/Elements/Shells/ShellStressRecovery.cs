using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Represents recovered shell internal forces per unit width (<c>N_xx, N_yy, N_xy, M_xx, M_yy, M_xy, V_xz, V_yz</c>)
/// and top/middle/bottom surface stresses (including Von Mises and principal stresses/moments) at a point
/// in a shell element's local coordinate system.
/// </summary>
public sealed record ShellStressPoint
{
    /// <summary>Gets the membrane normal force per unit width along local X (<c>N_xx</c>, in N/m).</summary>
    public double MembraneNxx { get; }

    /// <summary>Gets the membrane normal force per unit width along local Y (<c>N_yy</c>, in N/m).</summary>
    public double MembraneNyy { get; }

    /// <summary>Gets the membrane in-plane shear force per unit width (<c>N_xy</c>, in N/m).</summary>
    public double MembraneNxy { get; }

    /// <summary>Gets the bending moment per unit width <c>M_xx</c> (N·m/m = N).</summary>
    public double MomentMx { get; }

    /// <summary>Gets the bending moment per unit width <c>M_yy</c> (N·m/m = N).</summary>
    public double MomentMy { get; }

    /// <summary>Gets the twisting moment per unit width <c>M_xy</c> (N·m/m = N).</summary>
    public double MomentMxy { get; }

    /// <summary>Gets the transverse shear force per unit width <c>V_xz</c> (N/m).</summary>
    public double ShearVxz { get; }

    /// <summary>Gets the transverse shear force per unit width <c>V_yz</c> (N/m).</summary>
    public double ShearVyz { get; }

    /// <summary>Gets the mid-surface membrane normal stress <c>σ_xx</c>.</summary>
    public Stress SigmaXxMid { get; }

    /// <summary>Gets the mid-surface membrane normal stress <c>σ_yy</c>.</summary>
    public Stress SigmaYyMid { get; }

    /// <summary>Gets the mid-surface membrane shear stress <c>τ_xy</c>.</summary>
    public Stress TauXyMid { get; }

    /// <summary>Gets the mid-surface Von Mises equivalent stress.</summary>
    public Stress VonMisesMid { get; }

    /// <summary>Gets the top-surface (<c>z = +t/2</c>) normal stress <c>σ_xx</c>.</summary>
    public Stress SigmaXxTop { get; }

    /// <summary>Gets the top-surface (<c>z = +t/2</c>) normal stress <c>σ_yy</c>.</summary>
    public Stress SigmaYyTop { get; }

    /// <summary>Gets the top-surface (<c>z = +t/2</c>) shear stress <c>τ_xy</c>.</summary>
    public Stress TauXyTop { get; }

    /// <summary>Gets the top-surface (<c>z = +t/2</c>) Von Mises equivalent stress.</summary>
    public Stress VonMisesTop { get; }

    /// <summary>Gets the bottom-surface (<c>z = -t/2</c>) normal stress <c>σ_xx</c>.</summary>
    public Stress SigmaXxBottom { get; }

    /// <summary>Gets the bottom-surface (<c>z = -t/2</c>) normal stress <c>σ_yy</c>.</summary>
    public Stress SigmaYyBottom { get; }

    /// <summary>Gets the bottom-surface (<c>z = -t/2</c>) shear stress <c>τ_xy</c>.</summary>
    public Stress TauXyBottom { get; }

    /// <summary>Gets the bottom-surface (<c>z = -t/2</c>) Von Mises equivalent stress.</summary>
    public Stress VonMisesBottom { get; }

    /// <summary>Gets the maximum Von Mises equivalent stress across top, mid, and bottom surfaces.</summary>
    public Stress MaxVonMises { get; }

    /// <summary>Gets the major principal bending moment per unit width <c>M_1</c> (N·m/m).</summary>
    public double PrincipalMoment1 { get; }

    /// <summary>Gets the minor principal bending moment per unit width <c>M_2</c> (N·m/m).</summary>
    public double PrincipalMoment2 { get; }

    /// <summary>Gets the major principal stress at the mid-surface.</summary>
    public Stress PrincipalStress1Mid { get; }

    /// <summary>Gets the minor principal stress at the mid-surface.</summary>
    public Stress PrincipalStress2Mid { get; }

    /// <summary>
    /// Constructs a <see cref="ShellStressPoint"/> from section forces per unit width, moments per unit width,
    /// transverse shears per unit width, and shell thickness <paramref name="thicknessMeters"/>.
    /// </summary>
    public static ShellStressPoint FromSectionResultants(
        double nxx,
        double nyy,
        double nxy,
        double mxx,
        double myy,
        double mxy,
        double vxz,
        double vyz,
        double thicknessMeters)
    {
        double invT = 1.0 / thicknessMeters;
        double sixOverT2 = 6.0 / (thicknessMeters * thicknessMeters);

        double sxxMid = nxx * invT;
        double syyMid = nyy * invT;
        double txyMid = nxy * invT;

        double sxxBend = mxx * sixOverT2;
        double syyBend = myy * sixOverT2;
        double txyBend = mxy * sixOverT2;

        double sxxTop = sxxMid + sxxBend;
        double syyTop = syyMid + syyBend;
        double txyTop = txyMid + txyBend;

        double sxxBot = sxxMid - sxxBend;
        double syyBot = syyMid - syyBend;
        double txyBot = txyMid - txyBend;

        double vmMid = ComputeVonMises(sxxMid, syyMid, txyMid);
        double vmTop = ComputeVonMises(sxxTop, syyTop, txyTop);
        double vmBot = ComputeVonMises(sxxBot, syyBot, txyBot);
        double vmMax = Math.Max(vmMid, Math.Max(vmTop, vmBot));

        (double m1, double m2) = ComputePrincipals(mxx, myy, mxy);
        (double p1Mid, double p2Mid) = ComputePrincipals(sxxMid, syyMid, txyMid);

        return new ShellStressPoint(
            nxx, nyy, nxy,
            mxx, myy, mxy,
            vxz, vyz,
            Stress.FromPascals(sxxMid), Stress.FromPascals(syyMid), Stress.FromPascals(txyMid), Stress.FromPascals(vmMid),
            Stress.FromPascals(sxxTop), Stress.FromPascals(syyTop), Stress.FromPascals(txyTop), Stress.FromPascals(vmTop),
            Stress.FromPascals(sxxBot), Stress.FromPascals(syyBot), Stress.FromPascals(txyBot), Stress.FromPascals(vmBot),
            Stress.FromPascals(vmMax),
            m1, m2,
            Stress.FromPascals(p1Mid), Stress.FromPascals(p2Mid));
    }

    private ShellStressPoint(
        double membraneNxx,
        double membraneNyy,
        double membraneNxy,
        double momentMx,
        double momentMy,
        double momentMxy,
        double shearVxz,
        double shearVyz,
        Stress sigmaXxMid,
        Stress sigmaYyMid,
        Stress tauXyMid,
        Stress vonMisesMid,
        Stress sigmaXxTop,
        Stress sigmaYyTop,
        Stress tauXyTop,
        Stress vonMisesTop,
        Stress sigmaXxBottom,
        Stress sigmaYyBottom,
        Stress tauXyBottom,
        Stress vonMisesBottom,
        Stress maxVonMises,
        double principalMoment1,
        double principalMoment2,
        Stress principalStress1Mid,
        Stress principalStress2Mid)
    {
        MembraneNxx = membraneNxx;
        MembraneNyy = membraneNyy;
        MembraneNxy = membraneNxy;
        MomentMx = momentMx;
        MomentMy = momentMy;
        MomentMxy = momentMxy;
        ShearVxz = shearVxz;
        ShearVyz = shearVyz;
        SigmaXxMid = sigmaXxMid;
        SigmaYyMid = sigmaYyMid;
        TauXyMid = tauXyMid;
        VonMisesMid = vonMisesMid;
        SigmaXxTop = sigmaXxTop;
        SigmaYyTop = sigmaYyTop;
        TauXyTop = tauXyTop;
        VonMisesTop = vonMisesTop;
        SigmaXxBottom = sigmaXxBottom;
        SigmaYyBottom = sigmaYyBottom;
        TauXyBottom = tauXyBottom;
        VonMisesBottom = vonMisesBottom;
        MaxVonMises = maxVonMises;
        PrincipalMoment1 = principalMoment1;
        PrincipalMoment2 = principalMoment2;
        PrincipalStress1Mid = principalStress1Mid;
        PrincipalStress2Mid = principalStress2Mid;
    }

    /// <summary>Computes the 2D plane-stress Von Mises equivalent stress.</summary>
    public static double ComputeVonMises(double sxx, double syy, double txy) =>
        Math.Sqrt(Math.Max(0.0, (sxx * sxx) - (sxx * syy) + (syy * syy) + (3.0 * txy * txy)));

    /// <summary>Computes the major and minor 2D principal values <c>(p1 &gt;= p2)</c>.</summary>
    public static (double P1, double P2) ComputePrincipals(double xx, double yy, double xy)
    {
        double avg = 0.5 * (xx + yy);
        double halfDiff = 0.5 * (xx - yy);
        double radius = Math.Sqrt((halfDiff * halfDiff) + (xy * xy));
        return (avg + radius, avg - radius);
    }
}

/// <summary>
/// Aggregates recovered centroid and corner-node stresses, bending moments, and membrane/shear resultants
/// for a single <see cref="ShellElement"/>.
/// </summary>
public sealed record ShellElementResult
{
    /// <summary>Gets the shell element identifier.</summary>
    public string ShellId { get; }

    /// <summary>Gets the finite element formulation type.</summary>
    public ShellElementType ElementType { get; }

    /// <summary>Gets the shell thickness.</summary>
    public Length Thickness { get; }

    /// <summary>Gets the projected planar surface area.</summary>
    public Area SurfaceArea { get; }

    /// <summary>Gets the stress and moment result recovered at the element centroid.</summary>
    public ShellStressPoint Centroid { get; }

    /// <summary>Gets the stress and moment results recovered at each corner node, keyed by node ID.</summary>
    public IReadOnlyDictionary<string, ShellStressPoint> NodalPoints { get; }

    /// <summary>Gets the maximum Von Mises equivalent stress across the centroid and all corner nodes.</summary>
    public Stress MaxVonMises { get; }

    /// <summary>Gets the maximum absolute bending moment <c>|M_x|</c> across centroid and corner nodes (N·m/m).</summary>
    public double MaxAbsMx { get; }

    /// <summary>Gets the maximum absolute bending moment <c>|M_y|</c> across centroid and corner nodes (N·m/m).</summary>
    public double MaxAbsMy { get; }

    /// <summary>Gets the maximum absolute twisting moment <c>|M_xy|</c> across centroid and corner nodes (N·m/m).</summary>
    public double MaxAbsMxy { get; }

    /// <summary>
    /// Initializes a new <see cref="ShellElementResult"/>.
    /// </summary>
    public ShellElementResult(
        string shellId,
        ShellElementType elementType,
        Length thickness,
        Area surfaceArea,
        ShellStressPoint centroid,
        IReadOnlyDictionary<string, ShellStressPoint> nodalPoints)
    {
        ShellId = shellId ?? throw new ArgumentNullException(nameof(shellId));
        ElementType = elementType;
        Thickness = thickness;
        SurfaceArea = surfaceArea;
        Centroid = centroid ?? throw new ArgumentNullException(nameof(centroid));
        NodalPoints = nodalPoints ?? throw new ArgumentNullException(nameof(nodalPoints));

        double maxVm = centroid.MaxVonMises.Pascals;
        double maxMx = Math.Abs(centroid.MomentMx);
        double maxMy = Math.Abs(centroid.MomentMy);
        double maxMxy = Math.Abs(centroid.MomentMxy);

        foreach (ShellStressPoint pt in nodalPoints.Values)
        {
            if (pt.MaxVonMises.Pascals > maxVm) maxVm = pt.MaxVonMises.Pascals;
            if (Math.Abs(pt.MomentMx) > maxMx) maxMx = Math.Abs(pt.MomentMx);
            if (Math.Abs(pt.MomentMy) > maxMy) maxMy = Math.Abs(pt.MomentMy);
            if (Math.Abs(pt.MomentMxy) > maxMxy) maxMxy = Math.Abs(pt.MomentMxy);
        }

        MaxVonMises = Stress.FromPascals(maxVm);
        MaxAbsMx = maxMx;
        MaxAbsMy = maxMy;
        MaxAbsMxy = maxMxy;
    }
}

/// <summary>
/// Recovers centroid and corner-node membrane forces, bending/twisting moments (<c>M_x, M_y, M_xy</c>),
/// transverse shears, and top/mid/bottom surface Von Mises stresses for 3-node DKT and 4-node Mindlin/DKQ shells.
/// </summary>
public static class ShellStressRecovery
{
    // Bilinear Barlow extrapolation weights from the 4 2x2 Gauss points (±1/√3, ±1/√3) to the 4 corners (±1, ±1).
    private static readonly double WSame = 1.0 + (0.5 * Math.Sqrt(3.0));
    private const double WAdj = -0.5;
    private static readonly double WOpp = 1.0 - (0.5 * Math.Sqrt(3.0));

    private static readonly (double L0, double L1, double L2)[] TriCornerAreaCoords =
    [
        (1.0, 0.0, 0.0),
        (0.0, 1.0, 0.0),
        (0.0, 0.0, 1.0),
    ];

    /// <summary>
    /// Recovers centroid and corner-node stresses and moments for a shell element from its local displacement vector.
    /// </summary>
    public static ShellElementResult Recover(
        ShellElement shell,
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ReadOnlySpan<double> dLocal)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(frame);

        return shell.ElementType == ShellElementType.DktTriangle3
            ? RecoverDktTriangle(shell, frame, constitutive, dLocal)
            : RecoverQuad4(shell, frame, constitutive, dLocal);
    }

    private static ShellElementResult RecoverDktTriangle(
        ShellElement shell,
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ReadOnlySpan<double> dLocal18)
    {
        double t = constitutive.ThicknessMeters;

        (double nxx, double nyy, double nxy) = (0.0, 0.0, 0.0);
        if (shell.Behavior != ShellBehavior.PlateBendingOnly)
        {
            (double exx, double eyy, double gxy) = DktTriangleShellElement.ComputeMembraneStrain(frame, dLocal18);
            (nxx, nyy, nxy) = constitutive.ComputeMembraneForces(exx, eyy, gxy);
        }

        // Centroid (1/3, 1/3, 1/3)
        (double mxxC, double myyC, double mxyC) = (0.0, 0.0, 0.0);
        if (shell.Behavior != ShellBehavior.MembraneOnly)
        {
            (double kxx, double kyy, double kxy) = DktTriangleShellElement.ComputeCurvatures(
                frame, 1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0, dLocal18);
            (mxxC, myyC, mxyC) = constitutive.ComputeBendingMoments(kxx, kyy, kxy);
        }

        ShellStressPoint centroid = ShellStressPoint.FromSectionResultants(
            nxx, nyy, nxy, mxxC, myyC, mxyC, 0.0, 0.0, t);

        var nodalPoints = new Dictionary<string, ShellStressPoint>(3, StringComparer.Ordinal);
        for (int i = 0; i < 3; i++)
        {
            (double mxxN, double myyN, double mxyN) = (0.0, 0.0, 0.0);
            if (shell.Behavior != ShellBehavior.MembraneOnly)
            {
                (double l0, double l1, double l2) = TriCornerAreaCoords[i];
                (double kxx, double kyy, double kxy) = DktTriangleShellElement.ComputeCurvatures(
                    frame, l0, l1, l2, dLocal18);
                (mxxN, myyN, mxyN) = constitutive.ComputeBendingMoments(kxx, kyy, kxy);
            }

            nodalPoints[shell.NodeIds[i]] = ShellStressPoint.FromSectionResultants(
                nxx, nyy, nxy, mxxN, myyN, mxyN, 0.0, 0.0, t);
        }

        return new ShellElementResult(
            shell.Id,
            shell.ElementType,
            shell.Thickness,
            Area.FromSquareMeters(frame.AreaSquareMeters),
            centroid,
            nodalPoints);
    }

    private static ShellElementResult RecoverQuad4(
        ShellElement shell,
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ReadOnlySpan<double> dLocal24)
    {
        double t = constitutive.ThicknessMeters;
        Span<double> a4 = stackalloc double[4];
        if (shell.Behavior != ShellBehavior.PlateBendingOnly)
        {
            Quad4ShellElement.ComputeQm6InternalModes(frame, constitutive, dLocal24, a4);
        }
        else
        {
            a4.Clear();
        }

        // Centroid (0, 0)
        ShellStressPoint centroid = EvaluateQuad4Point(shell, frame, constitutive, 0.0, 0.0, dLocal24, a4);

        // Evaluate at the 4 superconvergent 2x2 Gauss points, then bilinearly extrapolate to the 4 corners
        Span<double> gpNxx = stackalloc double[4];
        Span<double> gpNyy = stackalloc double[4];
        Span<double> gpNxy = stackalloc double[4];
        Span<double> gpMxx = stackalloc double[4];
        Span<double> gpMyy = stackalloc double[4];
        Span<double> gpMxy = stackalloc double[4];
        Span<double> gpVxz = stackalloc double[4];
        Span<double> gpVyz = stackalloc double[4];

        for (int gp = 0; gp < 4; gp++)
        {
            double xi = Quad4ShellElement.Gauss2x2[gp].Xi;
            double eta = Quad4ShellElement.Gauss2x2[gp].Eta;
            EvaluateQuad4Resultants(
                shell, frame, constitutive, xi, eta, dLocal24, a4,
                out gpNxx[gp], out gpNyy[gp], out gpNxy[gp],
                out gpMxx[gp], out gpMyy[gp], out gpMxy[gp],
                out gpVxz[gp], out gpVyz[gp]);
        }

        var nodalPoints = new Dictionary<string, ShellStressPoint>(4, StringComparer.Ordinal);
        for (int corner = 0; corner < 4; corner++)
        {
            int adj1 = (corner + 1) & 3;
            int opp = (corner + 2) & 3;
            int adj2 = (corner + 3) & 3;

            double nxx = Extrapolate(gpNxx, corner, adj1, opp, adj2);
            double nyy = Extrapolate(gpNyy, corner, adj1, opp, adj2);
            double nxy = Extrapolate(gpNxy, corner, adj1, opp, adj2);
            double mxx = Extrapolate(gpMxx, corner, adj1, opp, adj2);
            double myy = Extrapolate(gpMyy, corner, adj1, opp, adj2);
            double mxy = Extrapolate(gpMxy, corner, adj1, opp, adj2);
            double vxz = Extrapolate(gpVxz, corner, adj1, opp, adj2);
            double vyz = Extrapolate(gpVyz, corner, adj1, opp, adj2);

            nodalPoints[shell.NodeIds[corner]] = ShellStressPoint.FromSectionResultants(
                nxx, nyy, nxy, mxx, myy, mxy, vxz, vyz, t);
        }

        return new ShellElementResult(
            shell.Id,
            shell.ElementType,
            shell.Thickness,
            Area.FromSquareMeters(frame.AreaSquareMeters),
            centroid,
            nodalPoints);
    }

    private static ShellStressPoint EvaluateQuad4Point(
        ShellElement shell,
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        double xi,
        double eta,
        ReadOnlySpan<double> dLocal24,
        ReadOnlySpan<double> a4)
    {
        EvaluateQuad4Resultants(
            shell, frame, constitutive, xi, eta, dLocal24, a4,
            out double nxx, out double nyy, out double nxy,
            out double mxx, out double myy, out double mxy,
            out double vxz, out double vyz);

        return ShellStressPoint.FromSectionResultants(
            nxx, nyy, nxy, mxx, myy, mxy, vxz, vyz, constitutive.ThicknessMeters);
    }

    private static void EvaluateQuad4Resultants(
        ShellElement shell,
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        double xi,
        double eta,
        ReadOnlySpan<double> dLocal24,
        ReadOnlySpan<double> a4,
        out double nxx,
        out double nyy,
        out double nxy,
        out double mxx,
        out double myy,
        out double mxy,
        out double vxz,
        out double vyz)
    {
        nxx = nyy = nxy = 0.0;
        mxx = myy = mxy = 0.0;
        vxz = vyz = 0.0;

        if (shell.Behavior != ShellBehavior.PlateBendingOnly)
        {
            (double exx, double eyy, double gxy) = Quad4ShellElement.ComputeMembraneStrain(
                frame, xi, eta, dLocal24, a4);
            (nxx, nyy, nxy) = constitutive.ComputeMembraneForces(exx, eyy, gxy);
        }

        if (shell.Behavior != ShellBehavior.MembraneOnly)
        {
            if (shell.ElementType == ShellElementType.MindlinQuad4)
            {
                (double kxx, double kyy, double kxy, double gxz, double gyz) =
                    Quad4ShellElement.ComputeMitc4CurvaturesAndShear(frame, xi, eta, dLocal24);
                (mxx, myy, mxy) = constitutive.ComputeBendingMoments(kxx, kyy, kxy);
                (vxz, vyz) = constitutive.ComputeTransverseShears(gxz, gyz);
            }
            else
            {
                (double kxx, double kyy, double kxy) =
                    Quad4ShellElement.ComputeDkqCurvatures(frame, xi, eta, dLocal24);
                (mxx, myy, mxy) = constitutive.ComputeBendingMoments(kxx, kyy, kxy);
            }
        }
    }

    private static double Extrapolate(
        ReadOnlySpan<double> gpValues,
        int same,
        int adj1,
        int opp,
        int adj2) =>
        (WSame * gpValues[same]) + (WAdj * (gpValues[adj1] + gpValues[adj2])) + (WOpp * gpValues[opp]);
}
