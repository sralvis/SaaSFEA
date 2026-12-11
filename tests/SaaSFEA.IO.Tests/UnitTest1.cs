using SaaSFEA.IO;

namespace SaaSFEA.IO.Tests;

public class IoModuleTests
{
    [Fact]
    public void CoreLengthUnit_MatchesCoreModule()
    {
        Assert.Equal("m", IoModule.CoreLengthUnit);
    }
}
