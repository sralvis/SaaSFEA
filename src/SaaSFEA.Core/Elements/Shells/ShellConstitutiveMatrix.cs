using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Stores the local plane-stress elasticity (<c>C</c>), membrane (<c>D_m = t * C</c>),
/// plate bending (<c>D_b = t^3 / 12 * C</c>), and transverse shear (<c>D_s</c>) constitutive matrices
/// for an isotropic or orthotropic flat shell element.
/// </summary>
public readonly struct ShellConstitutiveMatrix
{
    /// <summary>Gets the 3x3 plane-stress constitutive matrix <c>C</c> (Pa), row-major.</summary>
    public double C00 { get; }

    /// <summary>Gets <c>C[0, 1] = C[1, 0]</c> (Pa).</summary>
    public double C01 { get; }

    /// <summary>Gets <c>C[1, 1]</c> (Pa).</summary>
    public double C11 { get; }

    /// <summary>Gets <c>C[2, 2]</c> (in-plane shear modulus <c>G_xy</c>, Pa).</summary>
    public double C22 { get; }

    /// <summary>Gets the shell thickness <c>t</c> in meters.</summary>
    public double ThicknessMeters { get; }

    /// <summary>Gets the transverse shear stiffness <c>D_s,xx = κ_s * G_xz * t</c> (N/m).</summary>
    public double ShearDx { get; }

    /// <summary>Gets the transverse shear stiffness <c>D_s,yy = κ_s * G_yz * t</c> (N/m).</summary>
    public double ShearDy { get; }

    /// <summary>Gets the bending stiffness multiplier <c>t^3 / 12</c> (m³).</summary>
    public double BendingFactor { get; }

    private ShellConstitutiveMatrix(
        double c00,
        double c01,
        double c11,
        double c22,
        double thicknessMeters,
        double shearDx,
        double shearDy)
    {
        C00 = c00;
        C01 = c01;
        C11 = c11;
        C22 = c22;
        ThicknessMeters = thicknessMeters;
        ShearDx = shearDx;
        ShearDy = shearDy;
        BendingFactor = (thicknessMeters * thicknessMeters * thicknessMeters) / 12.0;
    }

    /// <summary>
    /// Creates a <see cref="ShellConstitutiveMatrix"/> from a <see cref="Material"/>, shell thickness,
    /// and Mindlin-Reissner shear correction factor <paramref name="shearCorrectionFactor"/>.
    /// </summary>
    public static ShellConstitutiveMatrix Create(
        Material material,
        double thicknessMeters,
        double shearCorrectionFactor = ShellElement.DefaultShearCorrectionFactor)
    {
        ArgumentNullException.ThrowIfNull(material);

        if (material is IsotropicMaterial iso)
        {
            double e = iso.ElasticModulus.Pascals;
            double nu = iso.PoissonsRatio;
            double g = iso.ShearModulus.Pascals;
            double factor = e / (1.0 - (nu * nu));

            return new ShellConstitutiveMatrix(
                c00: factor,
                c01: factor * nu,
                c11: factor,
                c22: g,
                thicknessMeters: thicknessMeters,
                shearDx: shearCorrectionFactor * g * thicknessMeters,
                shearDy: shearCorrectionFactor * g * thicknessMeters);
        }

        if (material is OrthotropicMaterial ortho)
        {
            double ex = ortho.Ex.Pascals;
            double ey = ortho.Ey.Pascals;
            double nuxy = ortho.Nuxy;
            double nuyx = nuxy * (ey / ex);
            double denom = 1.0 - (nuxy * nuyx);
            if (denom <= 1e-12)
            {
                throw new InvalidOperationException(
                    $"Orthotropic material '{ortho.Id}' has non-positive plane-stress denominator (1 - nu_xy * nu_yx = {denom:E3}).");
            }

            return new ShellConstitutiveMatrix(
                c00: ex / denom,
                c01: (nuxy * ey) / denom,
                c11: ey / denom,
                c22: ortho.Gxy.Pascals,
                thicknessMeters: thicknessMeters,
                shearDx: shearCorrectionFactor * ortho.Gxz.Pascals * thicknessMeters,
                shearDy: shearCorrectionFactor * ortho.Gyz.Pascals * thicknessMeters);
        }

        throw new NotSupportedException($"Unsupported material type '{material.GetType().Name}'.");
    }

    /// <summary>
    /// Multiplies the membrane constitutive matrix <c>D_m = t * C</c> by a 3-component membrane strain vector
    /// <c>[ε_xx, ε_yy, γ_xy]</c> to produce membrane forces per unit width <c>[N_xx, N_yy, N_xy]</c> (N/m).
    /// </summary>
    public (double Nxx, double Nyy, double Nxy) ComputeMembraneForces(double exx, double eyy, double gxy)
    {
        double t = ThicknessMeters;
        return (
            t * ((C00 * exx) + (C01 * eyy)),
            t * ((C01 * exx) + (C11 * eyy)),
            t * (C22 * gxy)
        );
    }

    /// <summary>
    /// Multiplies the bending constitutive matrix <c>D_b = (t^3/12) * C</c> by a 3-component curvature vector
    /// <c>[κ_xx, κ_yy, κ_xy]</c> to produce plate bending moments per unit width <c>[M_xx, M_yy, M_xy]</c> (N·m/m).
    /// </summary>
    public (double Mxx, double Myy, double Mxy) ComputeBendingMoments(double kxx, double kyy, double kxy)
    {
        double f = BendingFactor;
        return (
            f * ((C00 * kxx) + (C01 * kyy)),
            f * ((C01 * kxx) + (C11 * kyy)),
            f * (C22 * kxy)
        );
    }

    /// <summary>
    /// Multiplies the transverse shear constitutive matrix <c>D_s</c> by transverse shear strains
    /// <c>[γ_xz, γ_yz]</c> to produce transverse shear forces per unit width <c>[V_xz, V_yz]</c> (N/m).
    /// </summary>
    public (double Vxz, double Vyz) ComputeTransverseShears(double gxz, double gyz) =>
        (ShearDx * gxz, ShearDy * gyz);
}
