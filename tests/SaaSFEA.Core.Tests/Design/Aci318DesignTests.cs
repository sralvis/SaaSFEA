using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Design;

/// <summary>
/// Verification suite for ACI 318-19 reinforced concrete beam flexure/shear and column P-M interaction checks
/// against ACI SP-17 Design Handbook worked examples and RISA-3D Verification Problem 14 (concrete design).
/// </summary>
public sealed class Aci318DesignTests
{
    private const double TolerancePercent = 0.5;

    private static IsotropicMaterial Concrete4000Psi() => MaterialPresets.Concrete4000Psi();

    [Fact]
    public void AciSp17_SinglyReinforcedBeamFlexure_MatchesClosedFormWithin05Percent()
    {
        // ACI SP-17 Beam Example: b = 12 in, h = 24 in, d = 21.5 in, f'c = 4000 psi, fy = 60 ksi, As = 3.16 in^2 (4-#8)
        // Hand calc:
        //   beta1 = 0.85
        //   a = As*fy / (0.85*f'c*b) = 3.16*60 / (0.85*4*12) = 4.6471 in
        //   c = a / 0.85 = 5.4671 in
        //   eps_t = 0.003*(21.5 - 5.4671)/5.4671 = 0.008798 >= 0.00507 -> Tension-Controlled, phi = 0.90
        //   Mn = 3.16*60*(21.5 - 4.6471/2)/12 = 303.00 kip-ft
        //   phi*Mn = 0.90 * 303.00 = 272.70 kip-ft
        //   As,min = max(3*sqrt(4000)/60000, 200/60000) * 12 * 21.5 = 0.860 in^2
        var parameters = new Aci318BeamParameters
        {
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            TensionSteelArea = Area.FromSquareInches(3.16),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamFlexureResult result = Aci318BeamFlexure.Evaluate(
            Concrete4000Psi(),
            parameters,
            Moment.FromKipFeet(220.0));

        BenchmarkAssert.WithinPercent(0.85, result.Beta1, TolerancePercent, label: "SP17.Flex.Beta1");
        BenchmarkAssert.WithinPercent(4.6471, result.CompressionBlockDepth.ToInches(), TolerancePercent, label: "SP17.Flex.a");
        BenchmarkAssert.WithinPercent(5.4671, result.NeutralAxisDepth.ToInches(), TolerancePercent, label: "SP17.Flex.c");
        BenchmarkAssert.WithinPercent(0.008798, result.NetTensileStrain, TolerancePercent, label: "SP17.Flex.eps_t");
        BenchmarkAssert.WithinPercent(0.90, result.Phi, TolerancePercent, label: "SP17.Flex.phi");
        Assert.Equal(Aci318SectionClassification.TensionControlled, result.Classification);
        BenchmarkAssert.WithinPercent(303.00, result.NominalMoment.ToKipFeet(), TolerancePercent, label: "SP17.Flex.Mn");
        BenchmarkAssert.WithinPercent(272.70, result.DesignMoment.ToKipFeet(), TolerancePercent, label: "SP17.Flex.phiMn");
        BenchmarkAssert.WithinPercent(0.860, result.MinimumSteelArea.ToSquareInches(), TolerancePercent, label: "SP17.Flex.AsMin");
        Assert.True(result.MeetsMinimumSteel);
        BenchmarkAssert.WithinPercent(220.0 / 272.70, result.DemandCapacityRatio, TolerancePercent, label: "SP17.Flex.DCR");
        Assert.True(result.IsPassing);
        Assert.True(result.Trace.Steps.Count >= 4);
    }

    [Fact]
    public void AciSp17_DoublyReinforcedAndTBeamFlexure_MatchesStrainCompatibility()
    {
        // Doubly reinforced beam: b = 14 in, h = 26 in, d = 23.5 in, d' = 2.5 in, f'c = 4000 psi, fy = 60 ksi
        // As = 6.00 in^2, As' = 1.58 in^2 (2-#8)
        // Compression steel yields (eps'_s > 0.00207):
        //   Cs = 1.58 * (60 - 0.85*4) = 89.428 kips
        //   Cc = Ts - Cs = 360 - 89.428 = 270.572 kips
        //   a = 270.572 / (0.85*4*14) = 5.6843 in, c = 6.6874 in
        //   eps'_s = 0.003*(6.6874 - 2.5)/6.6874 = 0.001878 < 0.002069 -> compression steel is slightly elastic!
        // Exact strain-compatibility check ensures bisection handles elastic compression steel accurately.
        var doublyParams = new Aci318BeamParameters
        {
            WebWidth = Length.FromInches(14.0),
            OverallDepth = Length.FromInches(26.0),
            EffectiveDepth = Length.FromInches(23.5),
            TensionSteelArea = Area.FromSquareInches(6.00),
            CompressionSteelArea = Area.FromSquareInches(1.58),
            CompressionSteelDepth = Length.FromInches(2.5),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamFlexureResult doubly = Aci318BeamFlexure.Evaluate(
            Concrete4000Psi(),
            doublyParams,
            Moment.FromKipFeet(550.0));

        // Verify equilibrium: Cc + Cs == Ts within tight tolerance
        double cIn = doubly.NeutralAxisDepth.ToInches();
        double aIn = doubly.CompressionBlockDepth.ToInches();
        double epsPrime = 0.003 * (cIn - 2.5) / cIn;
        double fsPrimeKsi = Math.Min(60.0, 29000.0 * epsPrime);
        double ccKips = 0.85 * 4.0 * 14.0 * aIn;
        double csKips = 1.58 * (fsPrimeKsi - (0.85 * 4.0));
        double tsKips = 6.00 * 60.0;
        BenchmarkAssert.WithinPercent(tsKips, ccKips + csKips, 0.05, label: "SP17.Doubly.Equilibrium");
        double expectedMnKipFt = ((ccKips * (23.5 - (0.5 * aIn))) + (csKips * (23.5 - 2.5))) / 12.0;
        BenchmarkAssert.WithinPercent(expectedMnKipFt, doubly.NominalMoment.ToKipFeet(), 0.1, label: "SP17.Doubly.Mn");
        Assert.Equal(Aci318SectionClassification.TensionControlled, doubly.Classification);

        // T-beam where compression block extends into web (a > hf)
        // bf = 30 in, bw = 12 in, hf = 3 in, h = 24 in, d = 21 in, f'c = 4000 psi, fy = 60 ksi, As = 6.0 in^2
        // Cf = 0.85*4*(30-12)*3 = 183.6 kips; Cw = 360 - 183.6 = 176.4 kips
        // a = 176.4 / (0.85*4*12) = 4.3235 in (> hf = 3 in)
        // Mn = [183.6*(21 - 1.5) + 176.4*(21 - 4.3235/2)] / 12 = 574.99 kip-ft
        var tBeamParams = new Aci318BeamParameters
        {
            WebWidth = Length.FromInches(12.0),
            EffectiveFlangeWidth = Length.FromInches(30.0),
            FlangeThickness = Length.FromInches(3.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.0),
            TensionSteelArea = Area.FromSquareInches(6.0),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamFlexureResult tBeam = Aci318BeamFlexure.Evaluate(
            Concrete4000Psi(),
            tBeamParams,
            Moment.FromKipFeet(450.0));

        BenchmarkAssert.WithinPercent(4.3235, tBeam.CompressionBlockDepth.ToInches(), TolerancePercent, label: "SP17.TBeam.a");
        BenchmarkAssert.WithinPercent(574.99, tBeam.NominalMoment.ToKipFeet(), TolerancePercent, label: "SP17.TBeam.Mn");
        Assert.True(tBeam.IsPassing);
    }

    [Fact]
    public void AciSp17_OneWayShear_WithAndWithoutMinimumStirrups_MatchesAci318_19()
    {
        // Case A: Beam with #3 U-stirrups (Av = 0.22 in^2) @ s = 8 in (meets Av,min)
        // bw = 12 in, h = 24 in, d = 21.5 in, f'c = 4000 psi, fyt = 60 ksi
        // Vc = 2*1.0*sqrt(4000)*12*21.5 / 1000 = 32.635 kips
        // Vs = 0.22*60*21.5 / 8 = 35.475 kips
        // phi*Vn = 0.75 * (32.635 + 35.475) = 51.082 kips
        var withStirrups = new Aci318BeamParameters
        {
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            TensionSteelArea = Area.FromSquareInches(3.16),
            StirrupArea = Area.FromSquareInches(0.22),
            StirrupSpacing = Length.FromInches(8.0),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamShearResult shearWith = Aci318BeamShear.Evaluate(
            Concrete4000Psi(),
            withStirrups,
            Force.FromKips(45.0));

        Assert.True(shearWith.MeetsMinimumShearReinforcement);
        BenchmarkAssert.WithinPercent(32.635, shearWith.ConcreteShearStrength.ToKips(), TolerancePercent, label: "SP17.Shear.Vc");
        BenchmarkAssert.WithinPercent(35.475, shearWith.SteelShearStrength.ToKips(), TolerancePercent, label: "SP17.Shear.Vs");
        BenchmarkAssert.WithinPercent(51.082, shearWith.DesignShearStrength.ToKips(), TolerancePercent, label: "SP17.Shear.phiVn");
        Assert.True(shearWith.IsPassing);

        // Case B: No stirrups (Av < Av,min) -> ACI 318-19 Table 22.5.5.1(c) with size effect lambda_s
        // lambda_s = sqrt(2 / (1 + 21.5/10)) = 0.7968
        // rho_w = 3.16 / (12 * 21.5) = 0.012248
        // Vc = 8 * 0.7968 * 1.0 * (0.012248)^(1/3) * sqrt(4000) * 12 * 21.5 / 1000 = 23.972 kips
        // phi*Vn = 0.75 * 23.972 = 17.979 kips
        var noStirrups = withStirrups with { StirrupArea = Area.Zero, StirrupSpacing = Length.Zero };
        Aci318BeamShearResult shearWithout = Aci318BeamShear.Evaluate(
            Concrete4000Psi(),
            noStirrups,
            Force.FromKips(15.0));

        Assert.False(shearWithout.MeetsMinimumShearReinforcement);
        BenchmarkAssert.WithinPercent(0.7968, shearWithout.SizeEffectFactorLambdaS, TolerancePercent, label: "SP17.ShearNoStirrup.lambdaS");
        BenchmarkAssert.WithinPercent(23.972, shearWithout.ConcreteShearStrength.ToKips(), TolerancePercent, label: "SP17.ShearNoStirrup.Vc");
        BenchmarkAssert.WithinPercent(17.979, shearWithout.DesignShearStrength.ToKips(), TolerancePercent, label: "SP17.ShearNoStirrup.phiVn");
        Assert.True(shearWithout.IsPassing);
    }

    [Fact]
    public void AciSp17_TiedColumnPMInteraction_MatchesPublishedControlPoints()
    {
        // ACI SP-17 Column Example: 16 in x 16 in tied column, f'c = 4000 psi, fy = 60 ksi
        // 8-#9 bars (Ast = 8.00 in^2), 4 bars at d' = 2.5 in, 4 bars at d = 13.5 in
        // Hand calc:
        //   P0 = 0.85*4*(256 - 8) + 60*8 = 843.2 + 480.0 = 1323.2 kips
        //   Pn,max = 0.80 * 1323.2 = 1058.56 kips
        //   phi*Pn,max = 0.65 * 1058.56 = 688.064 kips
        //   phi*Pnt = 0.90 * (-60 * 8) = -432.0 kips
        //   Balanced: cb = (0.003 / (0.003 + 60/29000)) * 13.5 = 7.9898 in, ab = 6.7913 in
        //   Cc = 0.85*4*6.7913*16 = 369.449 kips
        //   eps'_s = 0.003*(7.9898 - 2.5)/7.9898 = 0.0020613 -> fs' = 59.777 ksi
        //   Fs' = 4.0 * (59.777 - 3.4) = 225.509 kips; Ts = 4.0 * 60 = 240.0 kips
        //   Pnb = 369.449 + 225.509 - 240.0 = 354.958 kips
        //   Mnb = [369.449*(8 - 6.7913/2) + (225.509 + 240.0)*(8 - 2.5)] / 12 = 355.12 kip-ft
        Aci318ColumnParameters colParams = Aci318ColumnParameters.CreateSymmetricRectangular(
            width: Length.FromInches(16.0),
            depth: Length.FromInches(16.0),
            coverToBarCentroid: Length.FromInches(2.5),
            totalSteelArea: Area.FromSquareInches(8.0),
            numberOfLayers: 2,
            confinement: Aci318ConfinementType.Tied,
            steelYieldStrength: Stress.FromKsi(60.0));

        var demandsInside = new Aci318ColumnDemands
        {
            FactoredAxialForce = Force.FromKips(300.0),
            FactoredMoment = Moment.FromKipFeet(180.0),
        };

        Aci318ColumnResult result = Aci318MemberChecker.EvaluateColumn(Concrete4000Psi(), colParams, demandsInside);

        BenchmarkAssert.WithinPercent(1323.2, result.PureCompressionNominal.ToKips(), TolerancePercent, label: "SP17.Col.P0");
        BenchmarkAssert.WithinPercent(1058.56, result.MaxNominalAxialStrength.ToKips(), TolerancePercent, label: "SP17.Col.PnMax");
        BenchmarkAssert.WithinPercent(688.064, result.MaxDesignAxialStrength.ToKips(), TolerancePercent, label: "SP17.Col.phiPnMax");
        BenchmarkAssert.WithinPercent(-432.0, result.PureTensionDesignStrength.ToKips(), TolerancePercent, label: "SP17.Col.phiPnt");
        BenchmarkAssert.WithinPercent(354.96, result.BalancedPoint.NominalAxial.ToKips(), TolerancePercent, label: "SP17.Col.Pnb");
        BenchmarkAssert.WithinPercent(355.12, result.BalancedPoint.NominalMoment.ToKipFeet(), TolerancePercent, label: "SP17.Col.Mnb");
        Assert.True(result.IsPassing);
        Assert.InRange(result.DemandCapacityRatio, 0.70, 0.90);

        // Demand outside envelope must fail (DCR > 1.0)
        var demandsOutside = new Aci318ColumnDemands
        {
            FactoredAxialForce = Force.FromKips(400.0),
            FactoredMoment = Moment.FromKipFeet(280.0),
        };
        Aci318ColumnResult failResult = Aci318MemberChecker.EvaluateColumn(Concrete4000Psi(), colParams, demandsOutside);
        Assert.False(failResult.IsPassing);
        Assert.True(failResult.DemandCapacityRatio > 1.0);
    }

    [Fact]
    public void Risa3D_Problem14_ConcreteBeamEndToEndSolveAndCodeCheck_MatchesClosedForm()
    {
        // RISA-3D Verification Problem 14 style reinforced concrete simply supported beam:
        // Span L = 24 ft, b = 14 in, h = 24 in, d = 21.5 in, f'c = 4000 psi, fy = 60 ksi
        // Factored uniform load wu = 3.0 kip/ft -> Mu = wu*L^2/8 = 216.0 kip-ft, Vu = wu*L/2 = 36.0 kips
        // Reinforcement: 4-#8 bottom bars (As = 3.16 in^2), #3 stirrups @ 10 in (Av = 0.22 in^2)
        IsotropicMaterial concrete = Concrete4000Psi();
        CrossSection rectSection = CrossSection.CreateRectangular("RC14X24", "14x24 Concrete Beam", Length.FromInches(14.0), Length.FromInches(24.0));

        var beam = new FrameMember("B1", "N1", "N2", concrete.Id, rectSection.Id);
        var lc = new LoadCase("U1", "Factored Gravity", LoadCaseCategory.Dead);

        StructuralModel model = new StructuralModel()
            .WithMaterial(concrete)
            .WithCrossSection(rectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(24.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(new NodalSupport("S2", "N2", restrainDx: false, restrainDy: true, restrainDz: true, restrainRx: true, restrainRy: false, restrainRz: false))
            .WithMember(beam)
            .WithLoadCase(lc)
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL1",
                lc.Id,
                beam.Id,
                LoadDirection.GlobalY,
                DistributedLoad.FromKipsPerFoot(-3.0),
                DistributedLoad.FromKipsPerFoot(-3.0)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);
        MemberResult beamResult = analysis.LoadCaseResults[lc.Id].MemberResults[beam.Id];

        BenchmarkAssert.WithinPercent(216.0, beamResult.MaxAbsMomentZ.ToKipFeet(), 0.1, label: "RISA14.FEA.Mu");
        BenchmarkAssert.WithinPercent(36.0, beamResult.MaxAbsShearY.ToKips(), 0.1, label: "RISA14.FEA.Vu");

        var beamParams = new Aci318BeamParameters
        {
            WebWidth = Length.FromInches(14.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            TensionSteelArea = Area.FromSquareInches(3.16),
            StirrupArea = Area.FromSquareInches(0.22),
            StirrupSpacing = Length.FromInches(10.0),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamDesignResult design = Aci318MemberChecker.EvaluateBeamMember(model, beam, beamResult, beamParams, lc.Id);

        // Hand calc:
        //   a = 3.16*60 / (0.85*4*14) = 3.9832 in -> Mn = 3.16*60*(21.5 - 1.9916)/12 = 308.23 kip-ft -> phi*Mn = 277.41 kip-ft
        //   Flexure DCR = 216.0 / 277.41 = 0.7786
        //   Vc = 2*sqrt(4000)*14*21.5 / 1000 = 38.074 kips; Vs = 0.22*60*21.5 / 10 = 28.380 kips
        //   phi*Vn = 0.75 * (38.074 + 28.380) = 49.840 kips; Shear DCR = 36.0 / 49.840 = 0.7223
        BenchmarkAssert.WithinPercent(277.41, design.Flexure.DesignMoment.ToKipFeet(), TolerancePercent, label: "RISA14.Design.phiMn");
        BenchmarkAssert.WithinPercent(0.7786, design.Flexure.DemandCapacityRatio, TolerancePercent, label: "RISA14.Design.FlexDcr");
        BenchmarkAssert.WithinPercent(49.840, design.Shear.DesignShearStrength.ToKips(), TolerancePercent, label: "RISA14.Design.phiVn");
        BenchmarkAssert.WithinPercent(0.7223, design.Shear.DemandCapacityRatio, TolerancePercent, label: "RISA14.Design.ShearDcr");
        BenchmarkAssert.WithinPercent(0.7786, design.GoverningDcr, TolerancePercent, label: "RISA14.Design.GovDcr");
        Assert.True(design.IsPassing);
        Assert.Contains("ACI 318-19", design.FullTrace.FormatPlainText(), StringComparison.Ordinal);
    }
}
