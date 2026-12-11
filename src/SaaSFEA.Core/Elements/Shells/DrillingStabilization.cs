namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Adds rank-sufficient, rigid-body-invariant in-plane drilling rotational stiffness (<c>θ_z</c>)
/// to a flat shell element's local stiffness matrix so coplanar 3D shell meshes remain non-singular
/// while preserving exact zero strain energy under rigid-body rotation and exact membrane patch tests.
/// </summary>
/// <remarks>
/// Implements the Hughes-Brezzi / MacNeal-Harder drilling penalty energy:
/// <c>Π_drill = 0.5 * α_d * G * t * A * [ (θ̄_z - ω_z)^2 + Σ (θ_zi - θ̄_z)^2 ]</c>,
/// where <c>ω_z = 0.5 * (∂v/∂x - ∂u/∂y)</c> is the continuum in-plane rotation evaluated at the element centroid
/// and <c>θ̄_z</c> is the mean nodal drilling rotation.
/// </remarks>
public static class DrillingStabilization
{
    /// <summary>
    /// Accumulates the drilling stabilization stiffness directly into the local shell stiffness matrix
    /// <paramref name="kLocal"/> (size <c>(6 * n) x (6 * n)</c>, row-major) with local DOF ordering
    /// <c>[u, v, w, θ_x, θ_y, θ_z]</c> per node.
    /// </summary>
    /// <param name="nodeCount">Number of corner nodes (3 or 4).</param>
    /// <param name="dNdxCentroid">Shape function X-derivatives <c>∂N_i/∂x</c> at the element centroid.</param>
    /// <param name="dNdyCentroid">Shape function Y-derivatives <c>∂N_i/∂y</c> at the element centroid.</param>
    /// <param name="areaSquareMeters">Element planar area <c>A</c> in m².</param>
    /// <param name="thicknessMeters">Element thickness <c>t</c> in meters.</param>
    /// <param name="shearModulusPa">In-plane shear modulus <c>G_xy</c> in Pa.</param>
    /// <param name="drillingFactor">Dimensionless stabilization factor <c>α_d &gt;= 0</c>.</param>
    /// <param name="kLocal">Target local stiffness matrix to accumulate into.</param>
    public static void AddDrillingStiffness(
        int nodeCount,
        ReadOnlySpan<double> dNdxCentroid,
        ReadOnlySpan<double> dNdyCentroid,
        double areaSquareMeters,
        double thicknessMeters,
        double shearModulusPa,
        double drillingFactor,
        Span<double> kLocal)
    {
        if (drillingFactor <= 0.0)
        {
            return;
        }

        int nDof = nodeCount * 6;
        double scale = drillingFactor * shearModulusPa * thicknessMeters * areaSquareMeters;
        double invN = 1.0 / nodeCount;

        // Term 1: scale * (θ̄_z - ω_z)^2 = scale * (g^T * d)^2
        // where ω_z = 0.5 * Σ (dN_i/dx * v_i - dN_i/dy * u_i)
        // so g[6*i + 0] = +0.5 * dN_i/dy  (u_i)
        //    g[6*i + 1] = -0.5 * dN_i/dx  (v_i)
        //    g[6*i + 5] = +1/n            (θ_zi)
        Span<double> g = stackalloc double[nDof];
        g.Clear();

        for (int i = 0; i < nodeCount; i++)
        {
            int b = i * 6;
            g[b + 0] = 0.5 * dNdyCentroid[i];
            g[b + 1] = -0.5 * dNdxCentroid[i];
            g[b + 5] = invN;
        }

        for (int r = 0; r < nDof; r++)
        {
            double gr = g[r];
            if (gr == 0.0)
            {
                continue;
            }

            int rowOffset = r * nDof;
            double sgr = scale * gr;
            for (int c = 0; c < nDof; c++)
            {
                double gc = g[c];
                if (gc != 0.0)
                {
                    kLocal[rowOffset + c] += sgr * gc;
                }
            }
        }

        // Term 2: scale * Σ_i (θ_zi - θ̄_z)^2
        // Matrix entry on drilling DOFs (5, 11, ...): scale * (δ_ij - 1/n)
        for (int i = 0; i < nodeCount; i++)
        {
            int ri = (i * 6) + 5;
            int rowOffset = ri * nDof;
            for (int j = 0; j < nodeCount; j++)
            {
                int cj = (j * 6) + 5;
                double delta = i == j ? 1.0 : 0.0;
                kLocal[rowOffset + cj] += scale * (delta - invN);
            }
        }
    }
}
