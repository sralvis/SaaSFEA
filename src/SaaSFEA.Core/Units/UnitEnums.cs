namespace SaaSFEA.Core.Units;

/// <summary>
/// Identifies the supported display and input unit presets for structural modeling and results.
/// </summary>
public enum UnitPreset
{
    /// <summary>
    /// Canonical SI internal units: m, N, N·m, Pa, N/m, m², m⁴, m³, kg, K, rad.
    /// </summary>
    Si = 0,

    /// <summary>
    /// US Customary kip-foot preset: ft, kip, kip·ft, ksi, kip/ft, in², in⁴, in³, lbm, °F, deg.
    /// </summary>
    KipFt = 1,

    /// <summary>
    /// US Customary kip-inch preset: in, kip, kip·in, ksi, kip/in, in², in⁴, in³, lbm, °F, deg.
    /// </summary>
    KipIn = 2,

    /// <summary>
    /// Metric kilonewton-meter preset: m, kN, kN·m, MPa, kN/m, m², m⁴, m³, kg, °C, deg.
    /// </summary>
    KnM = 3,

    /// <summary>
    /// Metric newton-millimeter preset: mm, N, N·mm, MPa, N/mm, mm², mm⁴, mm³, kg, °C, deg.
    /// </summary>
    NMm = 4,

    /// <summary>
    /// US Customary pound-foot preset: ft, lb, lb·ft, psi, lb/ft, in², in⁴, in³, lbm, °F, deg.
    /// </summary>
    LbFt = 5,
}

/// <summary>
/// Identifies supported length units.
/// </summary>
public enum LengthUnit
{
    /// <summary>Meter (m) — canonical SI unit.</summary>
    Meter = 0,

    /// <summary>Millimeter (mm).</summary>
    Millimeter = 1,

    /// <summary>Centimeter (cm).</summary>
    Centimeter = 2,

    /// <summary>International foot (ft, 0.3048 m).</summary>
    Foot = 3,

    /// <summary>International inch (in, 0.0254 m).</summary>
    Inch = 4,
}

/// <summary>
/// Identifies supported force units.
/// </summary>
public enum ForceUnit
{
    /// <summary>Newton (N) — canonical SI unit.</summary>
    Newton = 0,

    /// <summary>Kilonewton (kN).</summary>
    Kilonewton = 1,

    /// <summary>Pound-force (lb).</summary>
    PoundForce = 2,

    /// <summary>Kilopound-force (kip, 1000 lb).</summary>
    Kip = 3,
}

/// <summary>
/// Identifies supported bending and torsional moment units.
/// </summary>
public enum MomentUnit
{
    /// <summary>Newton-meter (N·m) — canonical SI unit.</summary>
    NewtonMeter = 0,

    /// <summary>Newton-millimeter (N·mm).</summary>
    NewtonMillimeter = 1,

    /// <summary>Kilonewton-meter (kN·m).</summary>
    KilonewtonMeter = 2,

    /// <summary>Pound-foot (lb·ft).</summary>
    PoundFoot = 3,

    /// <summary>Kip-foot (kip·ft).</summary>
    KipFoot = 4,

    /// <summary>Kip-inch (kip·in).</summary>
    KipInch = 5,
}

/// <summary>
/// Identifies supported stress, pressure, and elastic modulus units.
/// </summary>
public enum StressUnit
{
    /// <summary>Pascal (Pa = N/m²) — canonical SI unit.</summary>
    Pascal = 0,

    /// <summary>Kilopascal (kPa).</summary>
    Kilopascal = 1,

    /// <summary>Megapascal (MPa = N/mm²).</summary>
    Megapascal = 2,

    /// <summary>Gigapascal (GPa).</summary>
    Gigapascal = 3,

    /// <summary>Pound per square inch (psi).</summary>
    PoundPerSquareInch = 4,

    /// <summary>Kip per square inch (ksi).</summary>
    KipPerSquareInch = 5,

    /// <summary>Pound per square foot (psf).</summary>
    PoundPerSquareFoot = 6,

    /// <summary>Kip per square foot (ksf).</summary>
    KipPerSquareFoot = 7,
}

/// <summary>
/// Identifies supported distributed line-load units.
/// </summary>
public enum DistributedLoadUnit
{
    /// <summary>Newton per meter (N/m) — canonical SI unit.</summary>
    NewtonPerMeter = 0,

    /// <summary>Newton per millimeter (N/mm).</summary>
    NewtonPerMillimeter = 1,

    /// <summary>Kilonewton per meter (kN/m).</summary>
    KilonewtonPerMeter = 2,

    /// <summary>Pound-force per foot (lb/ft).</summary>
    PoundPerFoot = 3,

    /// <summary>Kip per foot (kip/ft).</summary>
    KipPerFoot = 4,

    /// <summary>Kip per inch (kip/in).</summary>
    KipPerInch = 5,
}

/// <summary>
/// Identifies supported cross-sectional area units.
/// </summary>
public enum AreaUnit
{
    /// <summary>Square meter (m²) — canonical SI unit.</summary>
    SquareMeter = 0,

    /// <summary>Square millimeter (mm²).</summary>
    SquareMillimeter = 1,

    /// <summary>Square centimeter (cm²).</summary>
    SquareCentimeter = 2,

    /// <summary>Square foot (ft²).</summary>
    SquareFoot = 3,

    /// <summary>Square inch (in²).</summary>
    SquareInch = 4,
}

/// <summary>
/// Identifies supported second moment of area (moment of inertia) units.
/// </summary>
public enum InertiaUnit
{
    /// <summary>Meter to the fourth power (m⁴) — canonical SI unit.</summary>
    MeterToFourth = 0,

    /// <summary>Millimeter to the fourth power (mm⁴).</summary>
    MillimeterToFourth = 1,

    /// <summary>Centimeter to the fourth power (cm⁴).</summary>
    CentimeterToFourth = 2,

    /// <summary>Foot to the fourth power (ft⁴).</summary>
    FootToFourth = 3,

    /// <summary>Inch to the fourth power (in⁴).</summary>
    InchToFourth = 4,
}

/// <summary>
/// Identifies supported elastic and plastic section modulus units.
/// </summary>
public enum SectionModulusUnit
{
    /// <summary>Cubic meter (m³) — canonical SI unit.</summary>
    CubicMeter = 0,

    /// <summary>Cubic millimeter (mm³).</summary>
    CubicMillimeter = 1,

    /// <summary>Cubic centimeter (cm³).</summary>
    CubicCentimeter = 2,

    /// <summary>Cubic foot (ft³).</summary>
    CubicFoot = 3,

    /// <summary>Cubic inch (in³).</summary>
    CubicInch = 4,
}

/// <summary>
/// Identifies supported mass units.
/// </summary>
public enum MassUnit
{
    /// <summary>Kilogram (kg) — canonical SI unit.</summary>
    Kilogram = 0,

    /// <summary>Metric ton (t, 1000 kg).</summary>
    MetricTon = 1,

    /// <summary>Pound-mass (lbm, 0.45359237 kg).</summary>
    PoundMass = 2,

    /// <summary>Slug (lbf·s²/ft).</summary>
    Slug = 3,
}

/// <summary>
/// Identifies supported temperature units.
/// </summary>
public enum TemperatureUnit
{
    /// <summary>Kelvin (K) — canonical SI unit.</summary>
    Kelvin = 0,

    /// <summary>Degrees Celsius (°C).</summary>
    Celsius = 1,

    /// <summary>Degrees Fahrenheit (°F).</summary>
    Fahrenheit = 2,
}

/// <summary>
/// Identifies supported planar angle units.
/// </summary>
public enum AngleUnit
{
    /// <summary>Radian (rad) — canonical SI unit.</summary>
    Radian = 0,

    /// <summary>Degree (°).</summary>
    Degree = 1,
}
