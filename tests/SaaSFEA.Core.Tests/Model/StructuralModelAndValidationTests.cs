using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Model;

public sealed class StructuralModelAndValidationTests
{
    private static StructuralModel CreateValidPortalFrame()
    {
        Material steel = MaterialPresets.SteelA992();
        CrossSection colSec = CrossSection.CreateIShape(
            "SEC-COL", "W12X65",
            Length.FromInches(12.1), Length.FromInches(12.0), Length.FromInches(0.605), Length.FromInches(0.39));
        CrossSection beamSec = CrossSection.CreateIShape(
            "SEC-BEAM", "W18X50",
            Length.FromInches(18.0), Length.FromInches(7.5), Length.FromInches(0.57), Length.FromInches(0.355));

        var n1 = new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero);
        var n2 = new StructuralNode("N2", Length.Zero, Length.FromFeet(12), Length.Zero);
        var n3 = new StructuralNode("N3", Length.FromFeet(24), Length.FromFeet(12), Length.Zero);
        var n4 = new StructuralNode("N4", Length.FromFeet(24), Length.Zero, Length.Zero);

        var m1 = new FrameMember("M1", "N1", "N2", steel.Id, colSec.Id)
        {
            RollAngle = Angle.FromDegrees(0),
            ShearDeformationFlag = true,
        };
        var m2 = new FrameMember("M2", "N2", "N3", steel.Id, beamSec.Id)
        {
            StartReleases = EndReleases.PinnedMoments,
            EndReleases = EndReleases.PinnedMoments,
            RigidOffsets = new RigidOffsets(Length.FromInches(6), Length.FromInches(6)),
            TensionCompressionFlag = TensionCompressionFlag.Both,
        };
        var m3 = new FrameMember("M3", "N4", "N3", steel.Id, colSec.Id);

        var dead = new LoadCase("LC-D", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0);
        var live = new LoadCase("LC-L", "Live", LoadCaseCategory.Live);

        return StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec)
            .WithNode(n1).WithNode(n2).WithNode(n3).WithNode(n4)
            .WithMember(m1).WithMember(m2).WithMember(m3)
            .WithSupport(NodalSupport.Fixed("SUP-1", "N1"))
            .WithSupport(NodalSupport.Pinned("SUP-4", "N4"))
            .WithLoadCase(dead)
            .WithLoadCase(live)
            .WithNodalLoad(new NodalLoad("NL-1", dead.Id, "N2", fx: Force.FromKips(5.0)))
            .WithMemberPointLoad(new MemberPointLoad("MPL-1", live.Id, "M2", LoadDirection.GlobalY, Force.FromKips(-10.0), 0.5))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("MDL-1", dead.Id, "M2", LoadDirection.GlobalY, DistributedLoad.FromKipsPerFoot(-1.2)))
            .WithMemberThermalLoad(new MemberThermalLoad("MTL-1", dead.Id, "M2", uniformTemperatureChangeKelvin: 25.0))
            .WithGeneratedAsce722Combinations();
    }

    [Fact]
    public void ValidPortalFrame_PassesValidation()
    {
        StructuralModel model = CreateValidPortalFrame();
        ModelValidationResult result = model.Validate();

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
        Assert.NotEmpty(model.LoadCombinations);
    }

    [Fact]
    public void StructuralModel_IsImmutableOnUpdates()
    {
        StructuralModel baseModel = StructuralModel.Empty
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero));

        StructuralModel updated = baseModel
            .WithNode(new StructuralNode("N2", Length.FromMeters(5), Length.Zero, Length.Zero));

        Assert.Single(baseModel.Nodes);
        Assert.Equal(2, updated.Nodes.Count);
    }

    [Fact]
    public void ObservableStructuralModel_RaisesEventsAndRoundTripsSnapshot()
    {
        StructuralModel snapshot = CreateValidPortalFrame();
        ObservableStructuralModel observable = ObservableStructuralModel.FromSnapshot(snapshot);

        int changeCount = 0;
        observable.ModelChanged += (_, _) => changeCount++;

        observable.Nodes.Add(new StructuralNode("N5", Length.FromMeters(10), Length.Zero, Length.Zero));
        Assert.Equal(1, changeCount);

        StructuralModel roundTrip = observable.ToSnapshot();
        Assert.Equal(snapshot.Nodes.Count + 1, roundTrip.Nodes.Count);
        Assert.Equal(snapshot.Members.Count, roundTrip.Members.Count);
        Assert.Equal(snapshot.LoadCombinations.Count, roundTrip.LoadCombinations.Count);
    }

    [Fact]
    public void Validator_DetectsMissingReferencesZeroLengthOffsetsAndCollinearKNode()
    {
        Material steel = MaterialPresets.SteelA992();
        CrossSection sec = CrossSection.CreateRectangular("S1", "Rect", Length.FromMeters(0.2), Length.FromMeters(0.3));

        StructuralModel badModel = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.Zero, Length.Zero)) // coincident with N1
            .WithNode(new StructuralNode("N3", Length.FromMeters(4), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("NK", Length.FromMeters(8), Length.Zero, Length.Zero)) // collinear with N1-N3
            .WithMember(new FrameMember("M-ZERO", "N1", "N2", steel.Id, sec.Id))
            .WithMember(new FrameMember("M-BAD-REF", "N1", "N-MISSING", "MAT-MISSING", "SEC-MISSING"))
            .WithMember(new FrameMember("M-BAD-OFFSET", "N1", "N3", steel.Id, sec.Id)
            {
                RigidOffsets = new RigidOffsets(Length.FromMeters(2.5), Length.FromMeters(2.0)),
                OrientationNodeId = "NK",
            })
            .WithNodalLoad(new NodalLoad("NL1", "LC-MISSING", "N-MISSING"))
            .WithLoadCombination(new LoadCombination("C1", "Bad", LoadCombinationType.Lrfd, [new LoadCaseFactor("LC-MISSING", 1.4)]));

        ModelValidationResult result = badModel.Validate();
        Assert.False(result.IsValid);

        HashSet<string> codes = result.Errors.Select(e => e.Code).ToHashSet();
        Assert.Contains("MEMBER_ZERO_LENGTH", codes);
        Assert.Contains("MEMBER_MISSING_END_NODE", codes);
        Assert.Contains("MEMBER_MISSING_MATERIAL", codes);
        Assert.Contains("MEMBER_MISSING_SECTION", codes);
        Assert.Contains("MEMBER_OFFSETS_EXCEED_LENGTH", codes);
        Assert.Contains("MEMBER_COLLINEAR_K_NODE", codes);
        Assert.Contains("NODAL_LOAD_MISSING_CASE", codes);
        Assert.Contains("NODAL_LOAD_MISSING_NODE", codes);
        Assert.Contains("COMBO_MISSING_LOAD_CASE", codes);
        Assert.Contains("MODEL_NO_SUPPORTS", codes);
    }

    [Fact]
    public void FrameMember_SameStartAndEndNode_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new FrameMember("M1", "N1", "N1", "MAT1", "SEC1"));
    }

    [Fact]
    public void NodalSupport_NegativeSpring_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NodalSupport("S1", "N1", springKyNewtonsPerMeter: -100.0));
    }

    [Fact]
    public void MemberLoads_InvalidRelativePositions_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MemberPointLoad("P1", "D", "M1", LoadDirection.GlobalY, Force.FromNewtons(100), 1.2));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MemberDistributedLoad(
                "D1", "D", "M1", LoadDirection.GlobalY,
                DistributedLoad.FromNewtonsPerMeter(100),
                DistributedLoad.FromNewtonsPerMeter(200),
                startRelativePosition: 0.6,
                endRelativePosition: 0.4));
    }
}
