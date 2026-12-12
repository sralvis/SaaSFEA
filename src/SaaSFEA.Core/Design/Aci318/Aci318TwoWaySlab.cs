using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Classifies the column-slab joint location for ACI 318-19 Section 22.6 two-way punching shear checks.
/// </summary>
public enum Aci318ColumnLocation
{
    /// <summary>Interior column with a 4-sided critical perimeter (<c>alpha_s = 40</c>, Section 22.6.5.3).</summary>
    Interior = 0,

    /// <summary>Edge column with a 3-sided critical perimeter (<c>alpha_s = 30</c>, Section 22.6.5.3).</summary>
    Edge = 1,

    /// <summary>Corner column with a 2-sided critical perimeter (<c>alpha_s = 20</c>, Section 22.6.5.3).</summary>
    Corner = 2,
}

/// <summary>
/// Represents the Wood-Armer orthogonal design moments per unit width (<c>M_x^*, M_y^*</c>)
/// transformed from Plate/Shell finite element bending and twisting moments (<c>M_x, M_y, M_xy</c>).
/// </summary>
/// <remarks>
/// Sign convention: positive moments produce bottom-face tension (sagging); negative moments produce
/// top-face tension (hogging). Consequently <see cref="BottomMomentXNmPerM"/> and <see cref="BottomMomentYNmPerM"/>
/// are always non-negative (<c>&gt;= 0</c>), and <see cref="TopMomentXNmPerM"/> and <see cref="TopMomentYNmPerM"/>
/// are always non-positive (<c>&lt;= 0</c>).
/// </remarks>
/// <param name="InputMxNmPerM">Input bending moment per unit width <c>M_x</c> (N·m/m).</param>
/// <param name="InputMyNmPerM">Input bending moment per unit width <c>M_y</c> (N·m/m).</param>
/// <param name="InputMxyNmPerM">Input twisting moment per unit width <c>M_xy</c> (N·m/m).</param>
/// <param name="BottomMomentXNmPerM">Bottom-face X-direction design moment <c>M_x,bot^* &gt;= 0</c> (N·m/m).</param>
/// <param name="BottomMomentYNmPerM">Bottom-face Y-direction design moment <c>M_y,bot^* &gt;= 0</c> (N·m/m).</param>
/// <param name="TopMomentXNmPerM">Top-face X-direction design moment <c>M_x,top^* &lt;= 0</c> (N·m/m).</param>
/// <param name="TopMomentYNmPerM">Top-face Y-direction design moment <c>M_y,top^* &lt;= 0</c> (N·m/m).</param>
/// <param name="Trace">Step-by-step calculation trace with Wood-Armer citations.</param>
public sealed record WoodArmerMoments(
    double InputMxNmPerM,
    double InputMyNmPerM,
    double InputMxyNmPerM,
    double BottomMomentXNmPerM,
    double BottomMomentYNmPerM,
    double TopMomentXNmPerM,
    double TopMomentYNmPerM,
    CalculationTrace Trace)
{
    /// <summary>Gets the bottom X-direction design moment in <c>kip-ft/ft</c>.</summary>
    public double BottomMomentXKipFtPerFt => BottomMomentXNmPerM / UnitFactors.KipToNewton;

    /// <summary>Gets the bottom Y-direction design moment in <c>kip-ft/ft</c>.</summary>
    public double BottomMomentYKipFtPerFt => BottomMomentYNmPerM / UnitFactors.KipToNewton;

    /// <summary>Gets the top X-direction design moment (signed, <c>&lt;= 0</c>) in <c>kip-ft/ft</c>.</summary>
    public double TopMomentXKipFtPerFt => TopMomentXNmPerM / UnitFactors.KipToNewton;

    /// <summary>Gets the top Y-direction design moment (signed, <c>&lt;= 0</c>) in <c>kip-ft/ft</c>.</summary>
    public double TopMomentYKipFtPerFt => TopMomentYNmPerM / UnitFactors.KipToNewton;

    /// <summary>Gets the positive magnitude of the top X-direction design moment (<c>|M_x,top^*|</c>) in N·m/m.</summary>
    public double TopMomentXMagnitudeNmPerM => Math.Abs(TopMomentXNmPerM);

    /// <summary>Gets the positive magnitude of the top Y-direction design moment (<c>|M_y,top^*|</c>) in N·m/m.</summary>
    public double TopMomentYMagnitudeNmPerM => Math.Abs(TopMomentYNmPerM);
}

/// <summary>
/// Specifies slab thickness, concrete cover, reinforcement bar sizes, and material properties
/// for ACI 318-19 two-way slab Wood-Armer flexural reinforcement design.
/// </summary>
public sealed record Aci318TwoWaySlabParameters
{
    /// <summary>Gets the overall slab thickness (<c>h</c>).</summary>
    public required Length SlabThickness { get; init; }

    /// <summary>Gets the clear concrete cover to the outer flexural reinforcement layer (<c>c_c</c>, default 0.75 in per Table 20.5.1.3.1).</summary>
    public Length ClearCover { get; init; } = Length.FromInches(0.75);

    /// <summary>Gets the reinforcing bar size used for X-direction slab flexural reinforcement (default #5).</summary>
    public Aci318RebarSize BarSizeX { get; init; } = Aci318RebarCatalog.No5;

    /// <summary>Gets the reinforcing bar size used for Y-direction slab flexural reinforcement (default #5).</summary>
    public Aci318RebarSize BarSizeY { get; init; } = Aci318RebarCatalog.No5;

    /// <summary>
    /// Gets whether X-direction bars are placed in the outer layer (closer to the tension face, larger effective depth <c>d_x</c>)
    /// with Y-direction bars in the inner layer (default true).
    /// </summary>
    public bool IsXBarOuterLayer { get; init; } = true;

    /// <summary>Gets an optional explicit effective depth for X-direction reinforcement (<c>d_x</c>).</summary>
    public Length? EffectiveDepthXOverride { get; init; }

    /// <summary>Gets an optional explicit effective depth for Y-direction reinforcement (<c>d_y</c>).</summary>
    public Length? EffectiveDepthYOverride { get; init; }

    /// <summary>Gets the specified yield strength of slab reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress SteelYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the modulus of elasticity of slab reinforcement (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>
    /// Gets whether ACI 318-19 Table 8.6.1.1 minimum shrinkage/temperature reinforcement is also enforced
    /// on zero-moment faces (default false: minimum steel is enforced on any face with nonzero design moment).
    /// </summary>
    public bool EnforceMinimumSteelOnZeroMomentFace { get; init; }

    /// <summary>Gets the practical rounding increment for recommended center-to-center bar spacing (default 0.5 in).</summary>
    public Length SpacingRoundingIncrement { get; init; } = Length.FromInches(0.5);

    /// <summary>Validates all two-way slab geometry and reinforcement parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(SlabThickness);
        GeometryGuard.EnsureNonNegative(ClearCover);
        ArgumentNullException.ThrowIfNull(BarSizeX);
        ArgumentNullException.ThrowIfNull(BarSizeY);
        GeometryGuard.EnsurePositive(SteelYieldStrength.Pascals, nameof(SteelYieldStrength));
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));
        GeometryGuard.EnsurePositive(SpacingRoundingIncrement);

        Length dx = ResolveEffectiveDepthX();
        Length dy = ResolveEffectiveDepthY();
        GeometryGuard.EnsurePositive(dx, nameof(EffectiveDepthXOverride));
        GeometryGuard.EnsurePositive(dy, nameof(EffectiveDepthYOverride));

        if (dx.Meters >= SlabThickness.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(EffectiveDepthXOverride), "Effective depth d_x must be less than slab thickness h.");
        }

        if (dy.Meters >= SlabThickness.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(EffectiveDepthYOverride), "Effective depth d_y must be less than slab thickness h.");
        }
    }

    /// <summary>Resolves the effective flexural depth for X-direction bars (<c>d_x</c>).</summary>
    public Length ResolveEffectiveDepthX()
    {
        if (EffectiveDepthXOverride.HasValue)
        {
            return EffectiveDepthXOverride.Value;
        }

        double hIn = SlabThickness.ToInches();
        double ccIn = ClearCover.ToInches();
        double dbxIn = BarSizeX.Diameter.ToInches();
        double dbyIn = BarSizeY.Diameter.ToInches();
        double dxIn = IsXBarOuterLayer
            ? hIn - ccIn - (0.5 * dbxIn)
            : hIn - ccIn - dbyIn - (0.5 * dbxIn);
        return Length.FromInches(dxIn);
    }

    /// <summary>Resolves the effective flexural depth for Y-direction bars (<c>d_y</c>).</summary>
    public Length ResolveEffectiveDepthY()
    {
        if (EffectiveDepthYOverride.HasValue)
        {
            return EffectiveDepthYOverride.Value;
        }

        double hIn = SlabThickness.ToInches();
        double ccIn = ClearCover.ToInches();
        double dbxIn = BarSizeX.Diameter.ToInches();
        double dbyIn = BarSizeY.Diameter.ToInches();
        double dyIn = IsXBarOuterLayer
            ? hIn - ccIn - dbxIn - (0.5 * dbyIn)
            : hIn - ccIn - (0.5 * dbyIn);
        return Length.FromInches(dyIn);
    }
}

/// <summary>
/// Flexural reinforcement design and bar spacing results for a single slab face and direction
/// (Bottom X, Bottom Y, Top X, or Top Y).
/// </summary>
public sealed record Aci318SlabReinforcementLayerResult(
    string LayerLabel,
    double DesignMomentMagnitudeNmPerM,
    Length EffectiveDepth,
    double StrengthRequiredSteelAreaPerFootIn2,
    double MinimumSteelAreaPerFootIn2,
    double GoverningSteelAreaPerFootIn2,
    double GoverningSteelAreaPerMeterMm2,
    Aci318RebarSize BarSize,
    Length MaxAllowedSpacing,
    Length ExactRequiredSpacing,
    Length RecommendedSpacing,
    double ProvidedSteelAreaPerFootIn2,
    double NetTensileStrain,
    bool IsTensionControlled,
    bool IsAdequate,
    string Callout);

/// <summary>
/// Complete Wood-Armer orthogonal flexural transformation and ACI 318-19 slab reinforcement spacing results
/// for all four orthogonal layers (Bottom X, Bottom Y, Top X, Top Y).
/// </summary>
public sealed record Aci318SlabFlexureResult(
    WoodArmerMoments WoodArmerMoments,
    double MinimumSteelRatioRhoMin,
    Length MaxBarSpacing,
    Aci318SlabReinforcementLayerResult BottomX,
    Aci318SlabReinforcementLayerResult BottomY,
    Aci318SlabReinforcementLayerResult TopX,
    Aci318SlabReinforcementLayerResult TopY,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Specifies column-slab joint geometry and material modifiers for an ACI 318-19 Section 22.6
/// two-way punching shear check.
/// </summary>
public sealed record Aci318PunchingShearParameters
{
    /// <summary>Gets the column-slab joint location (Interior, Edge, or Corner).</summary>
    public required Aci318ColumnLocation ColumnLocation { get; init; }

    /// <summary>
    /// Gets the column dimension parallel to the span in direction 1 (<c>c_1</c>).
    /// For an edge column, <c>c_1</c> is perpendicular to the free slab edge.
    /// </summary>
    public required Length ColumnDimensionC1 { get; init; }

    /// <summary>
    /// Gets the column dimension perpendicular to direction 1 (<c>c_2</c>).
    /// For an edge column, <c>c_2</c> is parallel to the free slab edge.
    /// </summary>
    public required Length ColumnDimensionC2 { get; init; }

    /// <summary>Gets the average effective flexural depth of the slab (<c>d</c>) around the column.</summary>
    public required Length EffectiveDepth { get; init; }

    /// <summary>Gets the lightweight concrete modification factor (<c>lambda</c>, default 1.0 for normalweight concrete).</summary>
    public double LightweightFactorLambda { get; init; } = 1.0;

    /// <summary>
    /// Gets whether the ACI 318-19 Section 22.5.5.1.3 size effect modification factor <c>lambda_s</c>
    /// is applied to <c>v_c</c> (default true per ACI 318-19 Table 22.6.5.2; set false when minimum
    /// shear reinforcement is provided or comparing with pre-2019 ACI SP-17 examples where <c>lambda_s = 1.0</c>).
    /// </summary>
    public bool ApplySizeEffectFactor { get; init; } = true;

    /// <summary>
    /// Gets whether the input unbalanced moment <c>M_u1</c> is reported at the column centerline rather than
    /// the centroid of the critical section (default false). When true for Edge/Corner columns, the moment is
    /// shifted to the critical section centroid by subtracting <c>V_u * (c_CD - c_1/2)</c>.
    /// </summary>
    public bool IsUnbalancedMomentAtColumnCenterline { get; init; }

    /// <summary>Validates all punching shear geometry and material parameters.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(ColumnLocation))
        {
            throw new ArgumentOutOfRangeException(nameof(ColumnLocation), "Unsupported column location.");
        }

        GeometryGuard.EnsurePositive(ColumnDimensionC1);
        GeometryGuard.EnsurePositive(ColumnDimensionC2);
        GeometryGuard.EnsurePositive(EffectiveDepth);
        GeometryGuard.EnsurePositive(LightweightFactorLambda);
    }
}

/// <summary>
/// Represents factored punching shear and unbalanced moment demands at a column-slab joint.
/// </summary>
public sealed record Aci318PunchingShearDemands
{
    /// <summary>Gets the factored vertical punching shear force transferred from slab to column (<c>V_u &gt;= 0</c>).</summary>
    public required Force FactoredShear { get; init; }

    /// <summary>
    /// Gets the factored unbalanced moment transferred in direction 1 (<c>M_u1</c>, about the axis parallel to <c>c_2</c>).
    /// For an edge column, positive <c>M_u1</c> represents gravity slab negative moment causing downward shear on the interior face AB.
    /// </summary>
    public Moment UnbalancedMoment1 { get; init; } = Moment.Zero;

    /// <summary>
    /// Gets the optional orthogonal factored unbalanced moment transferred in direction 2 (<c>M_u2</c>, about the axis parallel to <c>c_1</c>).
    /// </summary>
    public Moment UnbalancedMoment2 { get; init; } = Moment.Zero;

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>Validates all punching shear demand inputs.</summary>
    public void Validate()
    {
        GeometryGuard.EnsureNonNegative(FactoredShear.Newtons, nameof(FactoredShear));
        GeometryGuard.EnsureFinite(UnbalancedMoment1.NewtonMeters, nameof(UnbalancedMoment1));
        GeometryGuard.EnsureFinite(UnbalancedMoment2.NewtonMeters, nameof(UnbalancedMoment2));
    }
}

/// <summary>
/// Complete results of an ACI 318-19 Section 22.6 two-way punching shear check including critical perimeter,
/// concrete shear capacity, unbalanced moment transfer factors (<c>gamma_v</c>), polar moment of inertia (<c>J_c</c>),
/// and governing shear stress DCR.
/// </summary>
public sealed record Aci318PunchingShearResult(
    Aci318ColumnLocation ColumnLocation,
    Length EffectiveDepthD,
    Length CriticalSectionB1,
    Length CriticalSectionB2,
    Length CriticalPerimeterB0,
    double ColumnAspectRatioBeta,
    double AlphaS,
    double SizeEffectFactorLambdaS,
    Stress ConcreteShearStressVc1,
    Stress ConcreteShearStressVc2,
    Stress ConcreteShearStressVc3,
    Stress GoverningConcreteShearStressVc,
    Stress DesignConcreteShearStressPhiVc,
    Force ConcreteShearCapacityVc,
    Force DesignConcreteShearCapacityPhiVc,
    double FlexureTransferFactorGammaF1,
    double ShearTransferFactorGammaV1,
    double PolarMomentOfInertiaJc1In4,
    Length CentroidDistanceCab1,
    Length CentroidDistanceCcd1,
    double FlexureTransferFactorGammaF2,
    double ShearTransferFactorGammaV2,
    double PolarMomentOfInertiaJc2In4,
    Length CentroidDistanceCab2,
    Length CentroidDistanceCcd2,
    Moment EffectiveUnbalancedMoment1,
    Moment EffectiveUnbalancedMoment2,
    Stress DirectShearStress,
    Stress MomentTransferShearStress1,
    Stress MomentTransferShearStress2,
    Stress InteriorFaceShearStress,
    Stress ExteriorFaceShearStress,
    Stress MaxFactoredShearStress,
    double GoverningDcr,
    bool IsPassing,
    bool RequiresShearReinforcement,
    bool ExceedsMaxStudShearLimit,
    CalculationTrace Trace);

/// <summary>
/// Implements Wood-Armer orthogonal design moment transformation for Plate/Shell FEA results,
/// ACI 318-19 two-way slab flexural reinforcement spacing per unit width, and ACI 318-19 Section 22.6
/// two-way punching shear checks for interior, edge, and corner column-slab joints.
/// </summary>
public static class Aci318TwoWaySlab
{
    /// <summary>Maximum <c>sqrt(f'c)</c> allowed by ACI 318-19 Section 22.6.3.1 (100 psi).</summary>
    private const double MaxSqrtFcPsi = 100.0;

    /// <summary>Conversion factor from <c>in^2/ft</c> to <c>mm^2/m</c>.</summary>
    private const double SquareInchPerFootToSquareMmPerMeter =
        (UnitFactors.InchToMeter * UnitFactors.InchToMeter / UnitFactors.FootToMeter) * 1e6;

    /// <summary>
    /// Transforms Plate/Shell FEA bending and twisting moments per unit width (<c>M_x, M_y, M_xy</c> in N·m/m)
    /// into orthogonal bottom and top design moments (<c>M_x^*, M_y^*</c>) using the Wood (1968) / Armer (1968) equations.
    /// </summary>
    /// <param name="mxNmPerM">Bending moment per unit width <c>M_x</c> (N·m/m; positive = bottom tension).</param>
    /// <param name="myNmPerM">Bending moment per unit width <c>M_y</c> (N·m/m; positive = bottom tension).</param>
    /// <param name="mxyNmPerM">Twisting moment per unit width <c>M_xy</c> (N·m/m).</param>
    public static WoodArmerMoments TransformWoodArmer(
        double mxNmPerM,
        double myNmPerM,
        double mxyNmPerM)
    {
        GeometryGuard.EnsureFinite(mxNmPerM, nameof(mxNmPerM));
        GeometryGuard.EnsureFinite(myNmPerM, nameof(myNmPerM));
        GeometryGuard.EnsureFinite(mxyNmPerM, nameof(mxyNmPerM));

        double absMxy = Math.Abs(mxyNmPerM);

        // Bottom reinforcement (positive / sagging design moments >= 0)
        double mxb = mxNmPerM + absMxy;
        double myb = myNmPerM + absMxy;
        double mxBot;
        double myBot;
        string bottomCase;

        if (mxb >= 0.0 && myb >= 0.0)
        {
            mxBot = mxb;
            myBot = myb;
            bottomCase = "Standard (M_x + |M_xy| >= 0 and M_y + |M_xy| >= 0)";
        }
        else if (mxb < 0.0 && myb >= 0.0)
        {
            mxBot = 0.0;
            myBot = Math.Max(0.0, myNmPerM + Math.Abs((mxyNmPerM * mxyNmPerM) / mxNmPerM));
            bottomCase = "Adjusted Y (M_x + |M_xy| < 0 -> M_x,bot* = 0, M_y,bot* = max(0, M_y + |M_xy^2 / M_x|))";
        }
        else if (myb < 0.0 && mxb >= 0.0)
        {
            myBot = 0.0;
            mxBot = Math.Max(0.0, mxNmPerM + Math.Abs((mxyNmPerM * mxyNmPerM) / myNmPerM));
            bottomCase = "Adjusted X (M_y + |M_xy| < 0 -> M_y,bot* = 0, M_x,bot* = max(0, M_x + |M_xy^2 / M_y|))";
        }
        else
        {
            mxBot = 0.0;
            myBot = 0.0;
            bottomCase = "No bottom tension (M_x + |M_xy| < 0 and M_y + |M_xy| < 0)";
        }

        // Top reinforcement (negative / hogging design moments <= 0)
        double mxt = mxNmPerM - absMxy;
        double myt = myNmPerM - absMxy;
        double mxTop;
        double myTop;
        string topCase;

        if (mxt <= 0.0 && myt <= 0.0)
        {
            mxTop = mxt;
            myTop = myt;
            topCase = "Standard (M_x - |M_xy| <= 0 and M_y - |M_xy| <= 0)";
        }
        else if (mxt > 0.0 && myt <= 0.0)
        {
            mxTop = 0.0;
            myTop = Math.Min(0.0, myNmPerM - Math.Abs((mxyNmPerM * mxyNmPerM) / mxNmPerM));
            topCase = "Adjusted Y (M_x - |M_xy| > 0 -> M_x,top* = 0, M_y,top* = min(0, M_y - |M_xy^2 / M_x|))";
        }
        else if (myt > 0.0 && mxt <= 0.0)
        {
            myTop = 0.0;
            mxTop = Math.Min(0.0, mxNmPerM - Math.Abs((mxyNmPerM * mxyNmPerM) / myNmPerM));
            topCase = "Adjusted X (M_y - |M_xy| > 0 -> M_y,top* = 0, M_x,top* = min(0, M_x - |M_xy^2 / M_y|))";
        }
        else
        {
            mxTop = 0.0;
            myTop = 0.0;
            topCase = "No top tension (M_x - |M_xy| > 0 and M_y - |M_xy| > 0)";
        }

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "Wood (1968) & Armer (1968)",
            "Wood-Armer bottom orthogonal design moments (sagging)",
            "M_x,bot* = M_x + |M_xy|, M_y,bot* = M_y + |M_xy| (with single-direction M_xy^2/M adjustment if < 0)",
            $"M_x = {Aci318Format.Fmt(mxNmPerM / 1000.0, "F3")} kN·m/m, M_y = {Aci318Format.Fmt(myNmPerM / 1000.0, "F3")} kN·m/m, M_xy = {Aci318Format.Fmt(mxyNmPerM / 1000.0, "F3")} kN·m/m; {bottomCase}",
            $"M_x,bot* = {Aci318Format.Fmt(mxBot / 1000.0, "F3")} kN·m/m ({Aci318Format.Fmt(mxBot / UnitFactors.KipToNewton, "F3")} kip-ft/ft), M_y,bot* = {Aci318Format.Fmt(myBot / 1000.0, "F3")} kN·m/m ({Aci318Format.Fmt(myBot / UnitFactors.KipToNewton, "F3")} kip-ft/ft)",
            Math.Max(mxBot, myBot));

        trace.Add(
            "Wood (1968) & Armer (1968)",
            "Wood-Armer top orthogonal design moments (hogging)",
            "M_x,top* = M_x - |M_xy|, M_y,top* = M_y - |M_xy| (with single-direction M_xy^2/M adjustment if > 0)",
            $"M_x = {Aci318Format.Fmt(mxNmPerM / 1000.0, "F3")} kN·m/m, M_y = {Aci318Format.Fmt(myNmPerM / 1000.0, "F3")} kN·m/m, M_xy = {Aci318Format.Fmt(mxyNmPerM / 1000.0, "F3")} kN·m/m; {topCase}",
            $"M_x,top* = {Aci318Format.Fmt(mxTop / 1000.0, "F3")} kN·m/m ({Aci318Format.Fmt(mxTop / UnitFactors.KipToNewton, "F3")} kip-ft/ft), M_y,top* = {Aci318Format.Fmt(myTop / 1000.0, "F3")} kN·m/m ({Aci318Format.Fmt(myTop / UnitFactors.KipToNewton, "F3")} kip-ft/ft)",
            Math.Max(Math.Abs(mxTop), Math.Abs(myTop)));

        return new WoodArmerMoments(
            InputMxNmPerM: mxNmPerM,
            InputMyNmPerM: myNmPerM,
            InputMxyNmPerM: mxyNmPerM,
            BottomMomentXNmPerM: mxBot,
            BottomMomentYNmPerM: myBot,
            TopMomentXNmPerM: mxTop,
            TopMomentYNmPerM: myTop,
            Trace: trace.Build());
    }

    /// <summary>
    /// Transforms Plate/Shell FEA moments (<c>M_x, M_y, M_xy</c>) via Wood-Armer and computes required
    /// ACI 318-19 flexural reinforcement area and bar spacing per unit width for all four slab layers
    /// (Bottom X, Bottom Y, Top X, Top Y).
    /// </summary>
    /// <param name="concreteMaterial">Concrete material defining <c>f'c</c>.</param>
    /// <param name="parameters">Slab thickness, cover, bar sizes, and material properties.</param>
    /// <param name="mxNmPerM">Factored plate bending moment per unit width <c>M_x</c> (N·m/m; positive = bottom tension).</param>
    /// <param name="myNmPerM">Factored plate bending moment per unit width <c>M_y</c> (N·m/m; positive = bottom tension).</param>
    /// <param name="mxyNmPerM">Factored plate twisting moment per unit width <c>M_xy</c> (N·m/m).</param>
    public static Aci318SlabFlexureResult EvaluateWoodArmerFlexure(
        Material concreteMaterial,
        Aci318TwoWaySlabParameters parameters,
        double mxNmPerM,
        double myNmPerM,
        double mxyNmPerM)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        WoodArmerMoments woodArmer = TransformWoodArmer(mxNmPerM, myNmPerM, mxyNmPerM);
        return DesignSlabFromWoodArmerMoments(concreteMaterial, parameters, woodArmer);
    }

    /// <summary>
    /// Evaluates Wood-Armer orthogonal flexural reinforcement design across the centroid and all corner nodes
    /// of a solved Plate/Shell FEA <see cref="ShellElementResult"/>, returning the governing envelope design.
    /// </summary>
    /// <param name="concreteMaterial">Concrete material defining <c>f'c</c>.</param>
    /// <param name="parameters">Slab thickness, cover, bar sizes, and material properties.</param>
    /// <param name="shellResult">Solved shell element result containing centroid and corner-node moments.</param>
    /// <param name="positiveMomentCausesBottomTension">
    /// Sign convention mapping for <see cref="ShellStressPoint"/> moments. Default is <see langword="false"/>
    /// because <see cref="ShellStressPoint.FromSectionResultants"/> defines <c>sigma_top = sigma_mid + 6*M/t^2</c>
    /// (positive moment produces tension at <c>z = +t/2</c>); set <see langword="true"/> if local <c>+z</c> points downward.
    /// </param>
    public static Aci318SlabFlexureResult EvaluateShellElementFlexure(
        Material concreteMaterial,
        Aci318TwoWaySlabParameters parameters,
        ShellElementResult shellResult,
        bool positiveMomentCausesBottomTension = false)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(shellResult);
        parameters.Validate();

        double sign = positiveMomentCausesBottomTension ? 1.0 : -1.0;

        double maxMxBot = 0.0;
        double maxMyBot = 0.0;
        double minMxTop = 0.0;
        double minMyTop = 0.0;

        void AccumulatePoint(ShellStressPoint point)
        {
            WoodArmerMoments wm = TransformWoodArmer(
                sign * point.MomentMx,
                sign * point.MomentMy,
                sign * point.MomentMxy);

            maxMxBot = Math.Max(maxMxBot, wm.BottomMomentXNmPerM);
            maxMyBot = Math.Max(maxMyBot, wm.BottomMomentYNmPerM);
            minMxTop = Math.Min(minMxTop, wm.TopMomentXNmPerM);
            minMyTop = Math.Min(minMyTop, wm.TopMomentYNmPerM);
        }

        AccumulatePoint(shellResult.Centroid);
        foreach (ShellStressPoint nodalPoint in shellResult.NodalPoints.Values)
        {
            AccumulatePoint(nodalPoint);
        }

        var envelopeTrace = new CalculationTraceBuilder();
        envelopeTrace.Add(
            "Wood (1968) & Armer (1968) — FEA Shell Envelope",
            $"Governing Wood-Armer envelope for Shell '{shellResult.ShellId}' ({1 + shellResult.NodalPoints.Count} recovery points)",
            "M_bot* = max(M_bot,i*), M_top* = min(M_top,i*) over element centroid and corner nodes",
            $"Sign convention: {(positiveMomentCausesBottomTension ? "+M = bottom tension" : "+M = top tension (negated to sagging-positive)")}",
            $"M_x,bot* = {Aci318Format.Fmt(maxMxBot / 1000.0, "F3")} kN·m/m, M_y,bot* = {Aci318Format.Fmt(maxMyBot / 1000.0, "F3")} kN·m/m, M_x,top* = {Aci318Format.Fmt(minMxTop / 1000.0, "F3")} kN·m/m, M_y,top* = {Aci318Format.Fmt(minMyTop / 1000.0, "F3")} kN·m/m",
            Math.Max(Math.Max(maxMxBot, maxMyBot), Math.Max(Math.Abs(minMxTop), Math.Abs(minMyTop))));

        var envelopeMoments = new WoodArmerMoments(
            InputMxNmPerM: sign * shellResult.Centroid.MomentMx,
            InputMyNmPerM: sign * shellResult.Centroid.MomentMy,
            InputMxyNmPerM: sign * shellResult.Centroid.MomentMxy,
            BottomMomentXNmPerM: maxMxBot,
            BottomMomentYNmPerM: maxMyBot,
            TopMomentXNmPerM: minMxTop,
            TopMomentYNmPerM: minMyTop,
            Trace: envelopeTrace.Build());

        return DesignSlabFromWoodArmerMoments(concreteMaterial, parameters, envelopeMoments);
    }

    /// <summary>
    /// Evaluates ACI 318-19 Section 22.6 two-way punching shear capacity and combined shear-plus-unbalanced-moment
    /// stress for interior, edge, or corner column-slab joints.
    /// </summary>
    /// <param name="concreteMaterial">Concrete material defining <c>f'c</c>.</param>
    /// <param name="parameters">Column-slab joint location, column dimensions, effective depth, and modifiers.</param>
    /// <param name="demands">Factored punching shear <c>V_u</c> and unbalanced moments <c>M_u1, M_u2</c>.</param>
    public static Aci318PunchingShearResult EvaluatePunchingShear(
        Material concreteMaterial,
        Aci318PunchingShearParameters parameters,
        Aci318PunchingShearDemands demands)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(demands);
        parameters.Validate();
        demands.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPsi = fc.ToPsi();
        double sqrtFcPsi = Math.Min(Math.Sqrt(fcPsi), MaxSqrtFcPsi);
        double lambda = parameters.LightweightFactorLambda;

        double c1In = parameters.ColumnDimensionC1.ToInches();
        double c2In = parameters.ColumnDimensionC2.ToInches();
        double dIn = parameters.EffectiveDepth.ToInches();

        // 1. Critical section geometry at d/2 from column face (ACI 318-19 Section 22.6.4.1)
        double b1In;
        double b2In;
        double b0In;
        double alphaS;

        switch (parameters.ColumnLocation)
        {
            case Aci318ColumnLocation.Interior:
                b1In = c1In + dIn;
                b2In = c2In + dIn;
                b0In = 2.0 * (b1In + b2In);
                alphaS = 40.0;
                break;

            case Aci318ColumnLocation.Edge:
                b1In = c1In + (0.5 * dIn);
                b2In = c2In + dIn;
                b0In = (2.0 * b1In) + b2In;
                alphaS = 30.0;
                break;

            case Aci318ColumnLocation.Corner:
                b1In = c1In + (0.5 * dIn);
                b2In = c2In + (0.5 * dIn);
                b0In = b1In + b2In;
                alphaS = 20.0;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(parameters), "Unsupported column location.");
        }

        double beta = Math.Max(c1In, c2In) / Math.Min(c1In, c2In);

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "ACI 318-19 Section 22.6.4.1 & 22.6.5.3",
            $"Critical punching shear perimeter b_0 ({parameters.ColumnLocation} column)",
            parameters.ColumnLocation switch
            {
                Aci318ColumnLocation.Interior => "b_1 = c_1 + d, b_2 = c_2 + d, b_0 = 2*(b_1 + b_2), alpha_s = 40",
                Aci318ColumnLocation.Edge => "b_1 = c_1 + d/2, b_2 = c_2 + d, b_0 = 2*b_1 + b_2, alpha_s = 30",
                _ => "b_1 = c_1 + d/2, b_2 = c_2 + d/2, b_0 = b_1 + b_2, alpha_s = 20",
            },
            $"c_1 = {Aci318Format.Fmt(c1In, "F2")} in, c_2 = {Aci318Format.Fmt(c2In, "F2")} in, d = {Aci318Format.Fmt(dIn, "F2")} in, beta = {Aci318Format.Fmt(beta, "F3")}",
            $"b_1 = {Aci318Format.Fmt(b1In, "F2")} in, b_2 = {Aci318Format.Fmt(b2In, "F2")} in, b_0 = {Aci318Format.Fmt(b0In, "F2")} in, alpha_s = {Aci318Format.Fmt(alphaS, "F0")}",
            b0In);

        // 2. Concrete two-way shear stress capacity v_c (ACI 318-19 Table 22.6.5.2 & Section 22.5.5.1.3)
        double lambdaS = parameters.ApplySizeEffectFactor
            ? Math.Min(1.0, Math.Sqrt(2.0 / (1.0 + (dIn / 10.0))))
            : 1.0;

        double vc1Psi = 4.0 * lambdaS * lambda * sqrtFcPsi;
        double vc2Psi = (2.0 + (4.0 / beta)) * lambdaS * lambda * sqrtFcPsi;
        double vc3Psi = (2.0 + ((alphaS * dIn) / b0In)) * lambdaS * lambda * sqrtFcPsi;
        double vcGovPsi = Math.Min(vc1Psi, Math.Min(vc2Psi, vc3Psi));
        double phiVcPsi = Aci318CodeParameters.PhiShear * vcGovPsi;

        double vcLbs = vcGovPsi * b0In * dIn;
        double phiVcLbs = phiVcPsi * b0In * dIn;

        trace.Add(
            "ACI 318-19 Table 22.6.5.2 & Section 22.5.5.1.3",
            "Concrete two-way punching shear strength v_c and phi*v_c",
            "v_c = min(4, 2 + 4/beta, 2 + alpha_s*d/b_0) * lambda_s * lambda * sqrt(f'c); lambda_s = min(1, sqrt(2/(1 + d/10)))",
            $"sqrt(f'c) = {Aci318Format.Fmt(sqrtFcPsi, "F2")} psi, lambda = {Aci318Format.Fmt(lambda, "F2")}, lambda_s = {Aci318Format.Fmt(lambdaS, "F3")}, v_c1 = {Aci318Format.Fmt(vc1Psi, "F2")} psi, v_c2 = {Aci318Format.Fmt(vc2Psi, "F2")} psi, v_c3 = {Aci318Format.Fmt(vc3Psi, "F2")} psi",
            $"v_c = {Aci318Format.Fmt(vcGovPsi, "F2")} psi, phi*v_c = {Aci318Format.Fmt(phiVcPsi, "F2")} psi (phi*V_c = {Aci318Format.Fmt(phiVcLbs / 1000.0, "F2")} kips)",
            phiVcPsi);

        // 3. Unbalanced moment transfer factors gamma_f and gamma_v (ACI 318-19 Section 8.4.4.2.2)
        double gammaF1 = 1.0 / (1.0 + ((2.0 / 3.0) * Math.Sqrt(b1In / b2In)));
        double gammaV1 = 1.0 - gammaF1;

        double gammaF2 = 1.0 / (1.0 + ((2.0 / 3.0) * Math.Sqrt(b2In / b1In)));
        double gammaV2 = 1.0 - gammaF2;

        // 4. Critical section centroids (c_AB, c_CD) and polar moments of inertia (J_c1, J_c2)
        //    per ACI 318-19 R8.4.4.2.3 / ACI SP-17
        double cab1In;
        double ccd1In;
        double jc1In4;

        double cab2In;
        double ccd2In;
        double jc2In4;

        switch (parameters.ColumnLocation)
        {
            case Aci318ColumnLocation.Interior:
                cab1In = 0.5 * b1In;
                ccd1In = 0.5 * b1In;
                jc1In4 = ((dIn * Math.Pow(b1In, 3.0)) / 6.0)
                    + ((b1In * Math.Pow(dIn, 3.0)) / 6.0)
                    + ((dIn * b2In * b1In * b1In) / 2.0);

                cab2In = 0.5 * b2In;
                ccd2In = 0.5 * b2In;
                jc2In4 = ((dIn * Math.Pow(b2In, 3.0)) / 6.0)
                    + ((b2In * Math.Pow(dIn, 3.0)) / 6.0)
                    + ((dIn * b1In * b2In * b2In) / 2.0);
                break;

            case Aci318ColumnLocation.Edge:
                // Direction 1: perpendicular to free edge (3-sided open section)
                cab1In = (b1In * b1In) / ((2.0 * b1In) + b2In);
                ccd1In = b1In - cab1In;
                jc1In4 = ((dIn * Math.Pow(b1In, 3.0)) / 6.0)
                    + ((b1In * Math.Pow(dIn, 3.0)) / 6.0)
                    + (2.0 * b1In * dIn * Math.Pow((0.5 * b1In) - cab1In, 2.0))
                    + (b2In * dIn * cab1In * cab1In);

                // Direction 2: parallel to free edge (symmetric about centerline)
                cab2In = 0.5 * b2In;
                ccd2In = 0.5 * b2In;
                jc2In4 = ((dIn * Math.Pow(b2In, 3.0)) / 12.0)
                    + ((b2In * Math.Pow(dIn, 3.0)) / 12.0)
                    + ((dIn * b1In * b2In * b2In) / 2.0);
                break;

            case Aci318ColumnLocation.Corner:
                // Direction 1: 2-sided L-shaped critical section
                cab1In = (b1In * b1In) / (2.0 * (b1In + b2In));
                ccd1In = b1In - cab1In;
                jc1In4 = ((dIn * Math.Pow(b1In, 3.0)) / 12.0)
                    + ((b1In * Math.Pow(dIn, 3.0)) / 12.0)
                    + (b1In * dIn * Math.Pow((0.5 * b1In) - cab1In, 2.0))
                    + (b2In * dIn * cab1In * cab1In);

                // Direction 2: 2-sided L-shaped critical section
                cab2In = (b2In * b2In) / (2.0 * (b1In + b2In));
                ccd2In = b2In - cab2In;
                jc2In4 = ((dIn * Math.Pow(b2In, 3.0)) / 12.0)
                    + ((b2In * Math.Pow(dIn, 3.0)) / 12.0)
                    + (b2In * dIn * Math.Pow((0.5 * b2In) - cab2In, 2.0))
                    + (b1In * dIn * cab2In * cab2In);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(parameters), "Unsupported column location.");
        }

        trace.Add(
            "ACI 318-19 Section 8.4.4.2.2 & R8.4.4.2.3",
            "Unbalanced moment transfer factors (gamma_v) and critical section polar inertia (J_c)",
            "gamma_f = 1 / (1 + (2/3)*sqrt(b_1/b_2)), gamma_v = 1 - gamma_f",
            $"Dir 1: c_AB1 = {Aci318Format.Fmt(cab1In, "F2")} in, c_CD1 = {Aci318Format.Fmt(ccd1In, "F2")} in, J_c1 = {Aci318Format.Fmt(jc1In4, "F1")} in^4; Dir 2: c_AB2 = {Aci318Format.Fmt(cab2In, "F2")} in, J_c2 = {Aci318Format.Fmt(jc2In4, "F1")} in^4",
            $"gamma_f1 = {Aci318Format.Fmt(gammaF1, "F4")}, gamma_v1 = {Aci318Format.Fmt(gammaV1, "F4")}, gamma_f2 = {Aci318Format.Fmt(gammaF2, "F4")}, gamma_v2 = {Aci318Format.Fmt(gammaV2, "F4")}",
            gammaV1);

        // 5. Combined factored shear stress v_u (ACI 318-19 Section 8.4.4.2.3)
        double vuLbs = demands.FactoredShear.ToPounds();
        double mu1LbIn = demands.UnbalancedMoment1.ToKipInches() * 1000.0;
        double mu2LbIn = demands.UnbalancedMoment2.ToKipInches() * 1000.0;

        if (parameters.IsUnbalancedMomentAtColumnCenterline && parameters.ColumnLocation != Aci318ColumnLocation.Interior)
        {
            double g1In = ccd1In - (0.5 * c1In);
            mu1LbIn -= vuLbs * g1In;

            if (parameters.ColumnLocation == Aci318ColumnLocation.Corner)
            {
                double g2In = ccd2In - (0.5 * c2In);
                mu2LbIn -= vuLbs * g2In;
            }
        }

        double vDirectPsi = vuLbs / (b0In * dIn);
        double vM1InteriorPsi = (gammaV1 * mu1LbIn * cab1In) / jc1In4;
        double vM1ExteriorPsi = (gammaV1 * mu1LbIn * ccd1In) / jc1In4;
        double vM2InteriorPsi = (gammaV2 * mu2LbIn * cab2In) / jc2In4;
        double vM2ExteriorPsi = (gammaV2 * mu2LbIn * ccd2In) / jc2In4;

        double vInteriorFacePsi;
        double vExteriorFacePsi;
        double vMaxPsi;

        switch (parameters.ColumnLocation)
        {
            case Aci318ColumnLocation.Interior:
                vInteriorFacePsi = vDirectPsi + Math.Abs(vM1InteriorPsi) + Math.Abs(vM2InteriorPsi);
                vExteriorFacePsi = vDirectPsi - Math.Abs(vM1ExteriorPsi) - Math.Abs(vM2ExteriorPsi);
                vMaxPsi = Math.Max(Math.Abs(vInteriorFacePsi), Math.Abs(vExteriorFacePsi));
                break;

            case Aci318ColumnLocation.Edge:
                // Evaluate critical points along interior face AB and exterior free edge CD
                double vAbPlus = vDirectPsi + vM1InteriorPsi + Math.Abs(vM2InteriorPsi);
                double vAbMinus = vDirectPsi + vM1InteriorPsi - Math.Abs(vM2InteriorPsi);
                double vCdPlus = vDirectPsi - vM1ExteriorPsi + Math.Abs(vM2InteriorPsi);
                double vCdMinus = vDirectPsi - vM1ExteriorPsi - Math.Abs(vM2InteriorPsi);

                vInteriorFacePsi = Math.Abs(vAbPlus) >= Math.Abs(vAbMinus) ? vAbPlus : vAbMinus;
                vExteriorFacePsi = Math.Abs(vCdPlus) >= Math.Abs(vCdMinus) ? vCdPlus : vCdMinus;
                vMaxPsi = Math.Max(
                    Math.Max(Math.Abs(vAbPlus), Math.Abs(vAbMinus)),
                    Math.Max(Math.Abs(vCdPlus), Math.Abs(vCdMinus)));
                break;

            case Aci318ColumnLocation.Corner:
                // Evaluate the 3 corner vertices of the L-shaped critical section:
                // A (interior corner): (+c_AB1, +c_AB2)
                // C1 (free edge 1): (-c_CD1, +c_AB2)
                // C2 (free edge 2): (+c_AB1, -c_CD2)
                double vCornerA = vDirectPsi + vM1InteriorPsi + vM2InteriorPsi;
                double vCornerC1 = vDirectPsi - vM1ExteriorPsi + vM2InteriorPsi;
                double vCornerC2 = vDirectPsi + vM1InteriorPsi - vM2ExteriorPsi;

                vInteriorFacePsi = vCornerA;
                vExteriorFacePsi = Math.Abs(vCornerC1) >= Math.Abs(vCornerC2) ? vCornerC1 : vCornerC2;
                vMaxPsi = Math.Max(Math.Abs(vCornerA), Math.Max(Math.Abs(vCornerC1), Math.Abs(vCornerC2)));
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(parameters), "Unsupported column location.");
        }

        double momentStress1MaxPsi = Math.Max(Math.Abs(vM1InteriorPsi), Math.Abs(vM1ExteriorPsi));
        double momentStress2MaxPsi = Math.Max(Math.Abs(vM2InteriorPsi), Math.Abs(vM2ExteriorPsi));

        double dcr = phiVcPsi > 0.0 ? vMaxPsi / phiVcPsi : double.PositiveInfinity;
        bool isPassing = vMaxPsi <= phiVcPsi + 1e-6;
        bool requiresShearReinf = !isPassing;

        // ACI 318-19 Table 22.6.6.2 maximum shear stress with headed shear stud reinforcement: 8 * sqrt(f'c)
        double phiVMaxStudPsi = Aci318CodeParameters.PhiShear * 8.0 * sqrtFcPsi;
        bool exceedsMaxStudLimit = vMaxPsi > phiVMaxStudPsi + 1e-6;

        string? note = null;
        if (exceedsMaxStudLimit)
        {
            note = $"v_u,max ({Aci318Format.Fmt(vMaxPsi, "F2")} psi) exceeds ACI 318-19 Table 22.6.6.2 headed shear stud limit phi*8*sqrt(f'c) = {Aci318Format.Fmt(phiVMaxStudPsi, "F2")} psi; increase slab thickness, column size, or f'c.";
        }
        else if (requiresShearReinf)
        {
            note = $"v_u,max ({Aci318Format.Fmt(vMaxPsi, "F2")} psi) exceeds phi*v_c ({Aci318Format.Fmt(phiVcPsi, "F2")} psi); two-way shear reinforcement (studs/stirrups) or thicker slab required per Section 22.6.6.";
        }

        trace.Add(
            "ACI 318-19 Section 8.4.4.2.3 & Section 22.6.5",
            "Combined factored punching shear stress v_u and DCR check",
            "v_u = V_u / (b_0 * d) +/- (gamma_v1 * M_u1 * c_1) / J_c1 +/- (gamma_v2 * M_u2 * c_2) / J_c2 <= phi * v_c",
            $"V_u = {Aci318Format.Fmt(vuLbs / 1000.0, "F2")} kips, M_u1,eff = {Aci318Format.Fmt(mu1LbIn / 12000.0, "F2")} kip-ft, M_u2,eff = {Aci318Format.Fmt(mu2LbIn / 12000.0, "F2")} kip-ft, v_direct = {Aci318Format.Fmt(vDirectPsi, "F2")} psi",
            $"v_u,int = {Aci318Format.Fmt(vInteriorFacePsi, "F2")} psi, v_u,ext = {Aci318Format.Fmt(vExteriorFacePsi, "F2")} psi, v_u,max = {Aci318Format.Fmt(vMaxPsi, "F2")} psi vs phi*v_c = {Aci318Format.Fmt(phiVcPsi, "F2")} psi, DCR = {Aci318Format.Fmt(dcr, "F3")} ({(isPassing ? "PASS" : "FAIL")})",
            dcr,
            note);

        return new Aci318PunchingShearResult(
            ColumnLocation: parameters.ColumnLocation,
            EffectiveDepthD: parameters.EffectiveDepth,
            CriticalSectionB1: Length.FromInches(b1In),
            CriticalSectionB2: Length.FromInches(b2In),
            CriticalPerimeterB0: Length.FromInches(b0In),
            ColumnAspectRatioBeta: beta,
            AlphaS: alphaS,
            SizeEffectFactorLambdaS: lambdaS,
            ConcreteShearStressVc1: Stress.FromPsi(vc1Psi),
            ConcreteShearStressVc2: Stress.FromPsi(vc2Psi),
            ConcreteShearStressVc3: Stress.FromPsi(vc3Psi),
            GoverningConcreteShearStressVc: Stress.FromPsi(vcGovPsi),
            DesignConcreteShearStressPhiVc: Stress.FromPsi(phiVcPsi),
            ConcreteShearCapacityVc: Force.FromPounds(vcLbs),
            DesignConcreteShearCapacityPhiVc: Force.FromPounds(phiVcLbs),
            FlexureTransferFactorGammaF1: gammaF1,
            ShearTransferFactorGammaV1: gammaV1,
            PolarMomentOfInertiaJc1In4: jc1In4,
            CentroidDistanceCab1: Length.FromInches(cab1In),
            CentroidDistanceCcd1: Length.FromInches(ccd1In),
            FlexureTransferFactorGammaF2: gammaF2,
            ShearTransferFactorGammaV2: gammaV2,
            PolarMomentOfInertiaJc2In4: jc2In4,
            CentroidDistanceCab2: Length.FromInches(cab2In),
            CentroidDistanceCcd2: Length.FromInches(ccd2In),
            EffectiveUnbalancedMoment1: Moment.FromKipInches(mu1LbIn / 1000.0),
            EffectiveUnbalancedMoment2: Moment.FromKipInches(mu2LbIn / 1000.0),
            DirectShearStress: Stress.FromPsi(vDirectPsi),
            MomentTransferShearStress1: Stress.FromPsi(momentStress1MaxPsi),
            MomentTransferShearStress2: Stress.FromPsi(momentStress2MaxPsi),
            InteriorFaceShearStress: Stress.FromPsi(vInteriorFacePsi),
            ExteriorFaceShearStress: Stress.FromPsi(vExteriorFacePsi),
            MaxFactoredShearStress: Stress.FromPsi(vMaxPsi),
            GoverningDcr: dcr,
            IsPassing: isPassing,
            RequiresShearReinforcement: requiresShearReinf,
            ExceedsMaxStudShearLimit: exceedsMaxStudLimit,
            Trace: trace.Build());
    }

    private static Aci318SlabFlexureResult DesignSlabFromWoodArmerMoments(
        Material concreteMaterial,
        Aci318TwoWaySlabParameters parameters,
        WoodArmerMoments woodArmer)
    {
        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPsi = fc.ToPsi();
        double fyPsi = parameters.SteelYieldStrength.ToPsi();
        double esPsi = parameters.SteelElasticModulus.ToPsi();
        double beta1 = Aci318CodeParameters.ComputeBeta1(fc);

        double hIn = parameters.SlabThickness.ToInches();
        Length dx = parameters.ResolveEffectiveDepthX();
        Length dy = parameters.ResolveEffectiveDepthY();

        // ACI 318-19 Table 8.6.1.1 minimum flexural reinforcement for nonprestressed two-way slabs
        double rhoMin = ComputeMinimumSlabSteelRatio(fyPsi);
        double asMinPerFootIn2 = rhoMin * 12.0 * hIn;

        // ACI 318-19 Section 8.7.2.2 maximum spacing at critical sections: min(2*h, 18 in)
        double sMaxIn = Math.Min(2.0 * hIn, 18.0);
        Length maxSpacing = Length.FromInches(sMaxIn);

        var trace = new CalculationTraceBuilder();
        foreach (CalculationTraceStep step in woodArmer.Trace.Steps)
        {
            trace.Add(
                step.SectionReference,
                step.Title,
                step.Formula,
                step.Substitution,
                step.Result,
                step.NumericValueSi,
                step.Notes);
        }

        trace.Add(
            "ACI 318-19 Table 8.6.1.1 & Section 8.7.2.2",
            "Two-way slab minimum reinforcement and maximum bar spacing",
            "A_s,min = rho_min * 12 * h; s_max = min(2*h, 18 in)",
            $"h = {Aci318Format.Fmt(hIn, "F2")} in, d_x = {Aci318Format.Fmt(dx.ToInches(), "F2")} in, d_y = {Aci318Format.Fmt(dy.ToInches(), "F2")} in, f_y = {Aci318Format.Fmt(fyPsi / 1000.0, "F1")} ksi, rho_min = {Aci318Format.Fmt(rhoMin, "F4")}",
            $"A_s,min = {Aci318Format.Fmt(asMinPerFootIn2, "F3")} in^2/ft ({Aci318Format.Fmt(asMinPerFootIn2 * SquareInchPerFootToSquareMmPerMeter, "F1")} mm^2/m), s_max = {Aci318Format.Fmt(sMaxIn, "F2")} in",
            asMinPerFootIn2);

        Aci318SlabReinforcementLayerResult botX = DesignSlabLayer(
            "Bottom X",
            woodArmer.BottomMomentXNmPerM,
            dx,
            parameters.BarSizeX,
            fcPsi,
            fyPsi,
            esPsi,
            beta1,
            asMinPerFootIn2,
            sMaxIn,
            parameters.EnforceMinimumSteelOnZeroMomentFace,
            parameters.SpacingRoundingIncrement.ToInches(),
            trace);

        Aci318SlabReinforcementLayerResult botY = DesignSlabLayer(
            "Bottom Y",
            woodArmer.BottomMomentYNmPerM,
            dy,
            parameters.BarSizeY,
            fcPsi,
            fyPsi,
            esPsi,
            beta1,
            asMinPerFootIn2,
            sMaxIn,
            parameters.EnforceMinimumSteelOnZeroMomentFace,
            parameters.SpacingRoundingIncrement.ToInches(),
            trace);

        Aci318SlabReinforcementLayerResult topX = DesignSlabLayer(
            "Top X",
            woodArmer.TopMomentXMagnitudeNmPerM,
            dx,
            parameters.BarSizeX,
            fcPsi,
            fyPsi,
            esPsi,
            beta1,
            asMinPerFootIn2,
            sMaxIn,
            parameters.EnforceMinimumSteelOnZeroMomentFace,
            parameters.SpacingRoundingIncrement.ToInches(),
            trace);

        Aci318SlabReinforcementLayerResult topY = DesignSlabLayer(
            "Top Y",
            woodArmer.TopMomentYMagnitudeNmPerM,
            dy,
            parameters.BarSizeY,
            fcPsi,
            fyPsi,
            esPsi,
            beta1,
            asMinPerFootIn2,
            sMaxIn,
            parameters.EnforceMinimumSteelOnZeroMomentFace,
            parameters.SpacingRoundingIncrement.ToInches(),
            trace);

        bool isPassing = botX.IsAdequate && botY.IsAdequate && topX.IsAdequate && topY.IsAdequate;

        return new Aci318SlabFlexureResult(
            WoodArmerMoments: woodArmer,
            MinimumSteelRatioRhoMin: rhoMin,
            MaxBarSpacing: maxSpacing,
            BottomX: botX,
            BottomY: botY,
            TopX: topX,
            TopY: topY,
            IsPassing: isPassing,
            Trace: trace.Build());
    }

    private static Aci318SlabReinforcementLayerResult DesignSlabLayer(
        string layerLabel,
        double momentMagnitudeNmPerM,
        Length effectiveDepth,
        Aci318RebarSize barSize,
        double fcPsi,
        double fyPsi,
        double esPsi,
        double beta1,
        double asMinPerFootIn2,
        double sMaxIn,
        bool enforceMinOnZeroMoment,
        double roundingIncrementIn,
        CalculationTraceBuilder trace)
    {
        const double StripWidthIn = 12.0;
        double dIn = effectiveDepth.ToInches();
        double abIn2 = barSize.Area.ToSquareInches();

        // Convert N·m/m -> kip-ft/ft -> lb-in per 12-in strip
        double muKipFtPerFt = momentMagnitudeNmPerM / UnitFactors.KipToNewton;
        double muLbInPerFt = muKipFtPerFt * 12_000.0;

        if (muLbInPerFt <= 1e-9 && !enforceMinOnZeroMoment)
        {
            trace.Add(
                "ACI 318-19 Section 8.6.1.1",
                $"Slab flexural design — {layerLabel}",
                "M_u* = 0 -> No flexural reinforcement required on this face",
                $"M_u* = 0.000 kip-ft/ft, d = {Aci318Format.Fmt(dIn, "F2")} in",
                "A_s,req = 0.000 in^2/ft (None required)",
                0.0);

            return new Aci318SlabReinforcementLayerResult(
                LayerLabel: layerLabel,
                DesignMomentMagnitudeNmPerM: 0.0,
                EffectiveDepth: effectiveDepth,
                StrengthRequiredSteelAreaPerFootIn2: 0.0,
                MinimumSteelAreaPerFootIn2: 0.0,
                GoverningSteelAreaPerFootIn2: 0.0,
                GoverningSteelAreaPerMeterMm2: 0.0,
                BarSize: barSize,
                MaxAllowedSpacing: Length.FromInches(sMaxIn),
                ExactRequiredSpacing: Length.FromInches(sMaxIn),
                RecommendedSpacing: Length.FromInches(sMaxIn),
                ProvidedSteelAreaPerFootIn2: 0.0,
                NetTensileStrain: double.PositiveInfinity,
                IsTensionControlled: true,
                IsAdequate: true,
                Callout: "None required");
        }

        double phi = Aci318CodeParameters.PhiTensionControlled;
        double mnReqLbIn = muLbInPerFt / phi;
        double coeff = 0.85 * fcPsi * StripWidthIn;
        double radicand = 1.0 - ((2.0 * mnReqLbIn) / (coeff * dIn * dIn));

        double asFlexIn2PerFt;
        double netTensileStrain;
        bool isTensionControlled;
        bool isAdequate;
        double epsTy = fyPsi / esPsi;
        double epsTMin = epsTy + 0.003;

        if (radicand <= 0.0)
        {
            asFlexIn2PerFt = double.PositiveInfinity;
            netTensileStrain = 0.0;
            isTensionControlled = false;
            isAdequate = false;
        }
        else
        {
            double aIn = dIn * (1.0 - Math.Sqrt(radicand));
            asFlexIn2PerFt = (coeff * aIn) / fyPsi;
            double cIn = aIn / beta1;
            netTensileStrain = cIn > 1e-12
                ? Aci318CodeParameters.UltimateConcreteStrain * ((dIn - cIn) / cIn)
                : double.PositiveInfinity;
            isTensionControlled = netTensileStrain >= epsTMin - 1e-6;
            isAdequate = isTensionControlled;
        }

        double asGovIn2PerFt = Math.Max(asFlexIn2PerFt, asMinPerFootIn2);
        double asGovMm2PerM = double.IsFinite(asGovIn2PerFt)
            ? asGovIn2PerFt * SquareInchPerFootToSquareMmPerMeter
            : double.PositiveInfinity;

        double exactSpacingIn = double.IsFinite(asGovIn2PerFt) && asGovIn2PerFt > 0.0
            ? Math.Min((abIn2 * StripWidthIn) / asGovIn2PerFt, sMaxIn)
            : 0.0;

        double recommendedSpacingIn = exactSpacingIn > 0.0
            ? Math.Max(roundingIncrementIn, Math.Floor(exactSpacingIn / roundingIncrementIn) * roundingIncrementIn)
            : 0.0;

        if (recommendedSpacingIn > sMaxIn)
        {
            recommendedSpacingIn = Math.Floor(sMaxIn / roundingIncrementIn) * roundingIncrementIn;
        }

        // Check minimum clear spacing (max(1 in, d_b)) per ACI 318-19 Section 25.2.1
        double minCenterToCenterIn = barSize.Diameter.ToInches() + Math.Max(1.0, barSize.Diameter.ToInches());
        bool spacingTooTight = recommendedSpacingIn < minCenterToCenterIn - 1e-6;
        if (spacingTooTight)
        {
            isAdequate = false;
        }

        double providedAsIn2PerFt = recommendedSpacingIn > 0.0
            ? (abIn2 * StripWidthIn) / recommendedSpacingIn
            : 0.0;

        string callout = isAdequate
            ? $"{barSize.Designation} @ {Aci318Format.Fmt(recommendedSpacingIn, "F1")} in o.c."
            : "Section/spacing inadequate — increase h or bar size";

        string? note = null;
        if (!isTensionControlled)
        {
            note = $"Slab section is over-reinforced for {layerLabel} (eps_t = {Aci318Format.Fmt(netTensileStrain, "F4")} < {Aci318Format.Fmt(epsTMin, "F4")} per ACI 318-19 Table 21.2.2); increase slab thickness h.";
        }
        else if (spacingTooTight)
        {
            note = $"Required bar spacing ({Aci318Format.Fmt(recommendedSpacingIn, "F2")} in) violates minimum bar spacing ({Aci318Format.Fmt(minCenterToCenterIn, "F2")} in per Section 25.2.1); use a larger bar size or thicker slab.";
        }

        trace.Add(
            "ACI 318-19 Section 22.2 & Table 8.6.1.1",
            $"Slab flexural design — {layerLabel}",
            "A_s,flex = 0.85*f'c*b*a/f_y; A_s,gov = max(A_s,flex, A_s,min); s_req = min(12*A_b/A_s,gov, s_max)",
            $"M_u* = {Aci318Format.Fmt(muKipFtPerFt, "F3")} kip-ft/ft ({Aci318Format.Fmt(momentMagnitudeNmPerM / 1000.0, "F3")} kN·m/m), d = {Aci318Format.Fmt(dIn, "F2")} in, Bar = {barSize.Designation} (A_b = {Aci318Format.Fmt(abIn2, "F2")} in^2)",
            $"A_s,flex = {Aci318Format.Fmt(asFlexIn2PerFt, "F3")} in^2/ft, A_s,gov = {Aci318Format.Fmt(asGovIn2PerFt, "F3")} in^2/ft, s_req = {Aci318Format.Fmt(exactSpacingIn, "F2")} in -> {callout}",
            asGovIn2PerFt,
            note);

        return new Aci318SlabReinforcementLayerResult(
            LayerLabel: layerLabel,
            DesignMomentMagnitudeNmPerM: momentMagnitudeNmPerM,
            EffectiveDepth: effectiveDepth,
            StrengthRequiredSteelAreaPerFootIn2: asFlexIn2PerFt,
            MinimumSteelAreaPerFootIn2: asMinPerFootIn2,
            GoverningSteelAreaPerFootIn2: asGovIn2PerFt,
            GoverningSteelAreaPerMeterMm2: asGovMm2PerM,
            BarSize: barSize,
            MaxAllowedSpacing: Length.FromInches(sMaxIn),
            ExactRequiredSpacing: Length.FromInches(exactSpacingIn),
            RecommendedSpacing: Length.FromInches(recommendedSpacingIn),
            ProvidedSteelAreaPerFootIn2: providedAsIn2PerFt,
            NetTensileStrain: netTensileStrain,
            IsTensionControlled: isTensionControlled,
            IsAdequate: isAdequate,
            Callout: callout);
    }

    private static double ComputeMinimumSlabSteelRatio(double fyPsi)
    {
        // ACI 318-19 Table 8.6.1.1 (nonprestressed two-way slabs, deformed bars)
        if (fyPsi < 60_000.0)
        {
            return 0.0020;
        }

        if (Math.Abs(fyPsi - 60_000.0) <= 1e-6)
        {
            return 0.0018;
        }

        return Math.Max((0.0018 * 60_000.0) / fyPsi, 0.0014);
    }
}
