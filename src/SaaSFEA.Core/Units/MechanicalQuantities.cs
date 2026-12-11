namespace SaaSFEA.Core.Units;

/// <summary>
/// Represents a force stored internally in canonical SI newtons (<c>N</c>).
/// </summary>
public readonly record struct Force : IComparable<Force>
{
    /// <summary>
    /// Initializes a new <see cref="Force"/> from a canonical SI value in newtons.
    /// </summary>
    /// <param name="newtons">The force in newtons (<c>N</c>).</param>
    public Force(double newtons) => Newtons = newtons;

    /// <summary>Gets the canonical SI value in newtons (<c>N</c>).</summary>
    public double Newtons { get; }

    /// <summary>Gets a zero-force value.</summary>
    public static Force Zero => new(0.0);

    /// <summary>Creates a <see cref="Force"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Force From(double value, ForceUnit unit) => new(value * UnitFactors.ToNewtonsFactor(unit));

    /// <summary>Creates a <see cref="Force"/> from newtons (<c>N</c>).</summary>
    public static Force FromNewtons(double newtons) => new(newtons);

    /// <summary>Creates a <see cref="Force"/> from kilonewtons (<c>kN</c>).</summary>
    public static Force FromKilonewtons(double kilonewtons) => From(kilonewtons, ForceUnit.Kilonewton);

    /// <summary>Creates a <see cref="Force"/> from pound-force (<c>lb</c>).</summary>
    public static Force FromPounds(double pounds) => From(pounds, ForceUnit.PoundForce);

    /// <summary>Creates a <see cref="Force"/> from kilopound-force (<c>kip</c>).</summary>
    public static Force FromKips(double kips) => From(kips, ForceUnit.Kip);

    /// <summary>Converts this force to the specified <paramref name="unit"/>.</summary>
    public double To(ForceUnit unit) => Newtons / UnitFactors.ToNewtonsFactor(unit);

    /// <summary>Converts this force to kilonewtons (<c>kN</c>).</summary>
    public double ToKilonewtons() => To(ForceUnit.Kilonewton);

    /// <summary>Converts this force to pound-force (<c>lb</c>).</summary>
    public double ToPounds() => To(ForceUnit.PoundForce);

    /// <summary>Converts this force to kilopound-force (<c>kip</c>).</summary>
    public double ToKips() => To(ForceUnit.Kip);

    /// <inheritdoc />
    public int CompareTo(Force other) => Newtons.CompareTo(other.Newtons);

    /// <summary>Adds two forces.</summary>
    public static Force operator +(Force a, Force b) => new(a.Newtons + b.Newtons);

    /// <summary>Subtracts two forces.</summary>
    public static Force operator -(Force a, Force b) => new(a.Newtons - b.Newtons);

    /// <summary>Negates a force.</summary>
    public static Force operator -(Force a) => new(-a.Newtons);

    /// <summary>Scales a force by a scalar factor.</summary>
    public static Force operator *(Force a, double scalar) => new(a.Newtons * scalar);

    /// <summary>Scales a force by a scalar factor.</summary>
    public static Force operator *(double scalar, Force a) => new(scalar * a.Newtons);

    /// <summary>Multiplies a force by a moment arm length to produce a <see cref="Moment"/>.</summary>
    public static Moment operator *(Force force, Length arm) => new(force.Newtons * arm.Meters);

    /// <summary>Divides a force by a scalar factor.</summary>
    public static Force operator /(Force a, double scalar) => new(a.Newtons / scalar);

    /// <summary>Divides a force by an area to produce a <see cref="Stress"/>.</summary>
    public static Stress operator /(Force force, Area area) => new(force.Newtons / area.SquareMeters);

    /// <summary>Divides a force by a length to produce a <see cref="DistributedLoad"/>.</summary>
    public static DistributedLoad operator /(Force force, Length length) => new(force.Newtons / length.Meters);

    /// <summary>Computes the dimensionless ratio of two forces.</summary>
    public static double operator /(Force a, Force b) => a.Newtons / b.Newtons;

    /// <summary>Determines whether the first force is less than the second.</summary>
    public static bool operator <(Force a, Force b) => a.Newtons < b.Newtons;

    /// <summary>Determines whether the first force is greater than the second.</summary>
    public static bool operator >(Force a, Force b) => a.Newtons > b.Newtons;

    /// <summary>Determines whether the first force is less than or equal to the second.</summary>
    public static bool operator <=(Force a, Force b) => a.Newtons <= b.Newtons;

    /// <summary>Determines whether the first force is greater than or equal to the second.</summary>
    public static bool operator >=(Force a, Force b) => a.Newtons >= b.Newtons;

    /// <inheritdoc />
    public override string ToString() => $"{Newtons:G6} N";
}

/// <summary>
/// Represents a bending or torsional moment stored internally in canonical SI newton-meters (<c>N·m</c>).
/// </summary>
public readonly record struct Moment : IComparable<Moment>
{
    /// <summary>
    /// Initializes a new <see cref="Moment"/> from a canonical SI value in newton-meters.
    /// </summary>
    /// <param name="newtonMeters">The moment in newton-meters (<c>N·m</c>).</param>
    public Moment(double newtonMeters) => NewtonMeters = newtonMeters;

    /// <summary>Gets the canonical SI value in newton-meters (<c>N·m</c>).</summary>
    public double NewtonMeters { get; }

    /// <summary>Gets a zero-moment value.</summary>
    public static Moment Zero => new(0.0);

    /// <summary>Creates a <see cref="Moment"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Moment From(double value, MomentUnit unit) => new(value * UnitFactors.ToNewtonMetersFactor(unit));

    /// <summary>Creates a <see cref="Moment"/> from newton-meters (<c>N·m</c>).</summary>
    public static Moment FromNewtonMeters(double newtonMeters) => new(newtonMeters);

    /// <summary>Creates a <see cref="Moment"/> from newton-millimeters (<c>N·mm</c>).</summary>
    public static Moment FromNewtonMillimeters(double newtonMillimeters) => From(newtonMillimeters, MomentUnit.NewtonMillimeter);

    /// <summary>Creates a <see cref="Moment"/> from kilonewton-meters (<c>kN·m</c>).</summary>
    public static Moment FromKilonewtonMeters(double kilonewtonMeters) => From(kilonewtonMeters, MomentUnit.KilonewtonMeter);

    /// <summary>Creates a <see cref="Moment"/> from pound-feet (<c>lb·ft</c>).</summary>
    public static Moment FromPoundFeet(double poundFeet) => From(poundFeet, MomentUnit.PoundFoot);

    /// <summary>Creates a <see cref="Moment"/> from kip-feet (<c>kip·ft</c>).</summary>
    public static Moment FromKipFeet(double kipFeet) => From(kipFeet, MomentUnit.KipFoot);

    /// <summary>Creates a <see cref="Moment"/> from kip-inches (<c>kip·in</c>).</summary>
    public static Moment FromKipInches(double kipInches) => From(kipInches, MomentUnit.KipInch);

    /// <summary>Converts this moment to the specified <paramref name="unit"/>.</summary>
    public double To(MomentUnit unit) => NewtonMeters / UnitFactors.ToNewtonMetersFactor(unit);

    /// <summary>Converts this moment to kilonewton-meters (<c>kN·m</c>).</summary>
    public double ToKilonewtonMeters() => To(MomentUnit.KilonewtonMeter);

    /// <summary>Converts this moment to kip-feet (<c>kip·ft</c>).</summary>
    public double ToKipFeet() => To(MomentUnit.KipFoot);

    /// <summary>Converts this moment to kip-inches (<c>kip·in</c>).</summary>
    public double ToKipInches() => To(MomentUnit.KipInch);

    /// <summary>Converts this moment to pound-feet (<c>lb·ft</c>).</summary>
    public double ToPoundFeet() => To(MomentUnit.PoundFoot);

    /// <inheritdoc />
    public int CompareTo(Moment other) => NewtonMeters.CompareTo(other.NewtonMeters);

    /// <summary>Adds two moments.</summary>
    public static Moment operator +(Moment a, Moment b) => new(a.NewtonMeters + b.NewtonMeters);

    /// <summary>Subtracts two moments.</summary>
    public static Moment operator -(Moment a, Moment b) => new(a.NewtonMeters - b.NewtonMeters);

    /// <summary>Negates a moment.</summary>
    public static Moment operator -(Moment a) => new(-a.NewtonMeters);

    /// <summary>Scales a moment by a scalar factor.</summary>
    public static Moment operator *(Moment a, double scalar) => new(a.NewtonMeters * scalar);

    /// <summary>Scales a moment by a scalar factor.</summary>
    public static Moment operator *(double scalar, Moment a) => new(scalar * a.NewtonMeters);

    /// <summary>Divides a moment by a scalar factor.</summary>
    public static Moment operator /(Moment a, double scalar) => new(a.NewtonMeters / scalar);

    /// <summary>Divides a moment by a section modulus to produce a bending <see cref="Stress"/>.</summary>
    public static Stress operator /(Moment moment, SectionModulus modulus) => new(moment.NewtonMeters / modulus.CubicMeters);

    /// <summary>Computes the dimensionless ratio of two moments.</summary>
    public static double operator /(Moment a, Moment b) => a.NewtonMeters / b.NewtonMeters;

    /// <summary>Determines whether the first moment is less than the second.</summary>
    public static bool operator <(Moment a, Moment b) => a.NewtonMeters < b.NewtonMeters;

    /// <summary>Determines whether the first moment is greater than the second.</summary>
    public static bool operator >(Moment a, Moment b) => a.NewtonMeters > b.NewtonMeters;

    /// <summary>Determines whether the first moment is less than or equal to the second.</summary>
    public static bool operator <=(Moment a, Moment b) => a.NewtonMeters <= b.NewtonMeters;

    /// <summary>Determines whether the first moment is greater than or equal to the second.</summary>
    public static bool operator >=(Moment a, Moment b) => a.NewtonMeters >= b.NewtonMeters;

    /// <inheritdoc />
    public override string ToString() => $"{NewtonMeters:G6} N·m";
}

/// <summary>
/// Represents stress, pressure, or elastic modulus stored internally in canonical SI pascals (<c>Pa = N/m²</c>).
/// </summary>
public readonly record struct Stress : IComparable<Stress>
{
    /// <summary>
    /// Initializes a new <see cref="Stress"/> from a canonical SI value in pascals.
    /// </summary>
    /// <param name="pascals">The stress in pascals (<c>Pa</c>).</param>
    public Stress(double pascals) => Pascals = pascals;

    /// <summary>Gets the canonical SI value in pascals (<c>Pa</c>).</summary>
    public double Pascals { get; }

    /// <summary>Gets a zero-stress value.</summary>
    public static Stress Zero => new(0.0);

    /// <summary>Creates a <see cref="Stress"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Stress From(double value, StressUnit unit) => new(value * UnitFactors.ToPascalsFactor(unit));

    /// <summary>Creates a <see cref="Stress"/> from pascals (<c>Pa</c>).</summary>
    public static Stress FromPascals(double pascals) => new(pascals);

    /// <summary>Creates a <see cref="Stress"/> from kilopascals (<c>kPa</c>).</summary>
    public static Stress FromKilopascals(double kilopascals) => From(kilopascals, StressUnit.Kilopascal);

    /// <summary>Creates a <see cref="Stress"/> from megapascals (<c>MPa</c>).</summary>
    public static Stress FromMegapascals(double megapascals) => From(megapascals, StressUnit.Megapascal);

    /// <summary>Creates a <see cref="Stress"/> from gigapascals (<c>GPa</c>).</summary>
    public static Stress FromGigapascals(double gigapascals) => From(gigapascals, StressUnit.Gigapascal);

    /// <summary>Creates a <see cref="Stress"/> from pounds per square inch (<c>psi</c>).</summary>
    public static Stress FromPsi(double psi) => From(psi, StressUnit.PoundPerSquareInch);

    /// <summary>Creates a <see cref="Stress"/> from kips per square inch (<c>ksi</c>).</summary>
    public static Stress FromKsi(double ksi) => From(ksi, StressUnit.KipPerSquareInch);

    /// <summary>Creates a <see cref="Stress"/> from pounds per square foot (<c>psf</c>).</summary>
    public static Stress FromPsf(double psf) => From(psf, StressUnit.PoundPerSquareFoot);

    /// <summary>Creates a <see cref="Stress"/> from kips per square foot (<c>ksf</c>).</summary>
    public static Stress FromKsf(double ksf) => From(ksf, StressUnit.KipPerSquareFoot);

    /// <summary>Converts this stress to the specified <paramref name="unit"/>.</summary>
    public double To(StressUnit unit) => Pascals / UnitFactors.ToPascalsFactor(unit);

    /// <summary>Converts this stress to megapascals (<c>MPa</c>).</summary>
    public double ToMegapascals() => To(StressUnit.Megapascal);

    /// <summary>Converts this stress to kips per square inch (<c>ksi</c>).</summary>
    public double ToKsi() => To(StressUnit.KipPerSquareInch);

    /// <summary>Converts this stress to pounds per square inch (<c>psi</c>).</summary>
    public double ToPsi() => To(StressUnit.PoundPerSquareInch);

    /// <inheritdoc />
    public int CompareTo(Stress other) => Pascals.CompareTo(other.Pascals);

    /// <summary>Adds two stresses.</summary>
    public static Stress operator +(Stress a, Stress b) => new(a.Pascals + b.Pascals);

    /// <summary>Subtracts two stresses.</summary>
    public static Stress operator -(Stress a, Stress b) => new(a.Pascals - b.Pascals);

    /// <summary>Negates a stress.</summary>
    public static Stress operator -(Stress a) => new(-a.Pascals);

    /// <summary>Scales a stress by a scalar factor.</summary>
    public static Stress operator *(Stress a, double scalar) => new(a.Pascals * scalar);

    /// <summary>Scales a stress by a scalar factor.</summary>
    public static Stress operator *(double scalar, Stress a) => new(scalar * a.Pascals);

    /// <summary>Multiplies a stress by an area to produce a <see cref="Force"/>.</summary>
    public static Force operator *(Stress stress, Area area) => new(stress.Pascals * area.SquareMeters);

    /// <summary>Divides a stress by a scalar factor.</summary>
    public static Stress operator /(Stress a, double scalar) => new(a.Pascals / scalar);

    /// <summary>Computes the dimensionless ratio of two stresses.</summary>
    public static double operator /(Stress a, Stress b) => a.Pascals / b.Pascals;

    /// <summary>Determines whether the first stress is less than the second.</summary>
    public static bool operator <(Stress a, Stress b) => a.Pascals < b.Pascals;

    /// <summary>Determines whether the first stress is greater than the second.</summary>
    public static bool operator >(Stress a, Stress b) => a.Pascals > b.Pascals;

    /// <summary>Determines whether the first stress is less than or equal to the second.</summary>
    public static bool operator <=(Stress a, Stress b) => a.Pascals <= b.Pascals;

    /// <summary>Determines whether the first stress is greater than or equal to the second.</summary>
    public static bool operator >=(Stress a, Stress b) => a.Pascals >= b.Pascals;

    /// <inheritdoc />
    public override string ToString() => $"{Pascals:G6} Pa";
}

/// <summary>
/// Represents a distributed line load stored internally in canonical SI newtons per meter (<c>N/m</c>).
/// </summary>
public readonly record struct DistributedLoad : IComparable<DistributedLoad>
{
    /// <summary>
    /// Initializes a new <see cref="DistributedLoad"/> from a canonical SI value in newtons per meter.
    /// </summary>
    /// <param name="newtonsPerMeter">The distributed load in newtons per meter (<c>N/m</c>).</param>
    public DistributedLoad(double newtonsPerMeter) => NewtonsPerMeter = newtonsPerMeter;

    /// <summary>Gets the canonical SI value in newtons per meter (<c>N/m</c>).</summary>
    public double NewtonsPerMeter { get; }

    /// <summary>Gets a zero distributed load value.</summary>
    public static DistributedLoad Zero => new(0.0);

    /// <summary>Creates a <see cref="DistributedLoad"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static DistributedLoad From(double value, DistributedLoadUnit unit) =>
        new(value * UnitFactors.ToNewtonsPerMeterFactor(unit));

    /// <summary>Creates a <see cref="DistributedLoad"/> from newtons per meter (<c>N/m</c>).</summary>
    public static DistributedLoad FromNewtonsPerMeter(double newtonsPerMeter) => new(newtonsPerMeter);

    /// <summary>Creates a <see cref="DistributedLoad"/> from kilonewtons per meter (<c>kN/m</c>).</summary>
    public static DistributedLoad FromKilonewtonsPerMeter(double kilonewtonsPerMeter) =>
        From(kilonewtonsPerMeter, DistributedLoadUnit.KilonewtonPerMeter);

    /// <summary>Creates a <see cref="DistributedLoad"/> from kips per foot (<c>kip/ft</c>).</summary>
    public static DistributedLoad FromKipsPerFoot(double kipsPerFoot) =>
        From(kipsPerFoot, DistributedLoadUnit.KipPerFoot);

    /// <summary>Creates a <see cref="DistributedLoad"/> from pounds per foot (<c>lb/ft</c>).</summary>
    public static DistributedLoad FromPoundsPerFoot(double poundsPerFoot) =>
        From(poundsPerFoot, DistributedLoadUnit.PoundPerFoot);

    /// <summary>Converts this distributed load to the specified <paramref name="unit"/>.</summary>
    public double To(DistributedLoadUnit unit) => NewtonsPerMeter / UnitFactors.ToNewtonsPerMeterFactor(unit);

    /// <summary>Converts this distributed load to kilonewtons per meter (<c>kN/m</c>).</summary>
    public double ToKilonewtonsPerMeter() => To(DistributedLoadUnit.KilonewtonPerMeter);

    /// <summary>Converts this distributed load to kips per foot (<c>kip/ft</c>).</summary>
    public double ToKipsPerFoot() => To(DistributedLoadUnit.KipPerFoot);

    /// <summary>Converts this distributed load to pounds per foot (<c>lb/ft</c>).</summary>
    public double ToPoundsPerFoot() => To(DistributedLoadUnit.PoundPerFoot);

    /// <inheritdoc />
    public int CompareTo(DistributedLoad other) => NewtonsPerMeter.CompareTo(other.NewtonsPerMeter);

    /// <summary>Adds two distributed loads.</summary>
    public static DistributedLoad operator +(DistributedLoad a, DistributedLoad b) =>
        new(a.NewtonsPerMeter + b.NewtonsPerMeter);

    /// <summary>Subtracts two distributed loads.</summary>
    public static DistributedLoad operator -(DistributedLoad a, DistributedLoad b) =>
        new(a.NewtonsPerMeter - b.NewtonsPerMeter);

    /// <summary>Negates a distributed load.</summary>
    public static DistributedLoad operator -(DistributedLoad a) => new(-a.NewtonsPerMeter);

    /// <summary>Scales a distributed load by a scalar factor.</summary>
    public static DistributedLoad operator *(DistributedLoad a, double scalar) => new(a.NewtonsPerMeter * scalar);

    /// <summary>Scales a distributed load by a scalar factor.</summary>
    public static DistributedLoad operator *(double scalar, DistributedLoad a) => new(scalar * a.NewtonsPerMeter);

    /// <summary>Multiplies a distributed load by a length to produce a resultant <see cref="Force"/>.</summary>
    public static Force operator *(DistributedLoad load, Length length) => new(load.NewtonsPerMeter * length.Meters);

    /// <summary>Divides a distributed load by a scalar factor.</summary>
    public static DistributedLoad operator /(DistributedLoad a, double scalar) => new(a.NewtonsPerMeter / scalar);

    /// <summary>Computes the dimensionless ratio of two distributed loads.</summary>
    public static double operator /(DistributedLoad a, DistributedLoad b) => a.NewtonsPerMeter / b.NewtonsPerMeter;

    /// <summary>Determines whether the first distributed load is less than the second.</summary>
    public static bool operator <(DistributedLoad a, DistributedLoad b) => a.NewtonsPerMeter < b.NewtonsPerMeter;

    /// <summary>Determines whether the first distributed load is greater than the second.</summary>
    public static bool operator >(DistributedLoad a, DistributedLoad b) => a.NewtonsPerMeter > b.NewtonsPerMeter;

    /// <summary>Determines whether the first distributed load is less than or equal to the second.</summary>
    public static bool operator <=(DistributedLoad a, DistributedLoad b) => a.NewtonsPerMeter <= b.NewtonsPerMeter;

    /// <summary>Determines whether the first distributed load is greater than or equal to the second.</summary>
    public static bool operator >=(DistributedLoad a, DistributedLoad b) => a.NewtonsPerMeter >= b.NewtonsPerMeter;

    /// <inheritdoc />
    public override string ToString() => $"{NewtonsPerMeter:G6} N/m";
}

/// <summary>
/// Represents mass stored internally in canonical SI kilograms (<c>kg</c>).
/// </summary>
public readonly record struct Mass : IComparable<Mass>
{
    /// <summary>
    /// Initializes a new <see cref="Mass"/> from a canonical SI value in kilograms.
    /// </summary>
    /// <param name="kilograms">The mass in kilograms (<c>kg</c>).</param>
    public Mass(double kilograms) => Kilograms = kilograms;

    /// <summary>Gets the canonical SI value in kilograms (<c>kg</c>).</summary>
    public double Kilograms { get; }

    /// <summary>Gets a zero-mass value.</summary>
    public static Mass Zero => new(0.0);

    /// <summary>Creates a <see cref="Mass"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Mass From(double value, MassUnit unit) => new(value * UnitFactors.ToKilogramsFactor(unit));

    /// <summary>Creates a <see cref="Mass"/> from kilograms (<c>kg</c>).</summary>
    public static Mass FromKilograms(double kilograms) => new(kilograms);

    /// <summary>Creates a <see cref="Mass"/> from metric tons (<c>t</c>).</summary>
    public static Mass FromMetricTons(double metricTons) => From(metricTons, MassUnit.MetricTon);

    /// <summary>Creates a <see cref="Mass"/> from pound-mass (<c>lbm</c>).</summary>
    public static Mass FromPoundsMass(double poundsMass) => From(poundsMass, MassUnit.PoundMass);

    /// <summary>Creates a <see cref="Mass"/> from slugs (<c>slug</c>).</summary>
    public static Mass FromSlugs(double slugs) => From(slugs, MassUnit.Slug);

    /// <summary>Converts this mass to the specified <paramref name="unit"/>.</summary>
    public double To(MassUnit unit) => Kilograms / UnitFactors.ToKilogramsFactor(unit);

    /// <summary>Converts this mass to pound-mass (<c>lbm</c>).</summary>
    public double ToPoundsMass() => To(MassUnit.PoundMass);

    /// <summary>Converts this mass to slugs (<c>slug</c>).</summary>
    public double ToSlugs() => To(MassUnit.Slug);

    /// <inheritdoc />
    public int CompareTo(Mass other) => Kilograms.CompareTo(other.Kilograms);

    /// <summary>Adds two masses.</summary>
    public static Mass operator +(Mass a, Mass b) => new(a.Kilograms + b.Kilograms);

    /// <summary>Subtracts two masses.</summary>
    public static Mass operator -(Mass a, Mass b) => new(a.Kilograms - b.Kilograms);

    /// <summary>Scales a mass by a scalar factor.</summary>
    public static Mass operator *(Mass a, double scalar) => new(a.Kilograms * scalar);

    /// <summary>Scales a mass by a scalar factor.</summary>
    public static Mass operator *(double scalar, Mass a) => new(scalar * a.Kilograms);

    /// <summary>Divides a mass by a scalar factor.</summary>
    public static Mass operator /(Mass a, double scalar) => new(a.Kilograms / scalar);

    /// <summary>Computes the dimensionless ratio of two masses.</summary>
    public static double operator /(Mass a, Mass b) => a.Kilograms / b.Kilograms;

    /// <summary>Determines whether the first mass is less than the second.</summary>
    public static bool operator <(Mass a, Mass b) => a.Kilograms < b.Kilograms;

    /// <summary>Determines whether the first mass is greater than the second.</summary>
    public static bool operator >(Mass a, Mass b) => a.Kilograms > b.Kilograms;

    /// <summary>Determines whether the first mass is less than or equal to the second.</summary>
    public static bool operator <=(Mass a, Mass b) => a.Kilograms <= b.Kilograms;

    /// <summary>Determines whether the first mass is greater than or equal to the second.</summary>
    public static bool operator >=(Mass a, Mass b) => a.Kilograms >= b.Kilograms;

    /// <inheritdoc />
    public override string ToString() => $"{Kilograms:G6} kg";
}

/// <summary>
/// Represents an absolute temperature stored internally in canonical SI kelvins (<c>K</c>).
/// </summary>
public readonly record struct Temperature : IComparable<Temperature>
{
    /// <summary>
    /// Initializes a new <see cref="Temperature"/> from a canonical SI value in kelvins.
    /// </summary>
    /// <param name="kelvins">The absolute temperature in kelvins (<c>K</c>).</param>
    public Temperature(double kelvins) => Kelvins = kelvins;

    /// <summary>Gets the canonical SI value in kelvins (<c>K</c>).</summary>
    public double Kelvins { get; }

    /// <summary>Gets absolute zero (<c>0 K</c>).</summary>
    public static Temperature AbsoluteZero => new(0.0);

    /// <summary>Creates a <see cref="Temperature"/> from a value in the specified <paramref name="unit"/>.</summary>
    public static Temperature From(double value, TemperatureUnit unit) => unit switch
    {
        TemperatureUnit.Kelvin => new(value),
        TemperatureUnit.Celsius => new(value + UnitFactors.CelsiusOffset),
        TemperatureUnit.Fahrenheit => new(((value - 32.0) * 5.0 / 9.0) + UnitFactors.CelsiusOffset),
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported temperature unit."),
    };

    /// <summary>Creates a <see cref="Temperature"/> from kelvins (<c>K</c>).</summary>
    public static Temperature FromKelvins(double kelvins) => new(kelvins);

    /// <summary>Creates a <see cref="Temperature"/> from degrees Celsius (<c>°C</c>).</summary>
    public static Temperature FromCelsius(double celsius) => From(celsius, TemperatureUnit.Celsius);

    /// <summary>Creates a <see cref="Temperature"/> from degrees Fahrenheit (<c>°F</c>).</summary>
    public static Temperature FromFahrenheit(double fahrenheit) => From(fahrenheit, TemperatureUnit.Fahrenheit);

    /// <summary>Converts this temperature to the specified <paramref name="unit"/>.</summary>
    public double To(TemperatureUnit unit) => unit switch
    {
        TemperatureUnit.Kelvin => Kelvins,
        TemperatureUnit.Celsius => Kelvins - UnitFactors.CelsiusOffset,
        TemperatureUnit.Fahrenheit => ((Kelvins - UnitFactors.CelsiusOffset) * 9.0 / 5.0) + 32.0,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported temperature unit."),
    };

    /// <summary>Converts this temperature to degrees Celsius (<c>°C</c>).</summary>
    public double ToCelsius() => To(TemperatureUnit.Celsius);

    /// <summary>Converts this temperature to degrees Fahrenheit (<c>°F</c>).</summary>
    public double ToFahrenheit() => To(TemperatureUnit.Fahrenheit);

    /// <inheritdoc />
    public int CompareTo(Temperature other) => Kelvins.CompareTo(other.Kelvins);

    /// <summary>Determines whether the first temperature is less than the second.</summary>
    public static bool operator <(Temperature a, Temperature b) => a.Kelvins < b.Kelvins;

    /// <summary>Determines whether the first temperature is greater than the second.</summary>
    public static bool operator >(Temperature a, Temperature b) => a.Kelvins > b.Kelvins;

    /// <summary>Determines whether the first temperature is less than or equal to the second.</summary>
    public static bool operator <=(Temperature a, Temperature b) => a.Kelvins <= b.Kelvins;

    /// <summary>Determines whether the first temperature is greater than or equal to the second.</summary>
    public static bool operator >=(Temperature a, Temperature b) => a.Kelvins >= b.Kelvins;

    /// <inheritdoc />
    public override string ToString() => $"{Kelvins:G6} K";
}
