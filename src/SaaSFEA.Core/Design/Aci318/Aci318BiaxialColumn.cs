using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Specifies the curvature state between column ends for ACI 318-19 Section 6.2.5 and Section 6.6.4.5.3.
/// </summary>
public enum Aci318CurvatureMode
{
    /// <summary>Single curvature (<c>M_1 / M_2 &lt;= 0</c> per ACI 318-19 sign convention; higher <c>C_m</c> and lower slenderness threshold).</summary>
    SingleCurvature = 0,

    /// <summary>Double curvature (<c>M_1 / M_2 &gt;= 0</c> per ACI 318-19 sign convention; lower <c>C_m</c> and higher slenderness threshold).</summary>
    DoubleCurvature = 1,
}

/// <summary>
/// Specifies the ACI 318-19 Section 6.6.4.4.4 equation used to compute effective column flexural stiffness <c>(EI)_eff</c>.
/// </summary>
public enum Aci318EffectiveStiffnessMethod
{
    /// <summary>ACI 318-19 Eq. 6.6.4.4.4(b): <c>(EI)_eff = (0.2 * E_c * I_g + E_s * I_se) / (1 + beta_dns)</c>.</summary>
    ConcreteAndSteel = 0,

    /// <summary>ACI 318-19 Eq. 6.6.4.4.4(a): <c>(EI)_eff = (0.4 * E_c * I_g) / (1 + beta_dns)</c>.</summary>
    SimplifiedConcrete = 1,
}

/// <summary>
/// Represents a single longitudinal reinforcing bar in a rectangular column cross-section,
/// positioned relative to the geometric centroid of the section.
/// </summary>
/// <param name="X">Horizontal coordinate along the X-axis measured from the section centroid (positive right; governs Y-axis bending <c>M_y</c>).</param>
/// <param name="Y">Vertical coordinate along the Y-axis measured from the section centroid (positive up; governs X-axis bending <c>M_x</c>).</param>
/// <param name="BarArea">Cross-sectional area of the reinforcing bar (<c>A_b</c>).</param>
public sealed record Aci318BiaxialRebarBar(Length X, Length Y, Area BarArea);

/// <summary>
/// Specifies cross-section geometry, 2D bar layout, and material/code parameters for an ACI 318-19
/// biaxial rectangular reinforced concrete column check.
/// </summary>
public sealed record Aci318BiaxialColumnParameters
{
    /// <summary>Gets the rectangular column width along the X-axis (<c>b_x</c>, depth in the plane of Y-axis bending <c>M_y</c>).</summary>
    public required Length WidthX { get; init; }

    /// <summary>Gets the rectangular column depth along the Y-axis (<c>h_y</c>, depth in the plane of X-axis bending <c>M_x</c>).</summary>
    public required Length DepthY { get; init; }

    /// <summary>Gets the transverse confinement type (Tied or Spiral).</summary>
    public Aci318ConfinementType ConfinementType { get; init; } = Aci318ConfinementType.Tied;

    /// <summary>Gets the 2D coordinates and areas of all longitudinal bars relative to the geometric section centroid.</summary>
    public required IReadOnlyList<Aci318BiaxialRebarBar> Bars { get; init; }

    /// <summary>Gets the specified yield strength of longitudinal reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress SteelYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the modulus of elasticity of reinforcement (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>
    /// Gets an optional override for the concrete modulus of elasticity (<c>E_c</c>).
    /// When omitted, computed from <c>f'c</c> via ACI 318-19 Section 19.2.2.1(b) (<c>57,000 * sqrt(f'c)</c> psi).
    /// </summary>
    public Stress? ConcreteElasticModulus { get; init; }

    /// <summary>
    /// Gets the Bresler Load Contour interaction exponent <c>alpha</c> (must be <c>&gt;= 1.0</c>; default <c>1.5</c> per ACI SP-17 / PCA Notes).
    /// </summary>
    public double BreslerContourExponentAlpha { get; init; } = 1.5;

    /// <summary>
    /// Gets the ACI 318-19 Section 6.6.4.4.4 equation used to compute effective stiffness <c>(EI)_eff</c>
    /// (default <see cref="Aci318EffectiveStiffnessMethod.ConcreteAndSteel"/>).
    /// </summary>
    public Aci318EffectiveStiffnessMethod EffectiveStiffnessMethod { get; init; } = Aci318EffectiveStiffnessMethod.ConcreteAndSteel;

    /// <summary>
    /// Gets whether the ACI 318-19 Section 6.2.5.2 approximation <c>r = 0.30 * h</c> is used for rectangular sections
    /// (default <c>true</c>; when <c>false</c>, uses exact <c>r = h / sqrt(12)</c>).
    /// </summary>
    public bool UseCodeRadiusOfGyration { get; init; } = true;

    /// <summary>
    /// Creates a symmetrically reinforced rectangular column with perimeter bars evenly spaced along all four faces.
    /// </summary>
    /// <param name="widthX">Column width along X-axis (<c>b_x</c>).</param>
    /// <param name="depthY">Column depth along Y-axis (<c>h_y</c>).</param>
    /// <param name="coverToBarCentroid">Distance from outer concrete faces to bar centroids (<c>d'</c>).</param>
    /// <param name="barsAlongX">Number of bars along each top/bottom face (parallel to X-axis, <c>&gt;= 2</c>).</param>
    /// <param name="barsAlongY">Number of bars along each left/right face (parallel to Y-axis, <c>&gt;= 2</c>).</param>
    /// <param name="barSize">ASTM standard longitudinal bar size.</param>
    /// <param name="confinement">Confinement type (Tied or Spiral).</param>
    /// <param name="steelYieldStrength">Optional steel yield strength (default 60 ksi).</param>
    /// <param name="breslerAlpha">Bresler Load Contour exponent <c>alpha</c> (default 1.5).</param>
    /// <param name="stiffnessMethod">Effective stiffness method per ACI 318-19 Section 6.6.4.4.4.</param>
    public static Aci318BiaxialColumnParameters CreateSymmetricRectangular(
        Length widthX,
        Length depthY,
        Length coverToBarCentroid,
        int barsAlongX,
        int barsAlongY,
        Aci318RebarSize barSize,
        Aci318ConfinementType confinement = Aci318ConfinementType.Tied,
        Stress? steelYieldStrength = null,
        double breslerAlpha = 1.5,
        Aci318EffectiveStiffnessMethod stiffnessMethod = Aci318EffectiveStiffnessMethod.ConcreteAndSteel)
    {
        ArgumentNullException.ThrowIfNull(barSize);
        return CreateSymmetricRectangular(
            widthX,
            depthY,
            coverToBarCentroid,
            coverToBarCentroid,
            barsAlongX,
            barsAlongY,
            barSize.Area,
            confinement,
            steelYieldStrength,
            breslerAlpha,
            stiffnessMethod);
    }

    /// <summary>
    /// Creates a symmetrically reinforced rectangular column with perimeter bars and independent X/Y edge-to-centroid covers.
    /// </summary>
    public static Aci318BiaxialColumnParameters CreateSymmetricRectangular(
        Length widthX,
        Length depthY,
        Length coverToBarCentroidX,
        Length coverToBarCentroidY,
        int barsAlongX,
        int barsAlongY,
        Area barArea,
        Aci318ConfinementType confinement = Aci318ConfinementType.Tied,
        Stress? steelYieldStrength = null,
        double breslerAlpha = 1.5,
        Aci318EffectiveStiffnessMethod stiffnessMethod = Aci318EffectiveStiffnessMethod.ConcreteAndSteel)
    {
        GeometryGuard.EnsurePositive(widthX);
        GeometryGuard.EnsurePositive(depthY);
        GeometryGuard.EnsurePositive(coverToBarCentroidX);
        GeometryGuard.EnsurePositive(coverToBarCentroidY);
        GeometryGuard.EnsurePositive(barArea);

        if (barsAlongX < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(barsAlongX), "At least 2 bars along X are required.");
        }

        if (barsAlongY < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(barsAlongY), "At least 2 bars along Y are required.");
        }

        if (2.0 * coverToBarCentroidX.Meters >= widthX.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(coverToBarCentroidX), "Twice coverToBarCentroidX must be less than WidthX.");
        }

        if (2.0 * coverToBarCentroidY.Meters >= depthY.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(coverToBarCentroidY), "Twice coverToBarCentroidY must be less than DepthY.");
        }

        double xMax = (0.5 * widthX.Meters) - coverToBarCentroidX.Meters;
        double yMax = (0.5 * depthY.Meters) - coverToBarCentroidY.Meters;
        var bars = new List<Aci318BiaxialRebarBar>((2 * barsAlongX) + (2 * (barsAlongY - 2)));

        // Top and bottom rows (including all four corner bars)
        for (int ix = 0; ix < barsAlongX; ix++)
        {
            double fx = (double)ix / (barsAlongX - 1);
            double x = -xMax + (fx * 2.0 * xMax);
            bars.Add(new Aci318BiaxialRebarBar(Length.FromMeters(x), Length.FromMeters(yMax), barArea));
            bars.Add(new Aci318BiaxialRebarBar(Length.FromMeters(x), Length.FromMeters(-yMax), barArea));
        }

        // Interior bars along left and right faces (excluding corners already added)
        for (int iy = 1; iy < barsAlongY - 1; iy++)
        {
            double fy = (double)iy / (barsAlongY - 1);
            double y = -yMax + (fy * 2.0 * yMax);
            bars.Add(new Aci318BiaxialRebarBar(Length.FromMeters(-xMax), Length.FromMeters(y), barArea));
            bars.Add(new Aci318BiaxialRebarBar(Length.FromMeters(xMax), Length.FromMeters(y), barArea));
        }

        return new Aci318BiaxialColumnParameters
        {
            WidthX = widthX,
            DepthY = depthY,
            ConfinementType = confinement,
            Bars = bars,
            SteelYieldStrength = steelYieldStrength ?? Aci318CodeParameters.DefaultSteelYieldStrength,
            BreslerContourExponentAlpha = breslerAlpha,
            EffectiveStiffnessMethod = stiffnessMethod,
        };
    }

    /// <summary>Validates all column geometric, reinforcement, and code parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(WidthX);
        GeometryGuard.EnsurePositive(DepthY);
        GeometryGuard.EnsurePositive(SteelYieldStrength.Pascals, nameof(SteelYieldStrength));
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));
        GeometryGuard.EnsureFinite(BreslerContourExponentAlpha, nameof(BreslerContourExponentAlpha));

        if (BreslerContourExponentAlpha < 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(BreslerContourExponentAlpha),
                "Bresler contour exponent alpha must be >= 1.0.");
        }

        if (ConcreteElasticModulus.HasValue)
        {
            GeometryGuard.EnsurePositive(ConcreteElasticModulus.Value.Pascals, nameof(ConcreteElasticModulus));
        }

        if (Bars is null || Bars.Count == 0)
        {
            throw new ArgumentException("At least one longitudinal reinforcing bar is required.", nameof(Bars));
        }

        double halfX = 0.5 * WidthX.Meters;
        double halfY = 0.5 * DepthY.Meters;
        double totalAs = 0.0;

        for (int i = 0; i < Bars.Count; i++)
        {
            Aci318BiaxialRebarBar bar = Bars[i];
            GeometryGuard.EnsureFinite(bar.X.Meters, $"Bars[{i}].X");
            GeometryGuard.EnsureFinite(bar.Y.Meters, $"Bars[{i}].Y");
            GeometryGuard.EnsurePositive(bar.BarArea, $"Bars[{i}].BarArea");

            if (Math.Abs(bar.X.Meters) >= halfX)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(Bars),
                    $"Bar {i} X-coordinate ({bar.X.Meters:G4} m) must lie strictly inside (-WidthX/2, +WidthX/2).");
            }

            if (Math.Abs(bar.Y.Meters) >= halfY)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(Bars),
                    $"Bar {i} Y-coordinate ({bar.Y.Meters:G4} m) must lie strictly inside (-DepthY/2, +DepthY/2).");
            }

            totalAs += bar.BarArea.SquareMeters;
        }

        if (totalAs >= WidthX.Meters * DepthY.Meters)
        {
            throw new ArgumentException("Total reinforcement area cannot equal or exceed gross concrete area.", nameof(Bars));
        }
    }
}

/// <summary>
/// Specifies ACI 318-19 Section 6.6.4 nonsway slenderness parameters for a single principal bending axis.
/// </summary>
public sealed record Aci318SlendernessAxisInput
{
    /// <summary>Gets the unsupported column length (<c>l_u</c>). A value of zero treats the column as short on this axis.</summary>
    public Length UnsupportedLength { get; init; } = Length.Zero;

    /// <summary>Gets the effective length factor (<c>k</c>, default 1.0 for pinned-pinned nonsway column).</summary>
    public double EffectiveLengthFactor { get; init; } = 1.0;

    /// <summary>Gets the smaller factored end moment magnitude (<c>|M_1| &gt;= 0</c>).</summary>
    public Moment SmallerEndMomentM1 { get; init; } = Moment.Zero;

    /// <summary>Gets the larger factored end moment magnitude (<c>|M_2| &gt;= 0</c>).</summary>
    public Moment LargerEndMomentM2 { get; init; } = Moment.Zero;

    /// <summary>Gets whether the column is bent in single curvature or double curvature between ends.</summary>
    public Aci318CurvatureMode Curvature { get; init; } = Aci318CurvatureMode.SingleCurvature;

    /// <summary>Gets whether transverse loads act between supports (forces <c>C_m = 1.0</c> per ACI 318-19 Section 6.6.4.5.3(b)).</summary>
    public bool HasTransverseLoadsBetweenSupports { get; init; }

    /// <summary>
    /// Gets the sustained axial load ratio <c>beta_dns = P_u,sustained / P_u</c> in <c>[0, 1]</c>
    /// per ACI 318-19 Section 6.6.4.4.4 (default 0.6).
    /// </summary>
    public double SustainedLoadRatioBetaDns { get; init; } = 0.6;

    /// <summary>
    /// Gets whether <c>C_m</c> is set to <c>1.0</c> when <c>M_2,min &gt; M_2</c> per ACI 318-19 Section 6.6.4.5.4 (default <c>true</c>).
    /// </summary>
    public bool UseCmOneWhenMinEccentricityGoverns { get; init; } = true;

    /// <summary>
    /// Gets whether slenderness magnification is computed even when <c>k*l_u/r</c> is below the Section 6.2.5(b) threshold (default <c>false</c>).
    /// </summary>
    public bool ForceMagnificationWhenShort { get; init; }

    /// <summary>Validates slenderness parameters for this axis.</summary>
    public void Validate()
    {
        GeometryGuard.EnsureNonNegative(UnsupportedLength);
        GeometryGuard.EnsurePositive(EffectiveLengthFactor);
        GeometryGuard.EnsureFinite(SmallerEndMomentM1.NewtonMeters, nameof(SmallerEndMomentM1));
        GeometryGuard.EnsureFinite(LargerEndMomentM2.NewtonMeters, nameof(LargerEndMomentM2));
        GeometryGuard.EnsureFinite(SustainedLoadRatioBetaDns, nameof(SustainedLoadRatioBetaDns));

        if (SustainedLoadRatioBetaDns is < 0.0 or > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SustainedLoadRatioBetaDns),
                "Sustained load ratio beta_dns must be between 0.0 and 1.0.");
        }

        if (Math.Abs(SmallerEndMomentM1.NewtonMeters) > Math.Abs(LargerEndMomentM2.NewtonMeters) + 1e-9)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SmallerEndMomentM1),
                "Smaller end moment |M_1| cannot exceed larger end moment |M_2|.");
        }
    }
}

/// <summary>
/// Represents factored axial and biaxial bending demands (with optional Section 6.6.4 slenderness inputs)
/// for an ACI 318-19 rectangular column check.
/// </summary>
public sealed record Aci318BiaxialColumnDemands
{
    /// <summary>Gets the factored axial force (<c>P_u</c>, positive in compression, negative in tension).</summary>
    public Force FactoredAxialForce { get; init; } = Force.Zero;

    /// <summary>Gets the factored bending moment magnitude about the X-axis (<c>M_ux</c>, used when <see cref="SlendernessX"/> is null).</summary>
    public Moment FactoredMomentX { get; init; } = Moment.Zero;

    /// <summary>Gets the factored bending moment magnitude about the Y-axis (<c>M_uy</c>, used when <see cref="SlendernessY"/> is null).</summary>
    public Moment FactoredMomentY { get; init; } = Moment.Zero;

    /// <summary>Gets optional ACI 318-19 Section 6.6.4 slenderness input for bending about the X-axis.</summary>
    public Aci318SlendernessAxisInput? SlendernessX { get; init; }

    /// <summary>Gets optional ACI 318-19 Section 6.6.4 slenderness input for bending about the Y-axis.</summary>
    public Aci318SlendernessAxisInput? SlendernessY { get; init; }

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }
}

/// <summary>
/// Results of an ACI 318-19 Section 6.6.4 nonsway slenderness moment magnification evaluation for one principal axis.
/// </summary>
public sealed record Aci318SlendernessAxisResult(
    string AxisName,
    Length UnsupportedLength,
    double EffectiveLengthFactor,
    Length RadiusOfGyration,
    double SlendernessRatio,
    double SlendernessLimit,
    bool IsSlender,
    double SignedMomentRatioM1OverM2,
    double CmFactor,
    double BetaDns,
    double GrossMomentOfInertiaM4,
    double SteelMomentOfInertiaM4,
    double EffectiveStiffnessEI,
    Force CriticalBucklingLoadPc,
    double MomentMagnifierDeltaNs,
    bool IsStable,
    Moment UnmagnifiedMomentM2,
    Moment MinimumEccentricityMomentM2Min,
    Moment GoverningBaseMoment,
    Moment MagnifiedMomentMc);

/// <summary>
/// Represents a single coordinate point on an exported ACI 318-19 column P-M interaction curve.
/// </summary>
public sealed record Aci318PmCurveCoordinate(
    string Label,
    Length? NeutralAxisDepth,
    double NetTensileStrain,
    double Phi,
    Aci318SectionClassification Classification,
    Force NominalAxial,
    Moment NominalMoment,
    Force DesignAxial,
    Moment DesignMoment)
{
    /// <summary>Gets the design axial capacity <c>phi*P_n</c> in kips.</summary>
    public double DesignAxialKips => DesignAxial.ToKips();

    /// <summary>Gets the design moment capacity <c>phi*M_n</c> in kip-ft.</summary>
    public double DesignMomentKipFt => DesignMoment.ToKipFeet();

    /// <summary>Gets the nominal axial capacity <c>P_n</c> in kips.</summary>
    public double NominalAxialKips => NominalAxial.ToKips();

    /// <summary>Gets the nominal moment capacity <c>M_n</c> in kip-ft.</summary>
    public double NominalMomentKipFt => NominalMoment.ToKipFeet();
}

/// <summary>
/// Represents a 2D point projected into SVG viewport pixel coordinates.
/// </summary>
/// <param name="X">Horizontal SVG coordinate (moment axis).</param>
/// <param name="Y">Vertical SVG coordinate (axial axis, inverted for SVG top-down coordinates).</param>
/// <param name="Label">Descriptive label for tooltip or annotation rendering.</param>
public sealed record Aci318SvgPoint(double X, double Y, string Label);

/// <summary>
/// Full <c>(phi*P_n, phi*M_n)</c> and <c>(P_n, M_n)</c> interaction curve export with key milestones
/// and SVG viewport coordinate projection helpers.
/// </summary>
public sealed record Aci318PmCurveExport(
    string AxisLabel,
    IReadOnlyList<Aci318PmCurveCoordinate> Points,
    Aci318PmCurveCoordinate PureCompressionPoint,
    Aci318PmCurveCoordinate BalancedPoint,
    Aci318PmCurveCoordinate TensionControlledLimitPoint,
    Aci318PmCurveCoordinate PureBendingPoint,
    Aci318PmCurveCoordinate PureTensionPoint,
    Force MaxDesignAxial,
    Force MinDesignAxial,
    Moment MaxDesignMoment,
    Moment MaxNominalMoment,
    Force DemandAxial,
    Moment DemandUnmagnifiedMoment,
    Moment DemandMagnifiedMoment)
{
    /// <summary>
    /// Projects all interaction curve points into SVG viewport coordinates <c>(X = M, Y = P)</c>
    /// with positive axial compression at the top and zero moment at the left padding edge.
    /// </summary>
    /// <param name="viewportWidth">SVG viewport width in pixels (&gt; 2 * padding).</param>
    /// <param name="viewportHeight">SVG viewport height in pixels (&gt; 2 * padding).</param>
    /// <param name="padding">Uniform edge padding in pixels.</param>
    /// <param name="useDesignCurve">When <c>true</c>, projects <c>(phi*M_n, phi*P_n)</c>; otherwise projects nominal <c>(M_n, P_n)</c>.</param>
    public IReadOnlyList<Aci318SvgPoint> ProjectToSvg(
        double viewportWidth,
        double viewportHeight,
        double padding = 24.0,
        bool useDesignCurve = true)
    {
        var projected = new List<Aci318SvgPoint>(Points.Count);
        foreach (Aci318PmCurveCoordinate pt in Points)
        {
            Force axial = useDesignCurve ? pt.DesignAxial : pt.NominalAxial;
            Moment moment = useDesignCurve ? pt.DesignMoment : pt.NominalMoment;
            projected.Add(ProjectPointToSvg(axial, moment, viewportWidth, viewportHeight, padding, useDesignCurve, pt.Label));
        }

        return projected;
    }

    /// <summary>
    /// Projects a single <c>(P, M)</c> point into the same SVG viewport coordinate space as <see cref="ProjectToSvg"/>.
    /// </summary>
    public Aci318SvgPoint ProjectPointToSvg(
        Force axial,
        Moment moment,
        double viewportWidth,
        double viewportHeight,
        double padding = 24.0,
        bool useDesignCurve = true,
        string label = "Demand")
    {
        GeometryGuard.EnsurePositive(viewportWidth);
        GeometryGuard.EnsurePositive(viewportHeight);
        GeometryGuard.EnsureNonNegative(padding);

        double plotW = viewportWidth - (2.0 * padding);
        double plotH = viewportHeight - (2.0 * padding);
        if (plotW <= 0.0 || plotH <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(padding), "Viewport dimensions must exceed twice the padding.");
        }

        double maxM = Math.Max(
            1.0,
            Math.Max(
                useDesignCurve ? MaxDesignMoment.NewtonMeters : MaxNominalMoment.NewtonMeters,
                Math.Abs(DemandMagnifiedMoment.NewtonMeters)));
        double maxP = Math.Max(
            useDesignCurve ? MaxDesignAxial.Newtons : PureCompressionPoint.NominalAxial.Newtons,
            DemandAxial.Newtons);
        double minP = Math.Min(
            useDesignCurve ? MinDesignAxial.Newtons : PureTensionPoint.NominalAxial.Newtons,
            DemandAxial.Newtons);
        double spanP = Math.Max(1.0, maxP - minP);

        double x = padding + ((Math.Abs(moment.NewtonMeters) / maxM) * plotW);
        double y = padding + (((maxP - axial.Newtons) / spanP) * plotH);
        return new Aci318SvgPoint(x, y, label);
    }
}

/// <summary>
/// Results of the Bresler Load Contour biaxial interaction check:
/// <c>(M_ux / phi*M_nx)^alpha + (M_uy / phi*M_ny)^alpha &lt;= 1.0</c>.
/// </summary>
public sealed record Aci318BreslerLoadContourResult(
    double Alpha,
    Moment UniaxialDesignMomentX,
    Moment UniaxialDesignMomentY,
    double InteractionSum,
    double DemandCapacityRatio,
    bool IsPassing);

/// <summary>
/// Results of the Bresler Reciprocal Load biaxial interaction check:
/// <c>1 / P_ni = 1 / P_nx + 1 / P_ny - 1 / P_0</c>.
/// </summary>
public sealed record Aci318BreslerReciprocalLoadResult(
    bool IsApplicable,
    string ApplicabilityNote,
    Length EccentricityY,
    Length EccentricityX,
    Force PureCompressionNominalP0,
    Force UniaxialNominalAxialX,
    Force UniaxialNominalAxialY,
    Force BiaxialNominalAxialPni,
    double EffectivePhi,
    Force BiaxialDesignAxialPhiPni,
    double DemandCapacityRatio,
    bool IsPassing);

/// <summary>
/// Complete result of an ACI 318-19 biaxial rectangular reinforced concrete column check including
/// Section 6.6.4 slenderness moment magnification, Bresler Load Contour and Reciprocal Load checks,
/// and full <c>(phi*P_n, phi*M_n)</c> interaction curve exports for SVG visualization.
/// </summary>
public sealed record Aci318BiaxialColumnResult(
    Aci318BiaxialColumnDemands Demands,
    double Beta1,
    Stress ConcreteElasticModulus,
    Area GrossArea,
    Area TotalSteelArea,
    double ReinforcementRatioRhoG,
    Force PureCompressionNominalP0,
    Force MaxDesignAxialStrength,
    Force PureTensionDesignStrength,
    Aci318SlendernessAxisResult SlendernessX,
    Aci318SlendernessAxisResult SlendernessY,
    Moment DesignMomentDemandX,
    Moment DesignMomentDemandY,
    Aci318BreslerLoadContourResult LoadContour,
    Aci318BreslerReciprocalLoadResult ReciprocalLoad,
    Aci318PmCurveExport CurveX,
    Aci318PmCurveExport CurveY,
    double GoverningDcr,
    string GoverningMethod,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Evaluates biaxial rectangular reinforced concrete columns per ACI 318-19 Chapter 10, Chapter 22,
/// Section 6.6.4 (nonsway slenderness moment magnification), and Bresler Load Contour &amp; Reciprocal Load methods,
/// with structured <see cref="CalculationTrace"/> citations and SVG interaction curve coordinate exports.
/// </summary>
public static class Aci318BiaxialColumn
{
    private const double LayerMergeToleranceMeters = 1e-6;

    /// <summary>
    /// Evaluates a biaxial rectangular reinforced concrete column under axial load and biaxial bending
    /// with optional ACI 318-19 Section 6.6.4 nonsway slenderness moment magnification.
    /// </summary>
    public static Aci318BiaxialColumnResult Evaluate(
        Material concreteMaterial,
        Aci318BiaxialColumnParameters parameters,
        Aci318BiaxialColumnDemands demands)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(demands);
        parameters.Validate();
        demands.SlendernessX?.Validate();
        demands.SlendernessY?.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPa = fc.Pascals;
        double fcPsi = fc.ToPsi();
        double fyPa = parameters.SteelYieldStrength.Pascals;
        double esPa = parameters.SteelElasticModulus.Pascals;
        double beta1 = Aci318CodeParameters.ComputeBeta1(fc);

        // ACI 318-19 Section 19.2.2.1(b): Ec = 57,000 * sqrt(f'c) psi for normalweight concrete
        Stress ec = parameters.ConcreteElasticModulus ?? Stress.FromPsi(57_000.0 * Math.Sqrt(fcPsi));
        double ecPa = ec.Pascals;

        double bx = parameters.WidthX.Meters;
        double hy = parameters.DepthY.Meters;
        double agM2 = bx * hy;
        double astM2 = 0.0;
        double iseXM4 = 0.0;
        double iseYM4 = 0.0;

        foreach (Aci318BiaxialRebarBar bar in parameters.Bars)
        {
            double aBar = bar.BarArea.SquareMeters;
            astM2 += aBar;
            iseXM4 += aBar * bar.Y.Meters * bar.Y.Meters;
            iseYM4 += aBar * bar.X.Meters * bar.X.Meters;
        }

        double rhoG = astM2 / agM2;
        double igXM4 = (bx * hy * hy * hy) / 12.0;
        double igYM4 = (hy * bx * bx * bx) / 12.0;

        // Pure axial compression P0, Pn,max, phi*Pn,max, and pure tension phi*Pnt
        double p0N = (0.85 * fcPa * (agM2 - astM2)) + (fyPa * astM2);
        double maxAxialFactor = parameters.ConfinementType == Aci318ConfinementType.Spiral
            ? Aci318CodeParameters.MaxAxialFactorSpiral
            : Aci318CodeParameters.MaxAxialFactorTied;
        double phiComp = parameters.ConfinementType == Aci318ConfinementType.Spiral
            ? Aci318CodeParameters.PhiCompressionSpiral
            : Aci318CodeParameters.PhiCompressionTied;
        double phiPnMaxN = phiComp * maxAxialFactor * p0N;
        double phiPntN = -Aci318CodeParameters.PhiTensionControlled * fyPa * astM2;

        double puN = GeometryGuard.EnsureFinite(demands.FactoredAxialForce.Newtons, nameof(demands.FactoredAxialForce));
        double rawMxNm = Math.Abs(GeometryGuard.EnsureFinite(demands.FactoredMomentX.NewtonMeters, nameof(demands.FactoredMomentX)));
        double rawMyNm = Math.Abs(GeometryGuard.EnsureFinite(demands.FactoredMomentY.NewtonMeters, nameof(demands.FactoredMomentY)));

        var trace = new CalculationTraceBuilder();

        trace.Add(
            "ACI 318-19 Sections 10.6.1 & 19.2.2.1",
            "Column gross section, reinforcement ratio, and concrete modulus",
            "A_g = b_x * h_y; rho_g = A_st / A_g; E_c = 57000 * sqrt(f'c)",
            $"b_x = {Aci318Format.Fmt(parameters.WidthX.ToInches(), "F2")} in, h_y = {Aci318Format.Fmt(parameters.DepthY.ToInches(), "F2")} in, A_st = {Aci318Format.Fmt(Area.FromSquareMeters(astM2).ToSquareInches(), "F2")} in^2, f'c = {Aci318Format.Fmt(fcPsi, "F0")} psi",
            $"A_g = {Aci318Format.Fmt(Area.FromSquareMeters(agM2).ToSquareInches(), "F1")} in^2, rho_g = {Aci318Format.Fmt(rhoG * 100.0, "F2")}%, E_c = {Aci318Format.Fmt(ec.ToKsi(), "F1")} ksi",
            rhoG);

        trace.Add(
            "ACI 318-19 Table 22.4.2.1 & Section 22.4.2.2",
            "Pure axial compression and maximum design axial strength",
            "P_0 = 0.85*f'c*(A_g - A_st) + f_y*A_st; phi*P_n,max = phi_c * alpha * P_0",
            $"phi_c = {Aci318Format.Fmt(phiComp, "F2")}, alpha = {Aci318Format.Fmt(maxAxialFactor, "F2")}, P_0 = {Aci318Format.Fmt(Force.FromNewtons(p0N).ToKips(), "F2")} kips",
            $"phi*P_n,max = {Aci318Format.Fmt(Force.FromNewtons(phiPnMaxN).ToKips(), "F2")} kips, phi*P_nt = {Aci318Format.Fmt(Force.FromNewtons(phiPntN).ToKips(), "F2")} kips",
            phiPnMaxN);

        // Evaluate ACI 318-19 Section 6.6.4 slenderness moment magnification independently about X and Y axes
        Aci318SlendernessAxisResult slenderX = EvaluateSlendernessAxis(
            axisName: "X-Axis (Mx)",
            depthInPlaneOfBending: parameters.DepthY,
            grossInertiaM4: igXM4,
            steelInertiaM4: iseXM4,
            ecPa: ecPa,
            esPa: esPa,
            puN: puN,
            fallbackMomentNm: rawMxNm,
            stiffnessMethod: parameters.EffectiveStiffnessMethod,
            useCodeRadiusOfGyration: parameters.UseCodeRadiusOfGyration,
            input: demands.SlendernessX,
            trace: trace);

        Aci318SlendernessAxisResult slenderY = EvaluateSlendernessAxis(
            axisName: "Y-Axis (My)",
            depthInPlaneOfBending: parameters.WidthX,
            grossInertiaM4: igYM4,
            steelInertiaM4: iseYM4,
            ecPa: ecPa,
            esPa: esPa,
            puN: puN,
            fallbackMomentNm: rawMyNm,
            stiffnessMethod: parameters.EffectiveStiffnessMethod,
            useCodeRadiusOfGyration: parameters.UseCodeRadiusOfGyration,
            input: demands.SlendernessY,
            trace: trace);

        Moment mcx = slenderX.MagnifiedMomentMc;
        Moment mcy = slenderY.MagnifiedMomentMc;

        // Project 2D bars into 1D uniaxial layers for X-axis bending (depth = DepthY) and Y-axis bending (depth = WidthX)
        IReadOnlyList<Aci318ColumnReinforcementLayer> layersX = ProjectBarsToLayers(parameters.Bars, hy, projectAlongY: true);
        IReadOnlyList<Aci318ColumnReinforcementLayer> layersY = ProjectBarsToLayers(parameters.Bars, bx, projectAlongY: false);

        var uniaxialModelX = new UniaxialSectionModel(
            fcPa, fyPa, esPa, beta1, bx, hy, parameters.ConfinementType, layersX, p0N, phiPnMaxN, phiPntN);
        var uniaxialModelY = new UniaxialSectionModel(
            fcPa, fyPa, esPa, beta1, hy, bx, parameters.ConfinementType, layersY, p0N, phiPnMaxN, phiPntN);

        // Export full (phi*Pn, phi*Mn) interaction curves for SVG visualization
        Aci318PmCurveExport curveX = BuildCurveExport(
            "X-Axis (Mx)", uniaxialModelX, demands.FactoredAxialForce, slenderX.UnmagnifiedMomentM2, mcx);
        Aci318PmCurveExport curveY = BuildCurveExport(
            "Y-Axis (My)", uniaxialModelY, demands.FactoredAxialForce, slenderY.UnmagnifiedMomentM2, mcy);

        // 1. Bresler Load Contour Method
        Aci318BreslerLoadContourResult loadContour = EvaluateBreslerLoadContour(
            uniaxialModelX,
            uniaxialModelY,
            curveX,
            curveY,
            puN,
            mcx.NewtonMeters,
            mcy.NewtonMeters,
            parameters.BreslerContourExponentAlpha,
            phiPnMaxN,
            phiPntN,
            trace);

        // 2. Bresler Reciprocal Load Method
        Aci318BreslerReciprocalLoadResult reciprocalLoad = EvaluateBreslerReciprocalLoad(
            uniaxialModelX,
            uniaxialModelY,
            puN,
            mcx.NewtonMeters,
            mcy.NewtonMeters,
            p0N,
            phiPnMaxN,
            fcPa,
            agM2,
            trace);

        // Determine governing DCR and pass/fail status
        bool isStable = slenderX.IsStable && slenderY.IsStable;
        double governingDcr;
        string governingMethod;

        if (!isStable)
        {
            governingDcr = double.PositiveInfinity;
            governingMethod = "ACI 318-19 Section 6.6.4.5.2 (Euler Buckling Instability: P_u >= 0.75 * P_c)";
        }
        else if (reciprocalLoad.IsApplicable && reciprocalLoad.DemandCapacityRatio > loadContour.DemandCapacityRatio)
        {
            governingDcr = reciprocalLoad.DemandCapacityRatio;
            governingMethod = "Bresler Reciprocal Load Method (ACI 318-19 R10.4.2)";
        }
        else
        {
            governingDcr = loadContour.DemandCapacityRatio;
            governingMethod = "Bresler Load Contour Method (ACI 318-19 R10.4.2)";
        }

        bool isPassing = isStable && loadContour.IsPassing && (!reciprocalLoad.IsApplicable || reciprocalLoad.IsPassing);

        trace.Add(
            "ACI 318-19 Chapter 10 & Section 22.4",
            "Governing biaxial column demand-to-capacity summary",
            "DCR = max(DCR_contour, DCR_reciprocal) <= 1.0 and P_u < 0.75 * P_c",
            $"DCR_contour = {Aci318Format.Fmt(loadContour.DemandCapacityRatio, "F4")}, DCR_reciprocal = {(reciprocalLoad.IsApplicable ? Aci318Format.Fmt(reciprocalLoad.DemandCapacityRatio, "F4") : "N/A")}, Stable = {isStable}",
            $"Governing DCR = {(double.IsInfinity(governingDcr) ? "INF" : Aci318Format.Fmt(governingDcr, "F4"))} ({(isPassing ? "OK" : "NG")}) — {governingMethod}",
            governingDcr);

        return new Aci318BiaxialColumnResult(
            Demands: demands,
            Beta1: beta1,
            ConcreteElasticModulus: ec,
            GrossArea: Area.FromSquareMeters(agM2),
            TotalSteelArea: Area.FromSquareMeters(astM2),
            ReinforcementRatioRhoG: rhoG,
            PureCompressionNominalP0: Force.FromNewtons(p0N),
            MaxDesignAxialStrength: Force.FromNewtons(phiPnMaxN),
            PureTensionDesignStrength: Force.FromNewtons(phiPntN),
            SlendernessX: slenderX,
            SlendernessY: slenderY,
            DesignMomentDemandX: mcx,
            DesignMomentDemandY: mcy,
            LoadContour: loadContour,
            ReciprocalLoad: reciprocalLoad,
            CurveX: curveX,
            CurveY: curveY,
            GoverningDcr: governingDcr,
            GoverningMethod: governingMethod,
            IsPassing: isPassing,
            Trace: trace.Build());
    }

    private static Aci318SlendernessAxisResult EvaluateSlendernessAxis(
        string axisName,
        Length depthInPlaneOfBending,
        double grossInertiaM4,
        double steelInertiaM4,
        double ecPa,
        double esPa,
        double puN,
        double fallbackMomentNm,
        Aci318EffectiveStiffnessMethod stiffnessMethod,
        bool useCodeRadiusOfGyration,
        Aci318SlendernessAxisInput? input,
        CalculationTraceBuilder trace)
    {
        double hM = depthInPlaneOfBending.Meters;
        double rM = useCodeRadiusOfGyration ? 0.30 * hM : hM / Math.Sqrt(12.0);
        double m2MinNm = puN > 0.0
            ? puN * (Length.FromInches(0.6).Meters + (0.03 * hM))
            : 0.0;

        if (input is null || input.UnsupportedLength.Meters <= 0.0)
        {
            return new Aci318SlendernessAxisResult(
                AxisName: axisName,
                UnsupportedLength: Length.Zero,
                EffectiveLengthFactor: 1.0,
                RadiusOfGyration: Length.FromMeters(rM),
                SlendernessRatio: 0.0,
                SlendernessLimit: 40.0,
                IsSlender: false,
                SignedMomentRatioM1OverM2: 0.0,
                CmFactor: 1.0,
                BetaDns: 0.0,
                GrossMomentOfInertiaM4: grossInertiaM4,
                SteelMomentOfInertiaM4: steelInertiaM4,
                EffectiveStiffnessEI: 0.0,
                CriticalBucklingLoadPc: Force.Zero,
                MomentMagnifierDeltaNs: 1.0,
                IsStable: true,
                UnmagnifiedMomentM2: Moment.FromNewtonMeters(fallbackMomentNm),
                MinimumEccentricityMomentM2Min: Moment.FromNewtonMeters(m2MinNm),
                GoverningBaseMoment: Moment.FromNewtonMeters(fallbackMomentNm),
                MagnifiedMomentMc: Moment.FromNewtonMeters(fallbackMomentNm));
        }

        double luM = input.UnsupportedLength.Meters;
        double k = input.EffectiveLengthFactor;
        double klOverR = (k * luM) / rM;

        double m1Mag = Math.Abs(input.SmallerEndMomentM1.NewtonMeters);
        double m2Mag = Math.Abs(input.LargerEndMomentM2.NewtonMeters);

        // ACI 318-19 sign convention: M1/M2 is negative for single curvature, positive for double curvature.
        double signedM1OverM2;
        if (m2Mag > 1e-9)
        {
            double absRatio = Math.Clamp(m1Mag / m2Mag, 0.0, 1.0);
            signedM1OverM2 = input.Curvature == Aci318CurvatureMode.SingleCurvature ? -absRatio : absRatio;
        }
        else
        {
            signedM1OverM2 = input.Curvature == Aci318CurvatureMode.SingleCurvature ? -1.0 : 0.0;
        }

        // ACI 318-19 Section 6.2.5(b): Nonsway slenderness neglect limit
        double slendernessLimit = Math.Min(34.0 + (12.0 * signedM1OverM2), 40.0);
        bool isSlender = klOverR > slendernessLimit;
        bool applyMagnification = (isSlender || input.ForceMagnificationWhenShort) && puN > 0.0;

        double betaDns = input.SustainedLoadRatioBetaDns;
        double eiEff = stiffnessMethod == Aci318EffectiveStiffnessMethod.ConcreteAndSteel
            ? ((0.2 * ecPa * grossInertiaM4) + (esPa * steelInertiaM4)) / (1.0 + betaDns)
            : (0.4 * ecPa * grossInertiaM4) / (1.0 + betaDns);

        // ACI 318-19 Section 6.6.4.4.2: Euler critical buckling load Pc
        double klM = k * luM;
        double pcN = (Math.PI * Math.PI * eiEff) / (klM * klM);

        // ACI 318-19 Section 6.6.4.5.3 & 6.6.4.5.4: Cm factor and minimum eccentricity M2,min
        bool minEccGoverns = m2MinNm > m2Mag;
        double cm;
        if (input.HasTransverseLoadsBetweenSupports || m2Mag <= 1e-9)
        {
            cm = 1.0;
        }
        else if (minEccGoverns && input.UseCmOneWhenMinEccentricityGoverns)
        {
            cm = 1.0;
        }
        else
        {
            cm = 0.6 - (0.4 * signedM1OverM2);
        }

        double baseMomentNm = applyMagnification ? Math.Max(m2Mag, m2MinNm) : m2Mag;
        double deltaNs = 1.0;
        bool isStable = true;
        double mcNm = baseMomentNm;

        if (applyMagnification)
        {
            double denom = 1.0 - (puN / (0.75 * pcN));
            if (denom <= 0.0)
            {
                isStable = false;
                deltaNs = double.PositiveInfinity;
                mcNm = double.PositiveInfinity;
            }
            else
            {
                deltaNs = Math.Max(1.0, cm / denom);
                mcNm = deltaNs * baseMomentNm;
            }
        }

        string stiffnessEq = stiffnessMethod == Aci318EffectiveStiffnessMethod.ConcreteAndSteel
            ? "Eq. 6.6.4.4.4(b): (EI)_eff = (0.2*E_c*I_g + E_s*I_se) / (1 + beta_dns)"
            : "Eq. 6.6.4.4.4(a): (EI)_eff = 0.4*E_c*I_g / (1 + beta_dns)";

        trace.Add(
            "ACI 318-19 Section 6.2.5(b) & Section 6.6.4.4",
            $"{axisName} slenderness check and Euler critical load P_c",
            $"k*l_u/r <= min(34 + 12*M_1/M_2, 40); {stiffnessEq}; P_c = pi^2 * (EI)_eff / (k*l_u)^2",
            $"k*l_u/r = {Aci318Format.Fmt(klOverR, "F2")} vs limit {Aci318Format.Fmt(slendernessLimit, "F2")} ({(isSlender ? "Slender" : "Short")}), beta_dns = {Aci318Format.Fmt(betaDns, "F3")}",
            $"P_c = {Aci318Format.Fmt(Force.FromNewtons(pcN).ToKips(), "F2")} kips",
            pcN);

        trace.Add(
            "ACI 318-19 Section 6.6.4.5",
            $"{axisName} nonsway moment magnifier delta_ns and magnified moment M_c",
            "M_2,min = P_u*(0.6 + 0.03*h); C_m = 0.6 - 0.4*(M_1/M_2); delta_ns = max(1.0, C_m / (1 - P_u/(0.75*P_c))); M_c = delta_ns * max(M_2, M_2,min)",
            $"M_2 = {Aci318Format.Fmt(Moment.FromNewtonMeters(m2Mag).ToKipFeet(), "F2")} kip-ft, M_2,min = {Aci318Format.Fmt(Moment.FromNewtonMeters(m2MinNm).ToKipFeet(), "F2")} kip-ft, C_m = {Aci318Format.Fmt(cm, "F4")}",
            isStable
                ? $"delta_ns = {Aci318Format.Fmt(deltaNs, "F4")}, M_c = {Aci318Format.Fmt(Moment.FromNewtonMeters(mcNm).ToKipFeet(), "F2")} kip-ft"
                : "UNSTABLE (P_u >= 0.75 * P_c)",
            mcNm);

        return new Aci318SlendernessAxisResult(
            AxisName: axisName,
            UnsupportedLength: input.UnsupportedLength,
            EffectiveLengthFactor: k,
            RadiusOfGyration: Length.FromMeters(rM),
            SlendernessRatio: klOverR,
            SlendernessLimit: slendernessLimit,
            IsSlender: isSlender,
            SignedMomentRatioM1OverM2: signedM1OverM2,
            CmFactor: cm,
            BetaDns: betaDns,
            GrossMomentOfInertiaM4: grossInertiaM4,
            SteelMomentOfInertiaM4: steelInertiaM4,
            EffectiveStiffnessEI: eiEff,
            CriticalBucklingLoadPc: Force.FromNewtons(pcN),
            MomentMagnifierDeltaNs: deltaNs,
            IsStable: isStable,
            UnmagnifiedMomentM2: Moment.FromNewtonMeters(m2Mag),
            MinimumEccentricityMomentM2Min: Moment.FromNewtonMeters(m2MinNm),
            GoverningBaseMoment: Moment.FromNewtonMeters(baseMomentNm),
            MagnifiedMomentMc: Moment.FromNewtonMeters(mcNm));
    }

    private static Aci318BreslerLoadContourResult EvaluateBreslerLoadContour(
        UniaxialSectionModel modelX,
        UniaxialSectionModel modelY,
        Aci318PmCurveExport curveX,
        Aci318PmCurveExport curveY,
        double puN,
        double mcxNm,
        double mcyNm,
        double alpha,
        double phiPnMaxN,
        double phiPntN,
        CalculationTraceBuilder trace)
    {
        if (double.IsInfinity(mcxNm) || double.IsInfinity(mcyNm))
        {
            return new Aci318BreslerLoadContourResult(
                Alpha: alpha,
                UniaxialDesignMomentX: Moment.Zero,
                UniaxialDesignMomentY: Moment.Zero,
                InteractionSum: double.PositiveInfinity,
                DemandCapacityRatio: double.PositiveInfinity,
                IsPassing: false);
        }

        // Axial capacity bounds check
        if (puN > phiPnMaxN + 1e-6)
        {
            double axialDcr = puN / phiPnMaxN;
            trace.Add(
                "ACI 318-19 Table 22.4.2.1 & R10.4.2",
                "Bresler Load Contour check (axial compression exceeds phi*P_n,max)",
                "P_u <= phi*P_n,max",
                $"P_u = {Aci318Format.Fmt(Force.FromNewtons(puN).ToKips(), "F2")} kips > phi*P_n,max = {Aci318Format.Fmt(Force.FromNewtons(phiPnMaxN).ToKips(), "F2")} kips",
                $"DCR = {Aci318Format.Fmt(axialDcr, "F4")} (NG)",
                axialDcr);

            return new Aci318BreslerLoadContourResult(
                Alpha: alpha,
                UniaxialDesignMomentX: Moment.Zero,
                UniaxialDesignMomentY: Moment.Zero,
                InteractionSum: double.PositiveInfinity,
                DemandCapacityRatio: axialDcr,
                IsPassing: false);
        }

        if (puN < phiPntN - 1e-6)
        {
            double axialDcr = Math.Abs(puN) / Math.Abs(phiPntN);
            trace.Add(
                "ACI 318-19 Section 22.4.3.1 & R10.4.2",
                "Bresler Load Contour check (axial tension exceeds phi*P_nt)",
                "|P_u| <= |phi*P_nt|",
                $"P_u = {Aci318Format.Fmt(Force.FromNewtons(puN).ToKips(), "F2")} kips < phi*P_nt = {Aci318Format.Fmt(Force.FromNewtons(phiPntN).ToKips(), "F2")} kips",
                $"DCR = {Aci318Format.Fmt(axialDcr, "F4")} (NG)",
                axialDcr);

            return new Aci318BreslerLoadContourResult(
                Alpha: alpha,
                UniaxialDesignMomentX: Moment.Zero,
                UniaxialDesignMomentY: Moment.Zero,
                InteractionSum: double.PositiveInfinity,
                DemandCapacityRatio: axialDcr,
                IsPassing: false);
        }

        double phiMnxNm = SolveDesignMomentAtAxialLoad(modelX, curveX, puN);
        double phiMnyNm = SolveDesignMomentAtAxialLoad(modelY, curveY, puN);

        // Pure axial demand (zero moments)
        if (mcxNm <= 1e-9 && mcyNm <= 1e-9)
        {
            double axialDcr = puN >= 0.0
                ? puN / phiPnMaxN
                : Math.Abs(puN) / Math.Abs(phiPntN);

            trace.Add(
                "ACI 318-19 R10.4.2 (Bresler Load Contour)",
                "Bresler Load Contour check (pure axial load)",
                "DCR = P_u / phi*P_n,max",
                $"P_u = {Aci318Format.Fmt(Force.FromNewtons(puN).ToKips(), "F2")} kips, M_cx = 0, M_cy = 0",
                $"DCR_contour = {Aci318Format.Fmt(axialDcr, "F4")} ({(axialDcr <= 1.0 ? "OK" : "NG")})",
                axialDcr);

            return new Aci318BreslerLoadContourResult(
                Alpha: alpha,
                UniaxialDesignMomentX: Moment.FromNewtonMeters(phiMnxNm),
                UniaxialDesignMomentY: Moment.FromNewtonMeters(phiMnyNm),
                InteractionSum: 0.0,
                DemandCapacityRatio: axialDcr,
                IsPassing: axialDcr <= 1.0);
        }

        double ratioX = mcxNm <= 1e-9 ? 0.0 : (phiMnxNm > 1e-9 ? mcxNm / phiMnxNm : double.PositiveInfinity);
        double ratioY = mcyNm <= 1e-9 ? 0.0 : (phiMnyNm > 1e-9 ? mcyNm / phiMnyNm : double.PositiveInfinity);

        double sum = Math.Pow(ratioX, alpha) + Math.Pow(ratioY, alpha);
        double dcr = double.IsInfinity(sum) ? double.PositiveInfinity : Math.Pow(sum, 1.0 / alpha);

        trace.Add(
            "ACI 318-19 R10.4.2 (Bresler Load Contour)",
            "Biaxial interaction check via Bresler Load Contour method",
            "(M_ux / phi*M_nx)^alpha + (M_uy / phi*M_ny)^alpha <= 1.0; DCR = [sum]^(1/alpha)",
            $"M_cx = {Aci318Format.Fmt(Moment.FromNewtonMeters(mcxNm).ToKipFeet(), "F2")} kip-ft, phi*M_nx = {Aci318Format.Fmt(Moment.FromNewtonMeters(phiMnxNm).ToKipFeet(), "F2")} kip-ft, M_cy = {Aci318Format.Fmt(Moment.FromNewtonMeters(mcyNm).ToKipFeet(), "F2")} kip-ft, phi*M_ny = {Aci318Format.Fmt(Moment.FromNewtonMeters(phiMnyNm).ToKipFeet(), "F2")} kip-ft, alpha = {Aci318Format.Fmt(alpha, "F2")}",
            $"Interaction Sum = {Aci318Format.Fmt(sum, "F4")}, DCR_contour = {Aci318Format.Fmt(dcr, "F4")} ({(dcr <= 1.0 ? "OK" : "NG")})",
            dcr);

        return new Aci318BreslerLoadContourResult(
            Alpha: alpha,
            UniaxialDesignMomentX: Moment.FromNewtonMeters(phiMnxNm),
            UniaxialDesignMomentY: Moment.FromNewtonMeters(phiMnyNm),
            InteractionSum: sum,
            DemandCapacityRatio: dcr,
            IsPassing: dcr <= 1.0);
    }

    private static Aci318BreslerReciprocalLoadResult EvaluateBreslerReciprocalLoad(
        UniaxialSectionModel modelX,
        UniaxialSectionModel modelY,
        double puN,
        double mcxNm,
        double mcyNm,
        double p0N,
        double phiPnMaxN,
        double fcPa,
        double agM2,
        CalculationTraceBuilder trace)
    {
        if (puN <= 1e-6 || double.IsInfinity(mcxNm) || double.IsInfinity(mcyNm))
        {
            trace.Add(
                "ACI 318-19 R10.4.2 (Bresler Reciprocal Load)",
                "Bresler Reciprocal Load applicability check",
                "1/P_ni = 1/P_nx + 1/P_ny - 1/P_0 (requires compressive P_u > 0)",
                $"P_u = {Aci318Format.Fmt(Force.FromNewtons(puN).ToKips(), "F2")} kips",
                "Not applicable (non-compressive axial load or buckling instability); Load Contour governs.",
                0.0);

            return new Aci318BreslerReciprocalLoadResult(
                IsApplicable: false,
                ApplicabilityNote: "Reciprocal Load method requires positive compressive axial force P_u > 0.",
                EccentricityY: Length.Zero,
                EccentricityX: Length.Zero,
                PureCompressionNominalP0: Force.FromNewtons(p0N),
                UniaxialNominalAxialX: Force.Zero,
                UniaxialNominalAxialY: Force.Zero,
                BiaxialNominalAxialPni: Force.Zero,
                EffectivePhi: 0.0,
                BiaxialDesignAxialPhiPni: Force.Zero,
                DemandCapacityRatio: 0.0,
                IsPassing: true);
        }

        // Eccentricity ey causes moment Mx about X-axis; eccentricity ex causes moment My about Y-axis
        double eyM = mcxNm / puN;
        double exM = mcyNm / puN;

        (double pnxN, double phiX) = SolveNominalAxialAtEccentricity(modelX, eyM);
        (double pnyN, double phiY) = SolveNominalAxialAtEccentricity(modelY, exM);

        double invPni = (1.0 / pnxN) + (1.0 / pnyN) - (1.0 / p0N);
        if (pnxN <= 1e-6 || pnyN <= 1e-6 || invPni <= 1e-15)
        {
            trace.Add(
                "ACI 318-19 R10.4.2 (Bresler Reciprocal Load)",
                "Bresler Reciprocal Load check",
                "1/P_ni = 1/P_nx + 1/P_ny - 1/P_0",
                $"e_y = {Aci318Format.Fmt(Length.FromMeters(eyM).ToInches(), "F3")} in, e_x = {Aci318Format.Fmt(Length.FromMeters(exM).ToInches(), "F3")} in",
                "Not applicable (eccentricities fall outside compressive reciprocal load range); Load Contour governs.",
                0.0);

            return new Aci318BreslerReciprocalLoadResult(
                IsApplicable: false,
                ApplicabilityNote: "Uniaxial eccentric capacities fall outside valid reciprocal load range.",
                EccentricityY: Length.FromMeters(eyM),
                EccentricityX: Length.FromMeters(exM),
                PureCompressionNominalP0: Force.FromNewtons(p0N),
                UniaxialNominalAxialX: Force.FromNewtons(pnxN),
                UniaxialNominalAxialY: Force.FromNewtons(pnyN),
                BiaxialNominalAxialPni: Force.Zero,
                EffectivePhi: Math.Min(phiX, phiY),
                BiaxialDesignAxialPhiPni: Force.Zero,
                DemandCapacityRatio: 0.0,
                IsPassing: true);
        }

        double pniN = 1.0 / invPni;
        double phiEff = Math.Min(phiX, phiY);
        double phiPniN = Math.Min(phiEff * pniN, phiPnMaxN);
        double dcr = puN / phiPniN;

        bool lowAxialWarning = puN < (0.10 * fcPa * agM2);
        string note = lowAxialWarning
            ? "Applicable (note: P_u < 0.10*f'c*A_g; Load Contour method is generally preferred at low axial loads)."
            : "Applicable (P_u >= 0.10*f'c*A_g).";

        trace.Add(
            "ACI 318-19 R10.4.2 (Bresler Reciprocal Load)",
            "Biaxial axial capacity via Bresler Reciprocal Load method",
            "1/P_ni = 1/P_nx + 1/P_ny - 1/P_0; phi*P_ni = min(phi * P_ni, phi*P_n,max)",
            $"e_y = {Aci318Format.Fmt(Length.FromMeters(eyM).ToInches(), "F3")} in -> P_nx = {Aci318Format.Fmt(Force.FromNewtons(pnxN).ToKips(), "F2")} kips; e_x = {Aci318Format.Fmt(Length.FromMeters(exM).ToInches(), "F3")} in -> P_ny = {Aci318Format.Fmt(Force.FromNewtons(pnyN).ToKips(), "F2")} kips; P_0 = {Aci318Format.Fmt(Force.FromNewtons(p0N).ToKips(), "F2")} kips",
            $"P_ni = {Aci318Format.Fmt(Force.FromNewtons(pniN).ToKips(), "F2")} kips, phi*P_ni = {Aci318Format.Fmt(Force.FromNewtons(phiPniN).ToKips(), "F2")} kips (phi = {Aci318Format.Fmt(phiEff, "F3")}), DCR_reciprocal = {Aci318Format.Fmt(dcr, "F4")} ({(dcr <= 1.0 ? "OK" : "NG")})",
            dcr);

        return new Aci318BreslerReciprocalLoadResult(
            IsApplicable: true,
            ApplicabilityNote: note,
            EccentricityY: Length.FromMeters(eyM),
            EccentricityX: Length.FromMeters(exM),
            PureCompressionNominalP0: Force.FromNewtons(p0N),
            UniaxialNominalAxialX: Force.FromNewtons(pnxN),
            UniaxialNominalAxialY: Force.FromNewtons(pnyN),
            BiaxialNominalAxialPni: Force.FromNewtons(pniN),
            EffectivePhi: phiEff,
            BiaxialDesignAxialPhiPni: Force.FromNewtons(phiPniN),
            DemandCapacityRatio: dcr,
            IsPassing: dcr <= 1.0);
    }

    private static IReadOnlyList<Aci318ColumnReinforcementLayer> ProjectBarsToLayers(
        IReadOnlyList<Aci318BiaxialRebarBar> bars,
        double depthInPlaneM,
        bool projectAlongY)
    {
        double halfDepth = 0.5 * depthInPlaneM;
        var raw = new List<(double DepthFromCompFace, double AreaM2)>(bars.Count);

        foreach (Aci318BiaxialRebarBar bar in bars)
        {
            double coord = projectAlongY ? bar.Y.Meters : bar.X.Meters;
            double dFromCompFace = halfDepth - coord;
            raw.Add((dFromCompFace, bar.BarArea.SquareMeters));
        }

        raw.Sort((a, b) => a.DepthFromCompFace.CompareTo(b.DepthFromCompFace));

        var layers = new List<Aci318ColumnReinforcementLayer>();
        foreach ((double d, double area) in raw)
        {
            if (layers.Count > 0 && Math.Abs(layers[^1].DepthFromCompressionFace.Meters - d) <= LayerMergeToleranceMeters)
            {
                Aci318ColumnReinforcementLayer prev = layers[^1];
                layers[^1] = new Aci318ColumnReinforcementLayer(
                    prev.DepthFromCompressionFace,
                    Area.FromSquareMeters(prev.SteelArea.SquareMeters + area));
            }
            else
            {
                layers.Add(new Aci318ColumnReinforcementLayer(Length.FromMeters(d), Area.FromSquareMeters(area)));
            }
        }

        return layers;
    }

    private static Aci318PmCurveExport BuildCurveExport(
        string axisLabel,
        UniaxialSectionModel model,
        Force demandAxial,
        Moment demandUnmagnifiedMoment,
        Moment demandMagnifiedMoment)
    {
        double cBalanced = model.CBalanced;
        double cTensionControlled = model.CTensionControlled;
        double cPureBending = model.CPureBending;
        double? cAxialCap = model.SolveAxialCapC();

        var pureComp = new Aci318PmCurveCoordinate(
            Label: "Pure Compression",
            NeutralAxisDepth: null,
            NetTensileStrain: -Aci318CodeParameters.UltimateConcreteStrain,
            Phi: model.PhiComp,
            Classification: Aci318SectionClassification.CompressionControlled,
            NominalAxial: Force.FromNewtons(model.P0N),
            NominalMoment: Moment.Zero,
            DesignAxial: Force.FromNewtons(model.PhiPnMaxN),
            DesignMoment: Moment.Zero);

        var pureTension = new Aci318PmCurveCoordinate(
            Label: "Pure Tension",
            NeutralAxisDepth: null,
            NetTensileStrain: double.PositiveInfinity,
            Phi: Aci318CodeParameters.PhiTensionControlled,
            Classification: Aci318SectionClassification.TensionControlled,
            NominalAxial: Force.FromNewtons(model.PntN),
            NominalMoment: Moment.Zero,
            DesignAxial: Force.FromNewtons(model.PhiPntN),
            DesignMoment: Moment.Zero);

        Aci318PmCurveCoordinate balanced = model.EvaluateAtC("Balanced", cBalanced);
        Aci318PmCurveCoordinate tcLimit = model.EvaluateAtC("Tension-Controlled Limit", cTensionControlled);
        Aci318PmCurveCoordinate pureBending = model.EvaluateAtC("Pure Bending", cPureBending);

        // Dense descending set of neutral axis depths for smooth SVG polyline rendering
        var cSamples = new SortedSet<double>(Comparer<double>.Create((x, y) => y.CompareTo(x)));
        double[] multipliers =
        [
            4.0, 2.5, 1.8, 1.4, 1.2, 1.05, 0.95, 0.85, 0.78, 0.72, 0.66, 0.60, 0.55,
            0.50, 0.45, 0.40, 0.35, 0.30, 0.26, 0.22, 0.18, 0.15, 0.12, 0.09, 0.06, 0.04, 0.025, 0.015,
        ];

        foreach (double m in multipliers)
        {
            cSamples.Add(m * model.DepthM);
        }

        if (cAxialCap.HasValue)
        {
            cSamples.Add(cAxialCap.Value);
        }

        cSamples.Add(cBalanced);
        cSamples.Add(cTensionControlled);
        cSamples.Add(cPureBending);

        // Extra resolution across the phi transition zone
        for (int k = 1; k <= 8; k++)
        {
            double frac = k / 9.0;
            cSamples.Add(cBalanced + (frac * (cTensionControlled - cBalanced)));
        }

        var points = new List<Aci318PmCurveCoordinate>(cSamples.Count + 2) { pureComp };

        foreach (double cVal in cSamples)
        {
            if (cVal <= 1e-6)
            {
                continue;
            }

            if (Math.Abs(cVal - cBalanced) < 1e-9)
            {
                points.Add(balanced);
            }
            else if (Math.Abs(cVal - cTensionControlled) < 1e-9)
            {
                points.Add(tcLimit);
            }
            else if (Math.Abs(cVal - cPureBending) < 1e-9)
            {
                points.Add(pureBending);
            }
            else if (cAxialCap.HasValue && Math.Abs(cVal - cAxialCap.Value) < 1e-9)
            {
                points.Add(model.EvaluateAtC("Max Axial Cap", cVal));
            }
            else
            {
                points.Add(model.EvaluateAtC($"c = {Aci318Format.Fmt(Length.FromMeters(cVal).ToInches(), "F2")} in", cVal));
            }
        }

        points.Add(pureTension);

        double maxDesignMNm = points.Max(p => p.DesignMoment.NewtonMeters);
        double maxNominalMNm = points.Max(p => p.NominalMoment.NewtonMeters);

        return new Aci318PmCurveExport(
            AxisLabel: axisLabel,
            Points: points,
            PureCompressionPoint: pureComp,
            BalancedPoint: balanced,
            TensionControlledLimitPoint: tcLimit,
            PureBendingPoint: pureBending,
            PureTensionPoint: pureTension,
            MaxDesignAxial: Force.FromNewtons(model.PhiPnMaxN),
            MinDesignAxial: Force.FromNewtons(model.PhiPntN),
            MaxDesignMoment: Moment.FromNewtonMeters(maxDesignMNm),
            MaxNominalMoment: Moment.FromNewtonMeters(maxNominalMNm),
            DemandAxial: demandAxial,
            DemandUnmagnifiedMoment: demandUnmagnifiedMoment,
            DemandMagnifiedMoment: demandMagnifiedMoment);
    }

    private static double SolveDesignMomentAtAxialLoad(
        UniaxialSectionModel model,
        Aci318PmCurveExport curve,
        double puN)
    {
        // If Pu is right at the flat maximum axial cap, return the cap-corner design moment
        if (Math.Abs(puN - model.PhiPnMaxN) <= 1e-3)
        {
            double? cCap = model.SolveAxialCapC();
            return cCap.HasValue ? model.EvaluateAtC("Cap", cCap.Value).DesignMoment.NewtonMeters : 0.0;
        }

        double bestPhiMn = 0.0;

        // Scan adjacent curve points to bracket all roots of phi*Pn(c) = Pu and refine each with bisection
        for (int i = 0; i < curve.Points.Count - 1; i++)
        {
            Aci318PmCurveCoordinate p1 = curve.Points[i];
            Aci318PmCurveCoordinate p2 = curve.Points[i + 1];

            double y1 = p1.DesignAxial.Newtons;
            double y2 = p2.DesignAxial.Newtons;

            bool brackets = (y1 >= puN - 1e-6 && y2 <= puN + 1e-6) || (y2 >= puN - 1e-6 && y1 <= puN + 1e-6);
            if (!brackets)
            {
                continue;
            }

            if (p1.NeutralAxisDepth.HasValue && p2.NeutralAxisDepth.HasValue)
            {
                double cHi = p1.NeutralAxisDepth.Value.Meters;
                double cLo = p2.NeutralAxisDepth.Value.Meters;
                double fHi = y1 - puN;
                double fLo = y2 - puN;

                if (Math.Abs(fHi) <= 1e-6)
                {
                    bestPhiMn = Math.Max(bestPhiMn, p1.DesignMoment.NewtonMeters);
                    continue;
                }

                if (Math.Abs(fLo) <= 1e-6)
                {
                    bestPhiMn = Math.Max(bestPhiMn, p2.DesignMoment.NewtonMeters);
                    continue;
                }

                // Bisection refinement on neutral axis depth c
                for (int iter = 0; iter < 60; iter++)
                {
                    double cMid = 0.5 * (cLo + cHi);
                    Aci318PmCurveCoordinate mid = model.EvaluateAtC("Mid", cMid);
                    double fMid = mid.DesignAxial.Newtons - puN;

                    if (Math.Abs(fMid) <= 1e-3 || Math.Abs(cHi - cLo) <= 1e-11)
                    {
                        bestPhiMn = Math.Max(bestPhiMn, mid.DesignMoment.NewtonMeters);
                        break;
                    }

                    if ((fHi > 0.0 && fMid > 0.0) || (fHi < 0.0 && fMid < 0.0))
                    {
                        cHi = cMid;
                        fHi = fMid;
                    }
                    else
                    {
                        cLo = cMid;
                    }

                    if (iter == 59)
                    {
                        bestPhiMn = Math.Max(bestPhiMn, mid.DesignMoment.NewtonMeters);
                    }
                }
            }
            else
            {
                // Linear interpolation on end segment connecting to pure compression or pure tension
                double denom = y2 - y1;
                double frac = Math.Abs(denom) > 1e-9 ? Math.Clamp((puN - y1) / denom, 0.0, 1.0) : 0.0;
                double mInterp = p1.DesignMoment.NewtonMeters + (frac * (p2.DesignMoment.NewtonMeters - p1.DesignMoment.NewtonMeters));
                bestPhiMn = Math.Max(bestPhiMn, mInterp);
            }
        }

        return bestPhiMn;
    }

    private static (double NominalAxialN, double Phi) SolveNominalAxialAtEccentricity(
        UniaxialSectionModel model,
        double eccentricityM)
    {
        if (eccentricityM <= 1e-12)
        {
            return (model.P0N, model.PhiComp);
        }

        // Solve f(c) = Mn(c) - e * Pn(c) = 0 for c in [cPureBending, cMax]
        double cLo = model.CPureBending;
        double fLo = model.EvaluateRawAtC(cLo).MnNm - (eccentricityM * model.EvaluateRawAtC(cLo).PnN);
        if (fLo <= 0.0)
        {
            (double pn0, _, double phi0) = model.EvaluateRawAtC(cLo);
            return (Math.Max(0.0, pn0), phi0);
        }

        // Expand upper bracket until Mn(cHi) - e * Pn(cHi) <= 0
        double cHi = model.DepthM;
        double fHi = 1.0;
        for (int expand = 0; expand < 30; expand++)
        {
            (double pn, double mn, _) = model.EvaluateRawAtC(cHi);
            fHi = mn - (eccentricityM * pn);
            if (fHi <= 0.0)
            {
                break;
            }

            cHi *= 2.0;
        }

        if (fHi > 0.0)
        {
            return (model.P0N, model.PhiComp);
        }

        for (int iter = 0; iter < 80; iter++)
        {
            double cMid = 0.5 * (cLo + cHi);
            (double pn, double mn, double phi) = model.EvaluateRawAtC(cMid);
            double fMid = mn - (eccentricityM * pn);

            if (Math.Abs(fMid) <= 1e-4 || (cHi - cLo) <= 1e-12)
            {
                return (pn, phi);
            }

            if (fMid > 0.0)
            {
                cLo = cMid;
            }
            else
            {
                cHi = cMid;
            }
        }

        (double pnFinal, _, double phiFinal) = model.EvaluateRawAtC(0.5 * (cLo + cHi));
        return (pnFinal, phiFinal);
    }

    private sealed class UniaxialSectionModel
    {
        private readonly double _fcPa;
        private readonly double _fyPa;
        private readonly double _esPa;
        private readonly double _epsTy;
        private readonly double _beta1;
        private readonly double _widthM;
        private readonly double _ypcM;
        private readonly double _dtM;
        private readonly Aci318ConfinementType _confinement;
        private readonly IReadOnlyList<Aci318ColumnReinforcementLayer> _layers;

        public UniaxialSectionModel(
            double fcPa,
            double fyPa,
            double esPa,
            double beta1,
            double widthM,
            double depthM,
            Aci318ConfinementType confinement,
            IReadOnlyList<Aci318ColumnReinforcementLayer> layers,
            double p0N,
            double phiPnMaxN,
            double phiPntN)
        {
            _fcPa = fcPa;
            _fyPa = fyPa;
            _esPa = esPa;
            _epsTy = fyPa / esPa;
            _beta1 = beta1;
            _widthM = widthM;
            DepthM = depthM;
            _confinement = confinement;
            _layers = layers;
            P0N = p0N;
            PhiPnMaxN = phiPnMaxN;
            PhiPntN = phiPntN;
            PntN = -fyPa * layers.Sum(l => l.SteelArea.SquareMeters);
            PhiComp = confinement == Aci318ConfinementType.Spiral
                ? Aci318CodeParameters.PhiCompressionSpiral
                : Aci318CodeParameters.PhiCompressionTied;

            double ag = widthM * depthM;
            double numYpc = 0.85 * fcPa * ag * (0.5 * depthM);
            double denYpc = 0.85 * fcPa * ag;
            double dt = 0.0;

            foreach (Aci318ColumnReinforcementLayer layer in layers)
            {
                double di = layer.DepthFromCompressionFace.Meters;
                double netSteel = layer.SteelArea.SquareMeters * (fyPa - (0.85 * fcPa));
                numYpc += netSteel * di;
                denYpc += netSteel;
                if (di > dt)
                {
                    dt = di;
                }
            }

            _ypcM = numYpc / denYpc;
            _dtM = dt;

            CBalanced = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + _epsTy)) * _dtM;
            CTensionControlled = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + _epsTy + 0.003)) * _dtM;
            CPureBending = SolvePureBendingC();
        }

        public double DepthM { get; }
        public double P0N { get; }
        public double PntN { get; }
        public double PhiPnMaxN { get; }
        public double PhiPntN { get; }
        public double PhiComp { get; }
        public double CBalanced { get; }
        public double CTensionControlled { get; }
        public double CPureBending { get; }

        public (double PnN, double MnNm, double Phi) EvaluateRawAtC(double c)
        {
            double a = Math.Min(_beta1 * c, DepthM);
            double cc = 0.85 * _fcPa * a * _widthM;
            double pn = cc;
            double mn = cc * (_ypcM - (0.5 * a));

            foreach (Aci318ColumnReinforcementLayer layer in _layers)
            {
                double di = layer.DepthFromCompressionFace.Meters;
                double asi = layer.SteelArea.SquareMeters;
                double epsi = Aci318CodeParameters.UltimateConcreteStrain * ((c - di) / c);
                double fsi = Math.Clamp(_esPa * epsi, -_fyPa, _fyPa);
                double displacedConcrete = di < a ? 0.85 * _fcPa : 0.0;
                double fBar = asi * (fsi - displacedConcrete);
                pn += fBar;
                mn += fBar * (_ypcM - di);
            }

            double epsT = Aci318CodeParameters.UltimateConcreteStrain * ((_dtM - c) / c);
            (double phi, _) = Aci318CodeParameters.ComputePhi(epsT, _epsTy, _confinement);
            return (pn, Math.Max(0.0, mn), phi);
        }

        public Aci318PmCurveCoordinate EvaluateAtC(string label, double c)
        {
            (double pn, double mn, double phi) = EvaluateRawAtC(c);
            double epsT = Aci318CodeParameters.UltimateConcreteStrain * ((_dtM - c) / c);
            (_, Aci318SectionClassification cls) = Aci318CodeParameters.ComputePhi(epsT, _epsTy, _confinement);

            double phiPn = Math.Min(phi * pn, PhiPnMaxN);
            double phiMn = phi * mn;

            return new Aci318PmCurveCoordinate(
                Label: label,
                NeutralAxisDepth: Length.FromMeters(c),
                NetTensileStrain: epsT,
                Phi: phi,
                Classification: cls,
                NominalAxial: Force.FromNewtons(pn),
                NominalMoment: Moment.FromNewtonMeters(mn),
                DesignAxial: Force.FromNewtons(phiPn),
                DesignMoment: Moment.FromNewtonMeters(phiMn));
        }

        public double? SolveAxialCapC()
        {
            // Find neutral axis depth c where uncapped phi * Pn(c) == PhiPnMaxN
            double cLo = CBalanced;
            double cHi = DepthM * 2.0;

            (double pnLo, _, double phiLo) = EvaluateRawAtC(cLo);
            if (phiLo * pnLo >= PhiPnMaxN)
            {
                return null;
            }

            for (int expand = 0; expand < 15; expand++)
            {
                (double pnHi, _, double phiHi) = EvaluateRawAtC(cHi);
                if (phiHi * pnHi >= PhiPnMaxN)
                {
                    break;
                }

                cHi *= 2.0;
            }

            for (int iter = 0; iter < 60; iter++)
            {
                double cMid = 0.5 * (cLo + cHi);
                (double pnMid, _, double phiMid) = EvaluateRawAtC(cMid);
                double diff = (phiMid * pnMid) - PhiPnMaxN;

                if (Math.Abs(diff) <= 1e-3 || (cHi - cLo) <= 1e-11)
                {
                    return cMid;
                }

                if (diff > 0.0)
                {
                    cHi = cMid;
                }
                else
                {
                    cLo = cMid;
                }
            }

            return 0.5 * (cLo + cHi);
        }

        private double SolvePureBendingC()
        {
            double lo = 1e-6;
            double hi = DepthM;

            for (int iter = 0; iter < 100; iter++)
            {
                double mid = 0.5 * (lo + hi);
                (double pn, _, _) = EvaluateRawAtC(mid);

                if (Math.Abs(pn) < 1e-3 || (hi - lo) < 1e-12)
                {
                    return mid;
                }

                if (pn > 0.0)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }

            return 0.5 * (lo + hi);
        }
    }
}
