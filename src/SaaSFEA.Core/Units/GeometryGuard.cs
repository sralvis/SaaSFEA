using System.Runtime.CompilerServices;

namespace SaaSFEA.Core.Units;

/// <summary>
/// Provides validation guards for structural geometry, cross-sectional properties, and material parameters,
/// enforcing finite, non-negative, or strictly positive SI values.
/// </summary>
public static class GeometryGuard
{
    /// <summary>
    /// Default minimum geometric distance tolerance (<c>1e-9 m</c>) used to detect zero-length members.
    /// </summary>
    public const double DefaultLengthToleranceMeters = 1e-9;

    /// <summary>
    /// Ensures that a scalar <see cref="double"/> value is finite (neither <see cref="double.NaN"/> nor infinite).
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The automatically captured parameter name.</param>
    /// <returns>The validated finite <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is <c>NaN</c> or infinite.</exception>
    public static double EnsureFinite(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite (not NaN or infinity).");
        }

        return value;
    }

    /// <summary>
    /// Ensures that a scalar <see cref="double"/> value is finite and non-negative (<c>&gt;= 0</c>).
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The automatically captured parameter name.</param>
    /// <returns>The validated non-negative <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is negative, <c>NaN</c>, or infinite.</exception>
    public static double EnsureNonNegative(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        EnsureFinite(value, paramName);
        if (value < 0.0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be non-negative (>= 0).");
        }

        return value;
    }

    /// <summary>
    /// Ensures that a scalar <see cref="double"/> value is finite and strictly positive (<c>&gt; 0</c>).
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The automatically captured parameter name.</param>
    /// <returns>The validated positive <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="value"/> is zero, negative, <c>NaN</c>, or infinite.</exception>
    public static double EnsurePositive(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        EnsureFinite(value, paramName);
        if (value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be strictly positive (> 0).");
        }

        return value;
    }

    /// <summary>
    /// Ensures that a <see cref="Length"/> is finite and non-negative (<c>&gt;= 0 m</c>).
    /// </summary>
    public static Length EnsureNonNegative(Length length, [CallerArgumentExpression(nameof(length))] string? paramName = null)
    {
        EnsureNonNegative(length.Meters, paramName);
        return length;
    }

    /// <summary>
    /// Ensures that a <see cref="Length"/> is finite and strictly positive (<c>&gt; 0 m</c>).
    /// </summary>
    public static Length EnsurePositive(Length length, [CallerArgumentExpression(nameof(length))] string? paramName = null)
    {
        EnsurePositive(length.Meters, paramName);
        return length;
    }

    /// <summary>
    /// Ensures that an <see cref="Area"/> is finite and non-negative (<c>&gt;= 0 m²</c>).
    /// </summary>
    public static Area EnsureNonNegative(Area area, [CallerArgumentExpression(nameof(area))] string? paramName = null)
    {
        EnsureNonNegative(area.SquareMeters, paramName);
        return area;
    }

    /// <summary>
    /// Ensures that an <see cref="Area"/> is finite and strictly positive (<c>&gt; 0 m²</c>).
    /// </summary>
    public static Area EnsurePositive(Area area, [CallerArgumentExpression(nameof(area))] string? paramName = null)
    {
        EnsurePositive(area.SquareMeters, paramName);
        return area;
    }

    /// <summary>
    /// Ensures that an <see cref="Inertia"/> is finite and non-negative (<c>&gt;= 0 m⁴</c>).
    /// </summary>
    public static Inertia EnsureNonNegative(Inertia inertia, [CallerArgumentExpression(nameof(inertia))] string? paramName = null)
    {
        EnsureNonNegative(inertia.MetersToFourth, paramName);
        return inertia;
    }

    /// <summary>
    /// Ensures that an <see cref="Inertia"/> is finite and strictly positive (<c>&gt; 0 m⁴</c>).
    /// </summary>
    public static Inertia EnsurePositive(Inertia inertia, [CallerArgumentExpression(nameof(inertia))] string? paramName = null)
    {
        EnsurePositive(inertia.MetersToFourth, paramName);
        return inertia;
    }

    /// <summary>
    /// Ensures that a <see cref="SectionModulus"/> is finite and non-negative (<c>&gt;= 0 m³</c>).
    /// </summary>
    public static SectionModulus EnsureNonNegative(SectionModulus sectionModulus, [CallerArgumentExpression(nameof(sectionModulus))] string? paramName = null)
    {
        EnsureNonNegative(sectionModulus.CubicMeters, paramName);
        return sectionModulus;
    }

    /// <summary>
    /// Ensures that a <see cref="SectionModulus"/> is finite and strictly positive (<c>&gt; 0 m³</c>).
    /// </summary>
    public static SectionModulus EnsurePositive(SectionModulus sectionModulus, [CallerArgumentExpression(nameof(sectionModulus))] string? paramName = null)
    {
        EnsurePositive(sectionModulus.CubicMeters, paramName);
        return sectionModulus;
    }

    /// <summary>
    /// Ensures that a <see cref="Mass"/> is finite and non-negative (<c>&gt;= 0 kg</c>).
    /// </summary>
    public static Mass EnsureNonNegative(Mass mass, [CallerArgumentExpression(nameof(mass))] string? paramName = null)
    {
        EnsureNonNegative(mass.Kilograms, paramName);
        return mass;
    }

    /// <summary>
    /// Ensures that a <see cref="Mass"/> is finite and strictly positive (<c>&gt; 0 kg</c>).
    /// </summary>
    public static Mass EnsurePositive(Mass mass, [CallerArgumentExpression(nameof(mass))] string? paramName = null)
    {
        EnsurePositive(mass.Kilograms, paramName);
        return mass;
    }

    /// <summary>
    /// Ensures that a <see cref="Stress"/> (such as elastic modulus or yield strength) is finite and non-negative (<c>&gt;= 0 Pa</c>).
    /// </summary>
    public static Stress EnsureNonNegative(Stress stress, [CallerArgumentExpression(nameof(stress))] string? paramName = null)
    {
        EnsureNonNegative(stress.Pascals, paramName);
        return stress;
    }

    /// <summary>
    /// Ensures that a <see cref="Stress"/> (such as elastic modulus) is finite and strictly positive (<c>&gt; 0 Pa</c>).
    /// </summary>
    public static Stress EnsurePositive(Stress stress, [CallerArgumentExpression(nameof(stress))] string? paramName = null)
    {
        EnsurePositive(stress.Pascals, paramName);
        return stress;
    }

    /// <summary>
    /// Ensures that a <see cref="Temperature"/> is physically valid (<c>&gt;= 0 K</c>, absolute zero or warmer).
    /// </summary>
    public static Temperature EnsureValidAbsoluteTemperature(Temperature temperature, [CallerArgumentExpression(nameof(temperature))] string? paramName = null)
    {
        EnsureNonNegative(temperature.Kelvins, paramName);
        return temperature;
    }

    /// <summary>
    /// Ensures that 3D nodal coordinates (in meters) are all finite.
    /// </summary>
    public static void EnsureValidCoordinates(double xMeters, double yMeters, double zMeters)
    {
        EnsureFinite(xMeters);
        EnsureFinite(yMeters);
        EnsureFinite(zMeters);
    }

    /// <summary>
    /// Computes the Euclidean distance between two 3D points (in meters) and ensures it exceeds <paramref name="toleranceMeters"/>,
    /// preventing degenerate zero-length members.
    /// </summary>
    /// <param name="x1Meters">Start X coordinate in meters.</param>
    /// <param name="y1Meters">Start Y coordinate in meters.</param>
    /// <param name="z1Meters">Start Z coordinate in meters.</param>
    /// <param name="x2Meters">End X coordinate in meters.</param>
    /// <param name="y2Meters">End Y coordinate in meters.</param>
    /// <param name="z2Meters">End Z coordinate in meters.</param>
    /// <param name="toleranceMeters">Minimum allowed distance in meters (defaults to <see cref="DefaultLengthToleranceMeters"/>).</param>
    /// <returns>The strictly positive <see cref="Length"/> between the two points.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any coordinate is non-finite or <paramref name="toleranceMeters"/> is negative/non-finite.</exception>
    /// <exception cref="ArgumentException">Thrown when the two points are coincident within <paramref name="toleranceMeters"/>.</exception>
    public static Length EnsureDistinctPoints(
        double x1Meters,
        double y1Meters,
        double z1Meters,
        double x2Meters,
        double y2Meters,
        double z2Meters,
        double toleranceMeters = DefaultLengthToleranceMeters)
    {
        EnsureValidCoordinates(x1Meters, y1Meters, z1Meters);
        EnsureValidCoordinates(x2Meters, y2Meters, z2Meters);
        EnsureNonNegative(toleranceMeters);

        double dx = x2Meters - x1Meters;
        double dy = y2Meters - y1Meters;
        double dz = z2Meters - z1Meters;
        double distance = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));

        if (distance <= toleranceMeters)
        {
            throw new ArgumentException(
                $"Start and end points are coincident or closer than tolerance ({distance:E3} m <= {toleranceMeters:E3} m).");
        }

        return Length.FromMeters(distance);
    }
}
