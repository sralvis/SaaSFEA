using System.Globalization;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Specifies the transverse reinforcement confinement type for an ACI 318-19 compression member.
/// </summary>
public enum Aci318ConfinementType
{
    /// <summary>Tied column (<c>phi_c = 0.65</c>, <c>P_n,max = 0.80 * P_0</c> per ACI 318-19 Tables 21.2.2 and 22.4.2.1).</summary>
    Tied = 0,

    /// <summary>Spiral column (<c>phi_c = 0.75</c>, <c>P_n,max = 0.85 * P_0</c> per ACI 318-19 Tables 21.2.2 and 22.4.2.1).</summary>
    Spiral = 1,
}

/// <summary>
/// Classifies a reinforced concrete section based on net tensile strain <c>epsilon_t</c> per ACI 318-19 Table 21.2.2.
/// </summary>
public enum Aci318SectionClassification
{
    /// <summary>Tension-controlled section (<c>epsilon_t &gt;= epsilon_ty + 0.003</c>, <c>phi = 0.90</c>).</summary>
    TensionControlled = 0,

    /// <summary>Transition section (<c>epsilon_ty &lt; epsilon_t &lt; epsilon_ty + 0.003</c>).</summary>
    Transition = 1,

    /// <summary>Compression-controlled section (<c>epsilon_t &lt;= epsilon_ty</c>).</summary>
    CompressionControlled = 2,
}

/// <summary>
/// Provides ACI 318-19 material constants, Whitney stress-block factor <c>beta_1</c>, and strength reduction factor <c>phi</c>.
/// </summary>
public static class Aci318CodeParameters
{
    /// <summary>Maximum usable compressive strain at the extreme concrete compression fiber (<c>epsilon_cu = 0.003</c>, Section 22.2.2.1).</summary>
    public const double UltimateConcreteStrain = 0.003;

    /// <summary>Strength reduction factor for one-way shear and torsion (<c>phi_v = 0.75</c>, Table 21.2.1).</summary>
    public const double PhiShear = 0.75;

    /// <summary>Strength reduction factor for tension-controlled sections (<c>phi = 0.90</c>, Table 21.2.2).</summary>
    public const double PhiTensionControlled = 0.90;

    /// <summary>Strength reduction factor for compression-controlled tied members (<c>phi = 0.65</c>, Table 21.2.2).</summary>
    public const double PhiCompressionTied = 0.65;

    /// <summary>Strength reduction factor for compression-controlled spiral members (<c>phi = 0.75</c>, Table 21.2.2).</summary>
    public const double PhiCompressionSpiral = 0.75;

    /// <summary>Maximum axial strength factor for tied columns (<c>0.80</c>, Table 22.4.2.1).</summary>
    public const double MaxAxialFactorTied = 0.80;

    /// <summary>Maximum axial strength factor for spiral columns (<c>0.85</c>, Table 22.4.2.1).</summary>
    public const double MaxAxialFactorSpiral = 0.85;

    /// <summary>Default reinforcing steel modulus of elasticity (<c>E_s = 29,000 ksi</c>, Section 20.2.2.2).</summary>
    public static Stress DefaultSteelElasticModulus { get; } = Stress.FromKsi(29_000.0);

    /// <summary>Default Grade 60 reinforcing steel yield strength (<c>f_y = 60 ksi</c>).</summary>
    public static Stress DefaultSteelYieldStrength { get; } = Stress.FromKsi(60.0);

    /// <summary>
    /// Computes the Whitney equivalent rectangular stress block depth factor <c>beta_1</c>
    /// per ACI 318-19 Table 22.2.2.4.3.
    /// </summary>
    /// <param name="fc">Specified compressive strength of concrete (<c>f'c</c>).</param>
    public static double ComputeBeta1(Stress fc)
    {
        double fcPsi = fc.ToPsi();
        GeometryGuard.EnsurePositive(fcPsi, nameof(fc));

        if (fcPsi <= 4_000.0)
        {
            return 0.85;
        }

        if (fcPsi >= 8_000.0)
        {
            return 0.65;
        }

        return 0.85 - (0.05 * ((fcPsi - 4_000.0) / 1_000.0));
    }

    /// <summary>
    /// Computes the strength reduction factor <c>phi</c> and section classification from net tensile strain
    /// <c>epsilon_t</c> per ACI 318-19 Table 21.2.2.
    /// </summary>
    /// <param name="netTensileStrain">Net tensile strain in extreme tension steel (<c>epsilon_t</c>, positive in tension).</param>
    /// <param name="yieldStrain">Tension steel yield strain (<c>epsilon_ty = f_y / E_s</c>).</param>
    /// <param name="confinement">Confinement type (Tied or Spiral).</param>
    public static (double Phi, Aci318SectionClassification Classification) ComputePhi(
        double netTensileStrain,
        double yieldStrain,
        Aci318ConfinementType confinement = Aci318ConfinementType.Tied)
    {
        GeometryGuard.EnsureFinite(netTensileStrain);
        GeometryGuard.EnsurePositive(yieldStrain);

        double phiComp = confinement == Aci318ConfinementType.Spiral
            ? PhiCompressionSpiral
            : PhiCompressionTied;
        double tensionControlledLimit = yieldStrain + 0.003;

        if (netTensileStrain >= tensionControlledLimit)
        {
            return (PhiTensionControlled, Aci318SectionClassification.TensionControlled);
        }

        if (netTensileStrain <= yieldStrain)
        {
            return (phiComp, Aci318SectionClassification.CompressionControlled);
        }

        double phi = phiComp + ((PhiTensionControlled - phiComp) * ((netTensileStrain - yieldStrain) / 0.003));
        return (phi, Aci318SectionClassification.Transition);
    }

    /// <summary>
    /// Extracts concrete compressive strength <c>f'c</c> from a <see cref="Material"/>.
    /// </summary>
    internal static Stress ExtractConcreteStrength(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);

        if (!material.CompressiveStrength.HasValue || material.CompressiveStrength.Value.Pascals <= 0.0)
        {
            throw new ArgumentException(
                $"Material '{material.Name}' must specify a positive CompressiveStrength (f'c) for ACI 318-19 design.",
                nameof(material));
        }

        return material.CompressiveStrength.Value;
    }
}

/// <summary>
/// Specifies cross-section geometry, reinforcement, and material parameters for an ACI 318-19 reinforced concrete beam check.
/// </summary>
public sealed record Aci318BeamParameters
{
    /// <summary>Gets the web width (<c>b_w</c>) of the beam.</summary>
    public required Length WebWidth { get; init; }

    /// <summary>Gets the optional effective flange width (<c>b_f</c>) for T-beams; defaults to <see cref="WebWidth"/>.</summary>
    public Length? EffectiveFlangeWidth { get; init; }

    /// <summary>Gets the optional flange thickness (<c>h_f</c>) for T-beams.</summary>
    public Length? FlangeThickness { get; init; }

    /// <summary>Gets the overall section depth (<c>h</c>).</summary>
    public required Length OverallDepth { get; init; }

    /// <summary>Gets the effective depth from extreme compression fiber to centroid of tension steel (<c>d</c>).</summary>
    public required Length EffectiveDepth { get; init; }

    /// <summary>Gets the depth from extreme compression fiber to extreme layer of tension steel (<c>d_t</c>); defaults to <see cref="EffectiveDepth"/>.</summary>
    public Length? ExtremeTensionDepth { get; init; }

    /// <summary>Gets the area of longitudinal tension reinforcement (<c>A_s</c>).</summary>
    public required Area TensionSteelArea { get; init; }

    /// <summary>Gets the optional area of longitudinal compression reinforcement (<c>A'_s</c>).</summary>
    public Area CompressionSteelArea { get; init; } = Area.Zero;

    /// <summary>Gets the depth from extreme compression fiber to centroid of compression reinforcement (<c>d'</c>).</summary>
    public Length CompressionSteelDepth { get; init; } = Length.Zero;

    /// <summary>Gets the specified yield strength of longitudinal reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress SteelYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the modulus of elasticity of reinforcement (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>Gets the lightweight concrete modification factor (<c>lambda</c>, default 1.0 for normalweight concrete).</summary>
    public double LightweightFactorLambda { get; init; } = 1.0;

    /// <summary>Gets the area of shear reinforcement within spacing <c>s</c> (<c>A_v</c>, default 0).</summary>
    public Area StirrupArea { get; init; } = Area.Zero;

    /// <summary>Gets the center-to-center spacing of transverse shear reinforcement (<c>s</c>, default 0 when no stirrups).</summary>
    public Length StirrupSpacing { get; init; } = Length.Zero;

    /// <summary>Gets the optional yield strength of transverse shear reinforcement (<c>f_yt</c>); defaults to <see cref="SteelYieldStrength"/>.</summary>
    public Stress? StirrupYieldStrength { get; init; }

    /// <summary>Gets whether displaced concrete area (<c>0.85 f'c A'_s</c>) is deducted from compression steel force (default true).</summary>
    public bool DeductDisplacedConcreteInCompressionSteel { get; init; } = true;

    /// <summary>Validates all beam geometric and reinforcement parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(WebWidth);
        GeometryGuard.EnsurePositive(OverallDepth);
        GeometryGuard.EnsurePositive(EffectiveDepth);
        GeometryGuard.EnsureNonNegative(TensionSteelArea);
        GeometryGuard.EnsureNonNegative(CompressionSteelArea);
        GeometryGuard.EnsureNonNegative(CompressionSteelDepth);
        GeometryGuard.EnsurePositive(SteelYieldStrength.Pascals, nameof(SteelYieldStrength));
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));
        GeometryGuard.EnsurePositive(LightweightFactorLambda);
        GeometryGuard.EnsureNonNegative(StirrupArea);
        GeometryGuard.EnsureNonNegative(StirrupSpacing);

        if (EffectiveDepth.Meters > OverallDepth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(EffectiveDepth), "Effective depth (d) cannot exceed overall depth (h).");
        }

        if (ExtremeTensionDepth.HasValue)
        {
            GeometryGuard.EnsurePositive(ExtremeTensionDepth.Value, nameof(ExtremeTensionDepth));
            if (ExtremeTensionDepth.Value.Meters > OverallDepth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(ExtremeTensionDepth), "Extreme tension depth (d_t) cannot exceed overall depth (h).");
            }
        }

        if (EffectiveFlangeWidth.HasValue)
        {
            GeometryGuard.EnsurePositive(EffectiveFlangeWidth.Value, nameof(EffectiveFlangeWidth));
            if (EffectiveFlangeWidth.Value.Meters < WebWidth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(EffectiveFlangeWidth), "Effective flange width (b_f) cannot be less than web width (b_w).");
            }
        }

        if (FlangeThickness.HasValue)
        {
            GeometryGuard.EnsurePositive(FlangeThickness.Value, nameof(FlangeThickness));
            if (FlangeThickness.Value.Meters > OverallDepth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(FlangeThickness), "Flange thickness (h_f) cannot exceed overall depth (h).");
            }
        }

        if (CompressionSteelArea.SquareMeters > 0.0 && CompressionSteelDepth.Meters >= EffectiveDepth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(CompressionSteelDepth), "Compression steel depth (d') must be less than effective depth (d).");
        }

        if (StirrupYieldStrength.HasValue)
        {
            GeometryGuard.EnsurePositive(StirrupYieldStrength.Value.Pascals, nameof(StirrupYieldStrength));
        }
    }
}

/// <summary>
/// Represents a single layer of longitudinal reinforcement in a reinforced concrete column cross-section.
/// </summary>
/// <param name="DepthFromCompressionFace">Distance from the extreme concrete compression fiber to the bar layer centroid (<c>d_i</c>).</param>
/// <param name="SteelArea">Total cross-sectional area of bars in this layer (<c>A_si</c>).</param>
public sealed record Aci318ColumnReinforcementLayer(Length DepthFromCompressionFace, Area SteelArea);

/// <summary>
/// Specifies cross-section geometry, reinforcement layout, and material parameters for an ACI 318-19 reinforced concrete column check.
/// </summary>
public sealed record Aci318ColumnParameters
{
    /// <summary>Gets the rectangular column width perpendicular to bending (<c>b</c>).</summary>
    public required Length Width { get; init; }

    /// <summary>Gets the rectangular column depth in the plane of bending (<c>h</c>).</summary>
    public required Length Depth { get; init; }

    /// <summary>Gets the transverse confinement type (Tied or Spiral).</summary>
    public Aci318ConfinementType ConfinementType { get; init; } = Aci318ConfinementType.Tied;

    /// <summary>Gets the longitudinal reinforcement layers measured from the extreme compression face.</summary>
    public required IReadOnlyList<Aci318ColumnReinforcementLayer> ReinforcementLayers { get; init; }

    /// <summary>Gets the specified yield strength of longitudinal reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress SteelYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the modulus of elasticity of reinforcement (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>
    /// Creates a symmetrically reinforced rectangular column with equal top and bottom reinforcement layers
    /// (and optional evenly spaced intermediate layers).
    /// </summary>
    /// <param name="width">Column width (<c>b</c>).</param>
    /// <param name="depth">Column depth in the plane of bending (<c>h</c>).</param>
    /// <param name="coverToBarCentroid">Distance from face to outer bar centroid (<c>d'</c>).</param>
    /// <param name="totalSteelArea">Total longitudinal steel area (<c>A_st</c>).</param>
    /// <param name="numberOfLayers">Number of bar layers across the depth (&gt;= 2, default 2).</param>
    /// <param name="confinement">Confinement type (Tied or Spiral).</param>
    /// <param name="steelYieldStrength">Optional steel yield strength (default 60 ksi).</param>
    public static Aci318ColumnParameters CreateSymmetricRectangular(
        Length width,
        Length depth,
        Length coverToBarCentroid,
        Area totalSteelArea,
        int numberOfLayers = 2,
        Aci318ConfinementType confinement = Aci318ConfinementType.Tied,
        Stress? steelYieldStrength = null)
    {
        GeometryGuard.EnsurePositive(width);
        GeometryGuard.EnsurePositive(depth);
        GeometryGuard.EnsurePositive(coverToBarCentroid);
        GeometryGuard.EnsurePositive(totalSteelArea);

        if (numberOfLayers < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(numberOfLayers), "At least 2 reinforcement layers are required.");
        }

        if (2.0 * coverToBarCentroid.Meters >= depth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(coverToBarCentroid), "Twice the cover to bar centroid must be less than column depth.");
        }

        var layers = new List<Aci318ColumnReinforcementLayer>(numberOfLayers);
        double areaPerLayer = totalSteelArea.SquareMeters / numberOfLayers;
        double dMin = coverToBarCentroid.Meters;
        double dMax = depth.Meters - coverToBarCentroid.Meters;

        for (int i = 0; i < numberOfLayers; i++)
        {
            double frac = (double)i / (numberOfLayers - 1);
            double di = dMin + (frac * (dMax - dMin));
            layers.Add(new Aci318ColumnReinforcementLayer(Length.FromMeters(di), Area.FromSquareMeters(areaPerLayer)));
        }

        return new Aci318ColumnParameters
        {
            Width = width,
            Depth = depth,
            ConfinementType = confinement,
            ReinforcementLayers = layers,
            SteelYieldStrength = steelYieldStrength ?? Aci318CodeParameters.DefaultSteelYieldStrength,
        };
    }

    /// <summary>Validates all column geometric and reinforcement parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Width);
        GeometryGuard.EnsurePositive(Depth);
        GeometryGuard.EnsurePositive(SteelYieldStrength.Pascals, nameof(SteelYieldStrength));
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));

        if (ReinforcementLayers is null || ReinforcementLayers.Count == 0)
        {
            throw new ArgumentException("At least one reinforcement layer is required for column interaction analysis.", nameof(ReinforcementLayers));
        }

        double totalAs = 0.0;
        for (int i = 0; i < ReinforcementLayers.Count; i++)
        {
            Aci318ColumnReinforcementLayer layer = ReinforcementLayers[i];
            GeometryGuard.EnsurePositive(layer.DepthFromCompressionFace, $"ReinforcementLayers[{i}].DepthFromCompressionFace");
            GeometryGuard.EnsurePositive(layer.SteelArea, $"ReinforcementLayers[{i}].SteelArea");

            if (layer.DepthFromCompressionFace.Meters >= Depth.Meters)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ReinforcementLayers),
                    $"Reinforcement layer {i} depth ({layer.DepthFromCompressionFace.Meters:G4} m) must be less than column depth ({Depth.Meters:G4} m).");
            }

            totalAs += layer.SteelArea.SquareMeters;
        }

        if (totalAs >= Width.Meters * Depth.Meters)
        {
            throw new ArgumentException("Total reinforcement area cannot equal or exceed gross concrete area.", nameof(ReinforcementLayers));
        }
    }
}

/// <summary>
/// Represents factored demands for an ACI 318-19 reinforced concrete beam check.
/// </summary>
public sealed record Aci318BeamDemands
{
    /// <summary>Gets the factored bending moment magnitude (<c>M_u &gt;= 0</c>).</summary>
    public Moment FactoredMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the factored shear force magnitude (<c>V_u &gt;= 0</c>).</summary>
    public Force FactoredShear { get; init; } = Force.Zero;

    /// <summary>Gets the optional factored axial force (<c>N_u</c>, positive in compression, negative in tension).</summary>
    public Force FactoredAxialForce { get; init; } = Force.Zero;

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>
    /// Extracts governing factored beam demands from a solved <see cref="MemberResult"/>.
    /// </summary>
    public static Aci318BeamDemands FromMemberResult(MemberResult memberResult, string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(memberResult);

        // In FEA solver convention, AxialForce is positive in tension, negative in compression.
        // ACI 318-19 Nu is positive in compression.
        double minAxial = memberResult.MinAxialForce.Newtons;
        double maxAxial = memberResult.MaxAxialForce.Newtons;
        double governingAxialFea = Math.Abs(minAxial) >= Math.Abs(maxAxial) ? minAxial : maxAxial;

        return new Aci318BeamDemands
        {
            FactoredMoment = memberResult.MaxAbsMomentZ,
            FactoredShear = memberResult.MaxAbsShearY,
            FactoredAxialForce = Force.FromNewtons(-governingAxialFea),
            LoadCombinationId = loadCombinationId,
        };
    }
}

/// <summary>
/// Represents factored demands for an ACI 318-19 reinforced concrete column P-M interaction check.
/// </summary>
public sealed record Aci318ColumnDemands
{
    /// <summary>Gets the factored axial force (<c>P_u</c>, positive in compression, negative in tension).</summary>
    public Force FactoredAxialForce { get; init; } = Force.Zero;

    /// <summary>Gets the factored bending moment magnitude (<c>M_u &gt;= 0</c>).</summary>
    public Moment FactoredMoment { get; init; } = Moment.Zero;

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>
    /// Extracts governing factored column demands from a solved <see cref="MemberResult"/>.
    /// </summary>
    public static Aci318ColumnDemands FromMemberResult(MemberResult memberResult, string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(memberResult);

        double minAxial = memberResult.MinAxialForce.Newtons;
        double maxAxial = memberResult.MaxAxialForce.Newtons;
        double governingAxialFea = Math.Abs(minAxial) >= Math.Abs(maxAxial) ? minAxial : maxAxial;

        return new Aci318ColumnDemands
        {
            FactoredAxialForce = Force.FromNewtons(-governingAxialFea),
            FactoredMoment = memberResult.MaxAbsMomentZ,
            LoadCombinationId = loadCombinationId,
        };
    }
}

/// <summary>
/// Formatting helpers for ACI 318-19 calculation traces.
/// </summary>
internal static class Aci318Format
{
    public static string Fmt(double value, string format = "F3") =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
