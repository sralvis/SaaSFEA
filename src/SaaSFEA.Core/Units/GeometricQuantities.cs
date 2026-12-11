namespace SaaSFEA.Core.Units;

/// <summary>
/// Represents a physical length stored internally in canonical SI meters (<c>m</c>).
/// </summary>
public readonly record struct Length : IComparable<Length>
{
    /// <summary>
    /// Initializes a new <see cref="Length"/> from a canonical SI value in meters.
    /// </summary>
    /// <param name="meters">The length in meters (<c>m</c>).</param>
    public Length(double meters) => Meters = meters;

    /// <summary>Gets the canonical SI value in meters (<c>m</c>).</summary>
    public double Meters { get; }

    /// <summary>Gets a zero-length value.</summary>
    public static Length Zero => new(0.0);

    /// <summary>Creates a <see cref="Length"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Length From(double value, LengthUnit unit) => new(value * UnitFactors.ToMetersFactor(unit));

    /// <summary>Creates a <see cref="Length"/> from meters (<c>m</c>).</summary>
    public static Length FromMeters(double meters) => new(meters);

    /// <summary>Creates a <see cref="Length"/> from millimeters (<c>mm</c>).</summary>
    public static Length FromMillimeters(double millimeters) => From(millimeters, LengthUnit.Millimeter);

    /// <summary>Creates a <see cref="Length"/> from centimeters (<c>cm</c>).</summary>
    public static Length FromCentimeters(double centimeters) => From(centimeters, LengthUnit.Centimeter);

    /// <summary>Creates a <see cref="Length"/> from international feet (<c>ft</c>).</summary>
    public static Length FromFeet(double feet) => From(feet, LengthUnit.Foot);

    /// <summary>Creates a <see cref="Length"/> from international inches (<c>in</c>).</summary>
    public static Length FromInches(double inches) => From(inches, LengthUnit.Inch);

    /// <summary>Converts this length to the specified <paramref name="unit"/>.</summary>
    public double To(LengthUnit unit) => Meters / UnitFactors.ToMetersFactor(unit);

    /// <summary>Converts this length to millimeters (<c>mm</c>).</summary>
    public double ToMillimeters() => To(LengthUnit.Millimeter);

    /// <summary>Converts this length to centimeters (<c>cm</c>).</summary>
    public double ToCentimeters() => To(LengthUnit.Centimeter);

    /// <summary>Converts this length to international feet (<c>ft</c>).</summary>
    public double ToFeet() => To(LengthUnit.Foot);

    /// <summary>Converts this length to international inches (<c>in</c>).</summary>
    public double ToInches() => To(LengthUnit.Inch);

    /// <inheritdoc />
    public int CompareTo(Length other) => Meters.CompareTo(other.Meters);

    /// <summary>Adds two lengths.</summary>
    public static Length operator +(Length a, Length b) => new(a.Meters + b.Meters);

    /// <summary>Subtracts two lengths.</summary>
    public static Length operator -(Length a, Length b) => new(a.Meters - b.Meters);

    /// <summary>Negates a length.</summary>
    public static Length operator -(Length a) => new(-a.Meters);

    /// <summary>Scales a length by a scalar factor.</summary>
    public static Length operator *(Length a, double scalar) => new(a.Meters * scalar);

    /// <summary>Scales a length by a scalar factor.</summary>
    public static Length operator *(double scalar, Length a) => new(scalar * a.Meters);

    /// <summary>Multiplies two lengths to produce an <see cref="Area"/>.</summary>
    public static Area operator *(Length a, Length b) => new(a.Meters * b.Meters);

    /// <summary>Divides a length by a scalar factor.</summary>
    public static Length operator /(Length a, double scalar) => new(a.Meters / scalar);

    /// <summary>Computes the dimensionless ratio of two lengths.</summary>
    public static double operator /(Length a, Length b) => a.Meters / b.Meters;

    /// <summary>Determines whether the first length is less than the second.</summary>
    public static bool operator <(Length a, Length b) => a.Meters < b.Meters;

    /// <summary>Determines whether the first length is greater than the second.</summary>
    public static bool operator >(Length a, Length b) => a.Meters > b.Meters;

    /// <summary>Determines whether the first length is less than or equal to the second.</summary>
    public static bool operator <=(Length a, Length b) => a.Meters <= b.Meters;

    /// <summary>Determines whether the first length is greater than or equal to the second.</summary>
    public static bool operator >=(Length a, Length b) => a.Meters >= b.Meters;

    /// <inheritdoc />
    public override string ToString() => $"{Meters:G6} m";
}

/// <summary>
/// Represents a cross-sectional or surface area stored internally in canonical SI square meters (<c>m²</c>).
/// </summary>
public readonly record struct Area : IComparable<Area>
{
    /// <summary>
    /// Initializes a new <see cref="Area"/> from a canonical SI value in square meters.
    /// </summary>
    /// <param name="squareMeters">The area in square meters (<c>m²</c>).</param>
    public Area(double squareMeters) => SquareMeters = squareMeters;

    /// <summary>Gets the canonical SI value in square meters (<c>m²</c>).</summary>
    public double SquareMeters { get; }

    /// <summary>Gets a zero-area value.</summary>
    public static Area Zero => new(0.0);

    /// <summary>Creates an <see cref="Area"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Area From(double value, AreaUnit unit) => new(value * UnitFactors.ToSquareMetersFactor(unit));

    /// <summary>Creates an <see cref="Area"/> from square meters (<c>m²</c>).</summary>
    public static Area FromSquareMeters(double squareMeters) => new(squareMeters);

    /// <summary>Creates an <see cref="Area"/> from square millimeters (<c>mm²</c>).</summary>
    public static Area FromSquareMillimeters(double squareMillimeters) => From(squareMillimeters, AreaUnit.SquareMillimeter);

    /// <summary>Creates an <see cref="Area"/> from square centimeters (<c>cm²</c>).</summary>
    public static Area FromSquareCentimeters(double squareCentimeters) => From(squareCentimeters, AreaUnit.SquareCentimeter);

    /// <summary>Creates an <see cref="Area"/> from square feet (<c>ft²</c>).</summary>
    public static Area FromSquareFeet(double squareFeet) => From(squareFeet, AreaUnit.SquareFoot);

    /// <summary>Creates an <see cref="Area"/> from square inches (<c>in²</c>).</summary>
    public static Area FromSquareInches(double squareInches) => From(squareInches, AreaUnit.SquareInch);

    /// <summary>Converts this area to the specified <paramref name="unit"/>.</summary>
    public double To(AreaUnit unit) => SquareMeters / UnitFactors.ToSquareMetersFactor(unit);

    /// <summary>Converts this area to square millimeters (<c>mm²</c>).</summary>
    public double ToSquareMillimeters() => To(AreaUnit.SquareMillimeter);

    /// <summary>Converts this area to square inches (<c>in²</c>).</summary>
    public double ToSquareInches() => To(AreaUnit.SquareInch);

    /// <summary>Converts this area to square feet (<c>ft²</c>).</summary>
    public double ToSquareFeet() => To(AreaUnit.SquareFoot);

    /// <inheritdoc />
    public int CompareTo(Area other) => SquareMeters.CompareTo(other.SquareMeters);

    /// <summary>Adds two areas.</summary>
    public static Area operator +(Area a, Area b) => new(a.SquareMeters + b.SquareMeters);

    /// <summary>Subtracts two areas.</summary>
    public static Area operator -(Area a, Area b) => new(a.SquareMeters - b.SquareMeters);

    /// <summary>Scales an area by a scalar factor.</summary>
    public static Area operator *(Area a, double scalar) => new(a.SquareMeters * scalar);

    /// <summary>Scales an area by a scalar factor.</summary>
    public static Area operator *(double scalar, Area a) => new(scalar * a.SquareMeters);

    /// <summary>Divides an area by a scalar factor.</summary>
    public static Area operator /(Area a, double scalar) => new(a.SquareMeters / scalar);

    /// <summary>Computes the dimensionless ratio of two areas.</summary>
    public static double operator /(Area a, Area b) => a.SquareMeters / b.SquareMeters;

    /// <summary>Determines whether the first area is less than the second.</summary>
    public static bool operator <(Area a, Area b) => a.SquareMeters < b.SquareMeters;

    /// <summary>Determines whether the first area is greater than the second.</summary>
    public static bool operator >(Area a, Area b) => a.SquareMeters > b.SquareMeters;

    /// <summary>Determines whether the first area is less than or equal to the second.</summary>
    public static bool operator <=(Area a, Area b) => a.SquareMeters <= b.SquareMeters;

    /// <summary>Determines whether the first area is greater than or equal to the second.</summary>
    public static bool operator >=(Area a, Area b) => a.SquareMeters >= b.SquareMeters;

    /// <inheritdoc />
    public override string ToString() => $"{SquareMeters:G6} m²";
}

/// <summary>
/// Represents a second moment of area (moment of inertia) stored internally in canonical SI meters to the fourth power (<c>m⁴</c>).
/// </summary>
public readonly record struct Inertia : IComparable<Inertia>
{
    /// <summary>
    /// Initializes a new <see cref="Inertia"/> from a canonical SI value in <c>m⁴</c>.
    /// </summary>
    /// <param name="metersToFourth">The second moment of area in <c>m⁴</c>.</param>
    public Inertia(double metersToFourth) => MetersToFourth = metersToFourth;

    /// <summary>Gets the canonical SI value in <c>m⁴</c>.</summary>
    public double MetersToFourth { get; }

    /// <summary>Gets a zero-inertia value.</summary>
    public static Inertia Zero => new(0.0);

    /// <summary>Creates an <see cref="Inertia"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Inertia From(double value, InertiaUnit unit) => new(value * UnitFactors.ToMetersToFourthFactor(unit));

    /// <summary>Creates an <see cref="Inertia"/> from <c>m⁴</c>.</summary>
    public static Inertia FromMetersToFourth(double metersToFourth) => new(metersToFourth);

    /// <summary>Creates an <see cref="Inertia"/> from <c>mm⁴</c>.</summary>
    public static Inertia FromMillimetersToFourth(double millimetersToFourth) => From(millimetersToFourth, InertiaUnit.MillimeterToFourth);

    /// <summary>Creates an <see cref="Inertia"/> from <c>cm⁴</c>.</summary>
    public static Inertia FromCentimetersToFourth(double centimetersToFourth) => From(centimetersToFourth, InertiaUnit.CentimeterToFourth);

    /// <summary>Creates an <see cref="Inertia"/> from <c>in⁴</c>.</summary>
    public static Inertia FromInchesToFourth(double inchesToFourth) => From(inchesToFourth, InertiaUnit.InchToFourth);

    /// <summary>Creates an <see cref="Inertia"/> from <c>ft⁴</c>.</summary>
    public static Inertia FromFeetToFourth(double feetToFourth) => From(feetToFourth, InertiaUnit.FootToFourth);

    /// <summary>Converts this inertia to the specified <paramref name="unit"/>.</summary>
    public double To(InertiaUnit unit) => MetersToFourth / UnitFactors.ToMetersToFourthFactor(unit);

    /// <summary>Converts this inertia to <c>mm⁴</c>.</summary>
    public double ToMillimetersToFourth() => To(InertiaUnit.MillimeterToFourth);

    /// <summary>Converts this inertia to <c>in⁴</c>.</summary>
    public double ToInchesToFourth() => To(InertiaUnit.InchToFourth);

    /// <inheritdoc />
    public int CompareTo(Inertia other) => MetersToFourth.CompareTo(other.MetersToFourth);

    /// <summary>Adds two moments of inertia.</summary>
    public static Inertia operator +(Inertia a, Inertia b) => new(a.MetersToFourth + b.MetersToFourth);

    /// <summary>Subtracts two moments of inertia.</summary>
    public static Inertia operator -(Inertia a, Inertia b) => new(a.MetersToFourth - b.MetersToFourth);

    /// <summary>Scales a moment of inertia by a scalar factor.</summary>
    public static Inertia operator *(Inertia a, double scalar) => new(a.MetersToFourth * scalar);

    /// <summary>Scales a moment of inertia by a scalar factor.</summary>
    public static Inertia operator *(double scalar, Inertia a) => new(scalar * a.MetersToFourth);

    /// <summary>Divides a moment of inertia by a scalar factor.</summary>
    public static Inertia operator /(Inertia a, double scalar) => new(a.MetersToFourth / scalar);

    /// <summary>Computes the dimensionless ratio of two moments of inertia.</summary>
    public static double operator /(Inertia a, Inertia b) => a.MetersToFourth / b.MetersToFourth;

    /// <summary>Determines whether the first inertia is less than the second.</summary>
    public static bool operator <(Inertia a, Inertia b) => a.MetersToFourth < b.MetersToFourth;

    /// <summary>Determines whether the first inertia is greater than the second.</summary>
    public static bool operator >(Inertia a, Inertia b) => a.MetersToFourth > b.MetersToFourth;

    /// <summary>Determines whether the first inertia is less than or equal to the second.</summary>
    public static bool operator <=(Inertia a, Inertia b) => a.MetersToFourth <= b.MetersToFourth;

    /// <summary>Determines whether the first inertia is greater than or equal to the second.</summary>
    public static bool operator >=(Inertia a, Inertia b) => a.MetersToFourth >= b.MetersToFourth;

    /// <inheritdoc />
    public override string ToString() => $"{MetersToFourth:G6} m⁴";
}

/// <summary>
/// Represents an elastic or plastic section modulus stored internally in canonical SI cubic meters (<c>m³</c>).
/// </summary>
public readonly record struct SectionModulus : IComparable<SectionModulus>
{
    /// <summary>
    /// Initializes a new <see cref="SectionModulus"/> from a canonical SI value in <c>m³</c>.
    /// </summary>
    /// <param name="cubicMeters">The section modulus in <c>m³</c>.</param>
    public SectionModulus(double cubicMeters) => CubicMeters = cubicMeters;

    /// <summary>Gets the canonical SI value in <c>m³</c>.</summary>
    public double CubicMeters { get; }

    /// <summary>Gets a zero section modulus value.</summary>
    public static SectionModulus Zero => new(0.0);

    /// <summary>Creates a <see cref="SectionModulus"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static SectionModulus From(double value, SectionModulusUnit unit) => new(value * UnitFactors.ToCubicMetersFactor(unit));

    /// <summary>Creates a <see cref="SectionModulus"/> from <c>m³</c>.</summary>
    public static SectionModulus FromCubicMeters(double cubicMeters) => new(cubicMeters);

    /// <summary>Creates a <see cref="SectionModulus"/> from <c>mm³</c>.</summary>
    public static SectionModulus FromCubicMillimeters(double cubicMillimeters) => From(cubicMillimeters, SectionModulusUnit.CubicMillimeter);

    /// <summary>Creates a <see cref="SectionModulus"/> from <c>cm³</c>.</summary>
    public static SectionModulus FromCubicCentimeters(double cubicCentimeters) => From(cubicCentimeters, SectionModulusUnit.CubicCentimeter);

    /// <summary>Creates a <see cref="SectionModulus"/> from <c>in³</c>.</summary>
    public static SectionModulus FromCubicInches(double cubicInches) => From(cubicInches, SectionModulusUnit.CubicInch);

    /// <summary>Creates a <see cref="SectionModulus"/> from <c>ft³</c>.</summary>
    public static SectionModulus FromCubicFeet(double cubicFeet) => From(cubicFeet, SectionModulusUnit.CubicFoot);

    /// <summary>Converts this section modulus to the specified <paramref name="unit"/>.</summary>
    public double To(SectionModulusUnit unit) => CubicMeters / UnitFactors.ToCubicMetersFactor(unit);

    /// <summary>Converts this section modulus to <c>mm³</c>.</summary>
    public double ToCubicMillimeters() => To(SectionModulusUnit.CubicMillimeter);

    /// <summary>Converts this section modulus to <c>in³</c>.</summary>
    public double ToCubicInches() => To(SectionModulusUnit.CubicInch);

    /// <inheritdoc />
    public int CompareTo(SectionModulus other) => CubicMeters.CompareTo(other.CubicMeters);

    /// <summary>Adds two section moduli.</summary>
    public static SectionModulus operator +(SectionModulus a, SectionModulus b) => new(a.CubicMeters + b.CubicMeters);

    /// <summary>Subtracts two section moduli.</summary>
    public static SectionModulus operator -(SectionModulus a, SectionModulus b) => new(a.CubicMeters - b.CubicMeters);

    /// <summary>Scales a section modulus by a scalar factor.</summary>
    public static SectionModulus operator *(SectionModulus a, double scalar) => new(a.CubicMeters * scalar);

    /// <summary>Scales a section modulus by a scalar factor.</summary>
    public static SectionModulus operator *(double scalar, SectionModulus a) => new(scalar * a.CubicMeters);

    /// <summary>Divides a section modulus by a scalar factor.</summary>
    public static SectionModulus operator /(SectionModulus a, double scalar) => new(a.CubicMeters / scalar);

    /// <summary>Computes the dimensionless ratio of two section moduli.</summary>
    public static double operator /(SectionModulus a, SectionModulus b) => a.CubicMeters / b.CubicMeters;

    /// <summary>Determines whether the first section modulus is less than the second.</summary>
    public static bool operator <(SectionModulus a, SectionModulus b) => a.CubicMeters < b.CubicMeters;

    /// <summary>Determines whether the first section modulus is greater than the second.</summary>
    public static bool operator >(SectionModulus a, SectionModulus b) => a.CubicMeters > b.CubicMeters;

    /// <summary>Determines whether the first section modulus is less than or equal to the second.</summary>
    public static bool operator <=(SectionModulus a, SectionModulus b) => a.CubicMeters <= b.CubicMeters;

    /// <summary>Determines whether the first section modulus is greater than or equal to the second.</summary>
    public static bool operator >=(SectionModulus a, SectionModulus b) => a.CubicMeters >= b.CubicMeters;

    /// <inheritdoc />
    public override string ToString() => $"{CubicMeters:G6} m³";
}

/// <summary>
/// Represents a planar angle stored internally in canonical SI radians (<c>rad</c>).
/// </summary>
public readonly record struct Angle : IComparable<Angle>
{
    /// <summary>
    /// Initializes a new <see cref="Angle"/> from a canonical SI value in radians.
    /// </summary>
    /// <param name="radians">The angle in radians (<c>rad</c>).</param>
    public Angle(double radians) => Radians = radians;

    /// <summary>Gets the canonical SI value in radians (<c>rad</c>).</summary>
    public double Radians { get; }

    /// <summary>Gets a zero-angle value.</summary>
    public static Angle Zero => new(0.0);

    /// <summary>Creates an <see cref="Angle"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Angle From(double value, AngleUnit unit) => new(value * UnitFactors.ToRadiansFactor(unit));

    /// <summary>Creates an <see cref="Angle"/> from radians (<c>rad</c>).</summary>
    public static Angle FromRadians(double radians) => new(radians);

    /// <summary>Creates an <see cref="Angle"/> from degrees (<c>°</c>).</summary>
    public static Angle FromDegrees(double degrees) => From(degrees, AngleUnit.Degree);

    /// <summary>Converts this angle to the specified <paramref name="unit"/>.</summary>
    public double To(AngleUnit unit) => Radians / UnitFactors.ToRadiansFactor(unit);

    /// <summary>Converts this angle to degrees (<c>°</c>).</summary>
    public double ToDegrees() => To(AngleUnit.Degree);

    /// <inheritdoc />
    public int CompareTo(Angle other) => Radians.CompareTo(other.Radians);

    /// <summary>Adds two angles.</summary>
    public static Angle operator +(Angle a, Angle b) => new(a.Radians + b.Radians);

    /// <summary>Subtracts two angles.</summary>
    public static Angle operator -(Angle a, Angle b) => new(a.Radians - b.Radians);

    /// <summary>Negates an angle.</summary>
    public static Angle operator -(Angle a) => new(-a.Radians);

    /// <summary>Scales an angle by a scalar factor.</summary>
    public static Angle operator *(Angle a, double scalar) => new(a.Radians * scalar);

    /// <summary>Scales an angle by a scalar factor.</summary>
    public static Angle operator *(double scalar, Angle a) => new(scalar * a.Radians);

    /// <summary>Divides an angle by a scalar factor.</summary>
    public static Angle operator /(Angle a, double scalar) => new(a.Radians / scalar);

    /// <summary>Computes the dimensionless ratio of two angles.</summary>
    public static double operator /(Angle a, Angle b) => a.Radians / b.Radians;

    /// <summary>Determines whether the first angle is less than the second.</summary>
    public static bool operator <(Angle a, Angle b) => a.Radians < b.Radians;

    /// <summary>Determines whether the first angle is greater than the second.</summary>
    public static bool operator >(Angle a, Angle b) => a.Radians > b.Radians;

    /// <summary>Determines whether the first angle is less than or equal to the second.</summary>
    public static bool operator <=(Angle a, Angle b) => a.Radians <= b.Radians;

    /// <summary>Determines whether the first angle is greater than or equal to the second.</summary>
    public static bool operator >=(Angle a, Angle b) => a.Radians >= b.Radians;

    /// <inheritdoc />
    public override string ToString() => $"{Radians:G6} rad";
}
