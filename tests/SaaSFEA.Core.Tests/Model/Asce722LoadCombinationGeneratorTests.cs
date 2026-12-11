using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Tests.Model;

public sealed class Asce722LoadCombinationGeneratorTests
{
    [Fact]
    public void Generate_FullLoadCaseSuite_ProducesLrfdAndAsdCombinations()
    {
        LoadCase[] cases =
        [
            new("D", "D", LoadCaseCategory.Dead, selfWeightFactor: 1.0),
            new("L", "L", LoadCaseCategory.Live),
            new("Lr", "Lr", LoadCaseCategory.RoofLive),
            new("S", "S", LoadCaseCategory.Snow),
            new("W", "W", LoadCaseCategory.Wind),
            new("E", "E", LoadCaseCategory.Seismic),
            new("T", "T", LoadCaseCategory.Thermal),
        ];

        IReadOnlyList<LoadCombination> combos = Asce722LoadCombinationGenerator.Generate(cases);

        List<LoadCombination> lrfd = combos.Where(c => c.CombinationType == LoadCombinationType.Lrfd).ToList();
        List<LoadCombination> asd = combos.Where(c => c.CombinationType == LoadCombinationType.Asd).ToList();

        Assert.NotEmpty(lrfd);
        Assert.NotEmpty(asd);

        // Verify 1.4D exists in LRFD
        Assert.Contains(lrfd, c =>
            c.Factors.Length == 1 &&
            c.Factors[0].LoadCaseId == "D" &&
            Math.Abs(c.Factors[0].Factor - 1.4) < 1e-9);

        // Verify 0.9D - 1.0W exists in LRFD (lateral reversal)
        Assert.Contains(lrfd, c =>
            c.Factors.Length == 2 &&
            c.Factors.Any(f => f.LoadCaseId == "D" && Math.Abs(f.Factor - 0.9) < 1e-9) &&
            c.Factors.Any(f => f.LoadCaseId == "W" && Math.Abs(f.Factor + 1.0) < 1e-9));

        // Verify 1.2D + 1.0E + 1.0L + 0.2S exists in LRFD
        Assert.Contains(lrfd, c =>
            c.Factors.Any(f => f.LoadCaseId == "D" && Math.Abs(f.Factor - 1.2) < 1e-9) &&
            c.Factors.Any(f => f.LoadCaseId == "E" && Math.Abs(f.Factor - 1.0) < 1e-9) &&
            c.Factors.Any(f => f.LoadCaseId == "L" && Math.Abs(f.Factor - 1.0) < 1e-9) &&
            c.Factors.Any(f => f.LoadCaseId == "S" && Math.Abs(f.Factor - 0.2) < 1e-9));

        // Verify 1.0D and 0.6D + 0.7E exist in ASD
        Assert.Contains(asd, c =>
            c.Factors.Length == 1 &&
            c.Factors[0].LoadCaseId == "D" &&
            Math.Abs(c.Factors[0].Factor - 1.0) < 1e-9);

        Assert.Contains(asd, c =>
            c.Factors.Length == 2 &&
            c.Factors.Any(f => f.LoadCaseId == "D" && Math.Abs(f.Factor - 0.6) < 1e-9) &&
            c.Factors.Any(f => f.LoadCaseId == "E" && Math.Abs(f.Factor - 0.7) < 1e-9));
    }

    [Fact]
    public void Generate_DeadAndLiveOnly_DeduplicatesRedundantCombinations()
    {
        LoadCase[] cases =
        [
            new("D", "Dead", LoadCaseCategory.Dead),
            new("L", "Live", LoadCaseCategory.Live),
        ];

        IReadOnlyList<LoadCombination> lrfdOnly = Asce722LoadCombinationGenerator.Generate(
            cases,
            includeLrfd: true,
            includeAsd: false);

        // Only 1.4D and 1.2D + 1.6L apply when no Lr/S/W/E/T exist
        Assert.Equal(2, lrfdOnly.Count);
    }
}
