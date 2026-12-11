using SaaSFEA.Core;

namespace SaaSFEA.Core.Tests;

public class CoreModuleTests
{
    [Fact]
    public void InternalUnits_AreCanonicalSI()
    {
        Assert.Equal("m", CoreModule.InternalLengthUnit);
        Assert.Equal("N", CoreModule.InternalForceUnit);
    }
}
