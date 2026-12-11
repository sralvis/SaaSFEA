using System.Collections.Immutable;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Identifies the design methodology of a load combination.
/// </summary>
public enum LoadCombinationType
{
    /// <summary>Load and Resistance Factor Design (strength limit state).</summary>
    Lrfd = 0,

    /// <summary>Allowable Strength Design (allowable stress).</summary>
    Asd = 1,

    /// <summary>Serviceability / deflection check combination.</summary>
    Service = 2,
}

/// <summary>
/// Associates a load case identifier with a scalar combination factor.
/// </summary>
public sealed record LoadCaseFactor
{
    /// <summary>Gets the referenced load case identifier.</summary>
    public string LoadCaseId { get; }

    /// <summary>Gets the scalar multiplier applied to the load case.</summary>
    public double Factor { get; }

    /// <summary>
    /// Initializes a new <see cref="LoadCaseFactor"/>.
    /// </summary>
    public LoadCaseFactor(string loadCaseId, double factor)
    {
        if (string.IsNullOrWhiteSpace(loadCaseId))
        {
            throw new ArgumentException("LoadCase ID cannot be null or whitespace.", nameof(loadCaseId));
        }

        Factor = GeometryGuard.EnsureFinite(factor);
        LoadCaseId = loadCaseId;
    }
}

/// <summary>
/// Represents an immutable factored linear combination of primary <see cref="LoadCase"/> entries.
/// </summary>
public sealed record LoadCombination
{
    /// <summary>Gets the unique identifier of the load combination.</summary>
    public string Id { get; }

    /// <summary>Gets the display name of the load combination.</summary>
    public string Name { get; }

    /// <summary>Gets the design method type (LRFD, ASD, or Service).</summary>
    public LoadCombinationType CombinationType { get; }

    /// <summary>Gets the ordered list of load case factors.</summary>
    public ImmutableArray<LoadCaseFactor> Factors { get; }

    /// <summary>
    /// Initializes a new <see cref="LoadCombination"/>.
    /// </summary>
    public LoadCombination(
        string id,
        string name,
        LoadCombinationType combinationType,
        IEnumerable<LoadCaseFactor> factors)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("LoadCombination ID cannot be null or whitespace.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("LoadCombination name cannot be null or whitespace.", nameof(name));
        }

        ArgumentNullException.ThrowIfNull(factors);
        ImmutableArray<LoadCaseFactor> factorArray = factors.ToImmutableArray();
        if (factorArray.IsEmpty)
        {
            throw new ArgumentException("LoadCombination must contain at least one LoadCaseFactor.", nameof(factors));
        }

        Id = id;
        Name = name;
        CombinationType = combinationType;
        Factors = factorArray;
    }
}
