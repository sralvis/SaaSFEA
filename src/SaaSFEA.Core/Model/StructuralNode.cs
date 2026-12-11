using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Represents an immutable 3D structural node (joint) in canonical SI coordinates.
/// </summary>
public sealed record StructuralNode
{
    /// <summary>
    /// Gets the unique identifier of the node.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets an optional human-readable label for the node.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>
    /// Gets the global X coordinate.
    /// </summary>
    public Length X { get; }

    /// <summary>
    /// Gets the global Y coordinate.
    /// </summary>
    public Length Y { get; }

    /// <summary>
    /// Gets the global Z coordinate.
    /// </summary>
    public Length Z { get; }

    /// <summary>
    /// Initializes a new <see cref="StructuralNode"/> with validated finite coordinates.
    /// </summary>
    /// <param name="id">Unique non-empty node identifier.</param>
    /// <param name="x">Global X coordinate.</param>
    /// <param name="y">Global Y coordinate.</param>
    /// <param name="z">Global Z coordinate.</param>
    /// <param name="label">Optional display label.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is null or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any coordinate is non-finite.</exception>
    public StructuralNode(string id, Length x, Length y, Length z, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Node ID cannot be null or whitespace.", nameof(id));
        }

        GeometryGuard.EnsureValidCoordinates(x.Meters, y.Meters, z.Meters);

        Id = id;
        X = x;
        Y = y;
        Z = z;
        Label = label;
    }

    /// <summary>
    /// Computes the Euclidean distance from this node to <paramref name="other"/>.
    /// </summary>
    /// <param name="other">The target node.</param>
    /// <returns>The non-negative distance between the two nodes.</returns>
    public Length DistanceTo(StructuralNode other)
    {
        ArgumentNullException.ThrowIfNull(other);
        double dx = other.X.Meters - X.Meters;
        double dy = other.Y.Meters - Y.Meters;
        double dz = other.Z.Meters - Z.Meters;
        return Length.FromMeters(Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)));
    }
}
