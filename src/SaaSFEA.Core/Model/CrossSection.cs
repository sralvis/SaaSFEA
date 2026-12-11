using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Identifies the geometric shape family of a structural cross-section.
/// </summary>
public enum CrossSectionShapeType
{
    /// <summary>User-specified general section properties.</summary>
    General = 0,

    /// <summary>Solid rectangular cross-section.</summary>
    Rectangular = 1,

    /// <summary>Hollow circular pipe cross-section.</summary>
    Pipe = 2,

    /// <summary>Hollow rectangular/square tube (HSS) cross-section.</summary>
    Tube = 3,

    /// <summary>Doubly symmetric wide-flange or I-shaped cross-section.</summary>
    IShape = 4,

    /// <summary>Singly symmetric C-channel cross-section.</summary>
    Channel = 5,

    /// <summary>Single-angle (L-shaped) cross-section.</summary>
    Angle = 6,

    /// <summary>Structural Tee (T-shaped) cross-section.</summary>
    Tee = 7,
}

/// <summary>
/// Represents an immutable 1D frame/truss cross-section with canonical SI mechanical properties.
/// Local axis conventions: local X is along the member, local Y is horizontal/minor, local Z is vertical/major bending.
/// </summary>
public sealed record CrossSection
{
    /// <summary>Gets the unique identifier of the cross-section.</summary>
    public string Id { get; }

    /// <summary>Gets the display name or designation (e.g., <c>W14X90</c>).</summary>
    public string Name { get; }

    /// <summary>Gets the parametric shape family.</summary>
    public CrossSectionShapeType ShapeType { get; }

    /// <summary>Gets the cross-sectional area (<c>A</c>).</summary>
    public Area Area { get; }

    /// <summary>Gets the second moment of area about the local Y axis (<c>Iy</c>).</summary>
    public Inertia InertiaY { get; }

    /// <summary>Gets the second moment of area about the local Z axis (<c>Iz</c>).</summary>
    public Inertia InertiaZ { get; }

    /// <summary>Gets the Saint-Venant torsional constant (<c>J</c>).</summary>
    public Inertia TorsionalConstant { get; }

    /// <summary>Gets the effective shear area along local Y (<c>Avy</c>).</summary>
    public Area ShearAreaY { get; }

    /// <summary>Gets the effective shear area along local Z (<c>Avz</c>).</summary>
    public Area ShearAreaZ { get; }

    /// <summary>Gets the elastic section modulus about local Y (<c>Sy</c>).</summary>
    public SectionModulus SectionModulusY { get; }

    /// <summary>Gets the elastic section modulus about local Z (<c>Sz</c>).</summary>
    public SectionModulus SectionModulusZ { get; }

    /// <summary>Gets the plastic section modulus about local Y (<c>Zy</c>).</summary>
    public SectionModulus PlasticModulusY { get; }

    /// <summary>Gets the plastic section modulus about local Z (<c>Zz</c>).</summary>
    public SectionModulus PlasticModulusZ { get; }

    /// <summary>Gets the warping constant (<c>Cw</c>) in <c>m^6</c>.</summary>
    public double WarpingConstantM6 { get; }

    /// <summary>Gets optional parametric dimensions metadata (in meters) for extruded rendering and design checks.</summary>
    public CrossSectionDimensions? Dimensions { get; init; }

    /// <summary>
    /// Initializes a general <see cref="CrossSection"/> with validated mechanical properties.
    /// </summary>
    public CrossSection(
        string id,
        string name,
        CrossSectionShapeType shapeType,
        Area area,
        Inertia inertiaY,
        Inertia inertiaZ,
        Inertia torsionalConstant,
        Area? shearAreaY = null,
        Area? shearAreaZ = null,
        SectionModulus? sectionModulusY = null,
        SectionModulus? sectionModulusZ = null,
        SectionModulus? plasticModulusY = null,
        SectionModulus? plasticModulusZ = null,
        double warpingConstantM6 = 0.0)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("CrossSection ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("CrossSection name cannot be null or whitespace.", nameof(name));
        }

        GeometryGuard.EnsurePositive(area);
        GeometryGuard.EnsurePositive(inertiaY);
        GeometryGuard.EnsurePositive(inertiaZ);
        GeometryGuard.EnsureNonNegative(torsionalConstant);
        GeometryGuard.EnsureNonNegative(warpingConstantM6);

        Area avy = shearAreaY ?? area;
        Area avz = shearAreaZ ?? area;
        SectionModulus sy = sectionModulusY ?? SectionModulus.Zero;
        SectionModulus sz = sectionModulusZ ?? SectionModulus.Zero;
        SectionModulus zy = plasticModulusY ?? sy;
        SectionModulus zz = plasticModulusZ ?? sz;

        GeometryGuard.EnsureNonNegative(avy, nameof(shearAreaY));
        GeometryGuard.EnsureNonNegative(avz, nameof(shearAreaZ));
        GeometryGuard.EnsureNonNegative(sy, nameof(sectionModulusY));
        GeometryGuard.EnsureNonNegative(sz, nameof(sectionModulusZ));
        GeometryGuard.EnsureNonNegative(zy, nameof(plasticModulusY));
        GeometryGuard.EnsureNonNegative(zz, nameof(plasticModulusZ));

        Id = id;
        Name = name;
        ShapeType = shapeType;
        Area = area;
        InertiaY = inertiaY;
        InertiaZ = inertiaZ;
        TorsionalConstant = torsionalConstant;
        ShearAreaY = avy;
        ShearAreaZ = avz;
        SectionModulusY = sy;
        SectionModulusZ = sz;
        PlasticModulusY = zy;
        PlasticModulusZ = zz;
        WarpingConstantM6 = warpingConstantM6;
    }

    /// <summary>
    /// Creates a solid rectangular cross-section.
    /// </summary>
    /// <param name="id">Unique section identifier.</param>
    /// <param name="name">Section display name.</param>
    /// <param name="width">Width (<c>b</c>, parallel to local Y).</param>
    /// <param name="depth">Depth (<c>h</c>, parallel to local Z).</param>
    public static CrossSection CreateRectangular(string id, string name, Length width, Length depth)
    {
        double b = GeometryGuard.EnsurePositive(width).Meters;
        double h = GeometryGuard.EnsurePositive(depth).Meters;

        double area = b * h;
        double iz = b * h * h * h / 12.0;
        double iy = h * b * b * b / 12.0;
        double sz = b * h * h / 6.0;
        double sy = h * b * b / 6.0;
        double zz = b * h * h / 4.0;
        double zy = h * b * b / 4.0;

        double a = Math.Max(b, h);
        double c = Math.Min(b, h);
        double ratio = c / a;
        double j = a * c * c * c * ((1.0 / 3.0) - (0.21 * ratio * (1.0 - (Math.Pow(ratio, 4) / 12.0))));

        double shearFactor = 5.0 / 6.0;
        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Rectangular,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(shearFactor * area),
            Area.FromSquareMeters(shearFactor * area),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz),
            SectionModulus.FromCubicMeters(zy),
            SectionModulus.FromCubicMeters(zz))
        {
            Dimensions = new CrossSectionDimensions(Width: width, Depth: depth),
        };
    }

    /// <summary>
    /// Creates a hollow circular pipe cross-section.
    /// </summary>
    /// <param name="id">Unique section identifier.</param>
    /// <param name="name">Section display name.</param>
    /// <param name="outerDiameter">Outer diameter (<c>D</c>).</param>
    /// <param name="wallThickness">Wall thickness (<c>t</c>, with <c>2t &lt; D</c>).</param>
    public static CrossSection CreatePipe(string id, string name, Length outerDiameter, Length wallThickness)
    {
        double d = GeometryGuard.EnsurePositive(outerDiameter).Meters;
        double t = GeometryGuard.EnsurePositive(wallThickness).Meters;
        if (2.0 * t >= d)
        {
            throw new ArgumentException("Twice the wall thickness must be strictly less than outer diameter.", nameof(wallThickness));
        }

        double ro = d * 0.5;
        double ri = ro - t;
        double area = Math.PI * ((ro * ro) - (ri * ri));
        double i = Math.PI * 0.25 * (Math.Pow(ro, 4) - Math.Pow(ri, 4));
        double j = 2.0 * i;
        double s = i / ro;
        double z = (4.0 / 3.0) * (Math.Pow(ro, 3) - Math.Pow(ri, 3));
        double av = 0.5 * area;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Pipe,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(i),
            Inertia.FromMetersToFourth(i),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(av),
            Area.FromSquareMeters(av),
            SectionModulus.FromCubicMeters(s),
            SectionModulus.FromCubicMeters(s),
            SectionModulus.FromCubicMeters(z),
            SectionModulus.FromCubicMeters(z))
        {
            Dimensions = new CrossSectionDimensions(Width: outerDiameter, Depth: outerDiameter, WallThickness: wallThickness),
        };
    }

    /// <summary>
    /// Creates a hollow rectangular tube (HSS) cross-section.
    /// </summary>
    /// <param name="id">Unique section identifier.</param>
    /// <param name="name">Section display name.</param>
    /// <param name="width">Outer width (<c>B</c>).</param>
    /// <param name="depth">Outer depth (<c>H</c>).</param>
    /// <param name="wallThickness">Wall thickness (<c>t</c>, with <c>2t &lt; min(B, H)</c>).</param>
    public static CrossSection CreateTube(string id, string name, Length width, Length depth, Length wallThickness)
    {
        double b = GeometryGuard.EnsurePositive(width).Meters;
        double h = GeometryGuard.EnsurePositive(depth).Meters;
        double t = GeometryGuard.EnsurePositive(wallThickness).Meters;

        if (2.0 * t >= b || 2.0 * t >= h)
        {
            throw new ArgumentException("Twice the wall thickness must be strictly less than both width and depth.", nameof(wallThickness));
        }

        double bi = b - (2.0 * t);
        double hi = h - (2.0 * t);

        double area = (b * h) - (bi * hi);
        double iz = ((b * Math.Pow(h, 3)) - (bi * Math.Pow(hi, 3))) / 12.0;
        double iy = ((h * Math.Pow(b, 3)) - (hi * Math.Pow(bi, 3))) / 12.0;
        double sz = 2.0 * iz / h;
        double sy = 2.0 * iy / b;
        double zz = ((b * h * h) - (bi * hi * hi)) * 0.25;
        double zy = ((h * b * b) - (hi * bi * bi)) * 0.25;

        double bm = b - t;
        double hm = h - t;
        double j = 2.0 * t * bm * bm * hm * hm / (bm + hm);
        double avz = 2.0 * h * t;
        double avy = 2.0 * b * t;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Tube,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(avy),
            Area.FromSquareMeters(avz),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz),
            SectionModulus.FromCubicMeters(zy),
            SectionModulus.FromCubicMeters(zz))
        {
            Dimensions = new CrossSectionDimensions(Width: width, Depth: depth, WallThickness: wallThickness),
        };
    }

    /// <summary>
    /// Creates a doubly symmetric wide-flange / I-shaped cross-section.
    /// </summary>
    public static CrossSection CreateIShape(
        string id,
        string name,
        Length depth,
        Length flangeWidth,
        Length flangeThickness,
        Length webThickness)
    {
        double d = GeometryGuard.EnsurePositive(depth).Meters;
        double bf = GeometryGuard.EnsurePositive(flangeWidth).Meters;
        double tf = GeometryGuard.EnsurePositive(flangeThickness).Meters;
        double tw = GeometryGuard.EnsurePositive(webThickness).Meters;

        if (2.0 * tf >= d)
        {
            throw new ArgumentException("Twice the flange thickness must be strictly less than total depth.", nameof(flangeThickness));
        }

        if (tw >= bf)
        {
            throw new ArgumentException("Web thickness must be strictly less than flange width.", nameof(webThickness));
        }

        double hw = d - (2.0 * tf);
        double area = (2.0 * bf * tf) + (hw * tw);
        double iz = ((bf * Math.Pow(d, 3)) - ((bf - tw) * Math.Pow(hw, 3))) / 12.0;
        double iy = ((2.0 * tf * Math.Pow(bf, 3)) + (hw * Math.Pow(tw, 3))) / 12.0;
        double sz = 2.0 * iz / d;
        double sy = 2.0 * iy / bf;
        double zz = (bf * tf * (d - tf)) + (0.25 * tw * hw * hw);
        double zy = (0.5 * tf * bf * bf) + (0.25 * hw * tw * tw);
        double j = ((2.0 * bf * Math.Pow(tf, 3)) + ((d - tf) * Math.Pow(tw, 3))) / 3.0;
        double cw = iy * Math.Pow(d - tf, 2) * 0.25;
        double avz = d * tw;
        double avy = (5.0 / 3.0) * bf * tf;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.IShape,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(avy),
            Area.FromSquareMeters(avz),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz),
            SectionModulus.FromCubicMeters(zy),
            SectionModulus.FromCubicMeters(zz),
            warpingConstantM6: cw)
        {
            Dimensions = new CrossSectionDimensions(
                Width: flangeWidth,
                Depth: depth,
                FlangeThickness: flangeThickness,
                WebThickness: webThickness),
        };
    }

    /// <summary>
    /// Creates a C-channel cross-section with exact centroidal bending properties.
    /// </summary>
    public static CrossSection CreateChannel(
        string id,
        string name,
        Length depth,
        Length flangeWidth,
        Length flangeThickness,
        Length webThickness)
    {
        double d = GeometryGuard.EnsurePositive(depth).Meters;
        double bf = GeometryGuard.EnsurePositive(flangeWidth).Meters;
        double tf = GeometryGuard.EnsurePositive(flangeThickness).Meters;
        double tw = GeometryGuard.EnsurePositive(webThickness).Meters;

        if (2.0 * tf >= d)
        {
            throw new ArgumentException("Twice the flange thickness must be strictly less than total depth.", nameof(flangeThickness));
        }

        if (tw >= bf)
        {
            throw new ArgumentException("Web thickness must be strictly less than flange width.", nameof(webThickness));
        }

        double hw = d - (2.0 * tf);
        double aFlange = (bf - tw) * tf;
        double aWeb = d * tw;
        double area = (2.0 * aFlange) + aWeb;

        // Centroid x_bar measured from outer face of web
        double xWeb = tw * 0.5;
        double xFlange = tw + ((bf - tw) * 0.5);
        double xBar = ((aWeb * xWeb) + (2.0 * aFlange * xFlange)) / area;

        double iz = ((bf * Math.Pow(d, 3)) - ((bf - tw) * Math.Pow(hw, 3))) / 12.0;
        double iyWeb = (d * Math.Pow(tw, 3) / 12.0) + (aWeb * Math.Pow(xBar - xWeb, 2));
        double iyFlange = (tf * Math.Pow(bf - tw, 3) / 12.0) + (aFlange * Math.Pow(xFlange - xBar, 2));
        double iy = iyWeb + (2.0 * iyFlange);

        double sz = 2.0 * iz / d;
        double sy = iy / Math.Max(xBar, bf - xBar);
        double zz = (bf * tf * (d - tf)) + (0.25 * tw * hw * hw);
        double j = ((2.0 * bf * Math.Pow(tf, 3)) + ((d - tf) * Math.Pow(tw, 3))) / 3.0;
        double avz = d * tw;
        double avy = (5.0 / 3.0) * bf * tf;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Channel,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(avy),
            Area.FromSquareMeters(avz),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(zz))
        {
            Dimensions = new CrossSectionDimensions(
                Width: flangeWidth,
                Depth: depth,
                FlangeThickness: flangeThickness,
                WebThickness: webThickness),
        };
    }

    /// <summary>
    /// Creates a single-angle (L-shaped) cross-section with exact centroidal properties about geometric axes.
    /// </summary>
    public static CrossSection CreateAngle(
        string id,
        string name,
        Length verticalLeg,
        Length horizontalLeg,
        Length thickness)
    {
        double d = GeometryGuard.EnsurePositive(verticalLeg).Meters;
        double b = GeometryGuard.EnsurePositive(horizontalLeg).Meters;
        double t = GeometryGuard.EnsurePositive(thickness).Meters;

        if (t >= d || t >= b)
        {
            throw new ArgumentException("Angle thickness must be strictly less than both leg lengths.", nameof(thickness));
        }

        double a1 = d * t;
        double a2 = (b - t) * t;
        double area = a1 + a2;

        double xBar = ((a1 * (t * 0.5)) + (a2 * (t + ((b - t) * 0.5)))) / area;
        double yBar = ((a1 * (d * 0.5)) + (a2 * (t * 0.5))) / area;

        double iz = (t * Math.Pow(d, 3) / 12.0) + (a1 * Math.Pow((d * 0.5) - yBar, 2))
                  + ((b - t) * Math.Pow(t, 3) / 12.0) + (a2 * Math.Pow(yBar - (t * 0.5), 2));

        double iy = (d * Math.Pow(t, 3) / 12.0) + (a1 * Math.Pow(xBar - (t * 0.5), 2))
                  + (t * Math.Pow(b - t, 3) / 12.0) + (a2 * Math.Pow(t + ((b - t) * 0.5) - xBar, 2));

        double sz = iz / Math.Max(yBar, d - yBar);
        double sy = iy / Math.Max(xBar, b - xBar);
        double j = (d + b - t) * Math.Pow(t, 3) / 3.0;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Angle,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters(b * t),
            Area.FromSquareMeters(d * t),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz))
        {
            Dimensions = new CrossSectionDimensions(Width: horizontalLeg, Depth: verticalLeg, WallThickness: thickness),
        };
    }

    /// <summary>
    /// Creates a structural Tee (T-shaped) cross-section with exact centroidal properties.
    /// </summary>
    public static CrossSection CreateTee(
        string id,
        string name,
        Length depth,
        Length flangeWidth,
        Length flangeThickness,
        Length webThickness)
    {
        double d = GeometryGuard.EnsurePositive(depth).Meters;
        double bf = GeometryGuard.EnsurePositive(flangeWidth).Meters;
        double tf = GeometryGuard.EnsurePositive(flangeThickness).Meters;
        double tw = GeometryGuard.EnsurePositive(webThickness).Meters;

        if (tf >= d)
        {
            throw new ArgumentException("Flange thickness must be strictly less than total depth.", nameof(flangeThickness));
        }

        if (tw >= bf)
        {
            throw new ArgumentException("Stem/web thickness must be strictly less than flange width.", nameof(webThickness));
        }

        double hStem = d - tf;
        double aFlange = bf * tf;
        double aStem = hStem * tw;
        double area = aFlange + aStem;

        // Centroid y_bar measured from top of flange
        double yFlange = tf * 0.5;
        double yStem = tf + (hStem * 0.5);
        double yBar = ((aFlange * yFlange) + (aStem * yStem)) / area;

        double iz = (bf * Math.Pow(tf, 3) / 12.0) + (aFlange * Math.Pow(yBar - yFlange, 2))
                  + (tw * Math.Pow(hStem, 3) / 12.0) + (aStem * Math.Pow(yStem - yBar, 2));
        double iy = ((tf * Math.Pow(bf, 3)) + (hStem * Math.Pow(tw, 3))) / 12.0;

        double sz = iz / Math.Max(yBar, d - yBar);
        double sy = 2.0 * iy / bf;
        double j = ((bf * Math.Pow(tf, 3)) + ((d - (0.5 * tf)) * Math.Pow(tw, 3))) / 3.0;

        return new CrossSection(
            id,
            name,
            CrossSectionShapeType.Tee,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j),
            Area.FromSquareMeters((5.0 / 6.0) * bf * tf),
            Area.FromSquareMeters(d * tw),
            SectionModulus.FromCubicMeters(sy),
            SectionModulus.FromCubicMeters(sz))
        {
            Dimensions = new CrossSectionDimensions(
                Width: flangeWidth,
                Depth: depth,
                FlangeThickness: flangeThickness,
                WebThickness: webThickness),
        };
    }
}

/// <summary>
/// Stores optional parametric dimensions for a <see cref="CrossSection"/>.
/// </summary>
public sealed record CrossSectionDimensions(
    Length? Width = null,
    Length? Depth = null,
    Length? WallThickness = null,
    Length? FlangeThickness = null,
    Length? WebThickness = null);
