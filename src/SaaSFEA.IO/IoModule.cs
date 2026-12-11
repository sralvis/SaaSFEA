using SaaSFEA.Core;

namespace SaaSFEA.IO;

/// <summary>
/// Provides assembly metadata and interoperability entry points for SaaSFEA file parsers and exporters.
/// </summary>
public static class IoModule
{
    /// <summary>
    /// Gets the expected internal length unit symbol from <see cref="CoreModule"/>.
    /// </summary>
    public static string CoreLengthUnit => CoreModule.InternalLengthUnit;
}
