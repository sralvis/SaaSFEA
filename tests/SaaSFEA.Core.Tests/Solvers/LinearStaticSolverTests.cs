using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Solvers;

public sealed class LinearStaticSolverTests
{
    private static readonly IsotropicMaterial Steel = new(
        "STEEL", "Structural Steel", MaterialCategory.Steel,
        Stress.FromGigapascals(200.0), 0.3, 7850.0, thermalExpansionCoefficient: 1.2e-5);

    private static readonly CrossSection RectSection = CrossSection.CreateRectangular(
        "RECT", "200x400", Length.FromMeters(0.2), Length.FromMeters(0.4));

    [Fact]
    public void Truss2D_TriangularPinJointed_MatchesExactStaticsAndDisplacements()
    {
        // Symmetric 2D truss: N1=(0,0), N2=(6,0), N3=(3,4); vertical load Fy = -100 kN at N3.
        // Member length = 5 m, sin(theta) = 4/5, cos(theta) = 3/5.
        // By statics: R1y = R2y = +50 kN, R1x = 0.
        // Inclined members M13, M23: N = -50 / (4/5) = -62.5 kN (compression).
        // Bottom chord M12: N = +62.5 * (3/5) = +37.5 kN (tension).
        var sec = new CrossSection(
            "A1", "TrussBar", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.002),
            Inertia.FromMetersToFourth(1e-6),
            Inertia.FromMetersToFourth(1e-6),
            Inertia.FromMetersToFourth(1e-6));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(6.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(3.0), Length.FromMeters(4.0), Length.Zero))
            .WithMember(new FrameMember("M12", "N1", "N2", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("M13", "N1", "N3", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("M23", "N2", "N3", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S2", "N2"))
            .WithLoadCase(new LoadCase("LC1", "Vertical", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N3", fy: Force.FromKilonewtons(-100.0)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });

        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];
        Assert.True(lc.IsSuccess);

        Assert.Equal(50_000.0, lc.Reactions["N1"].Fy.Newtons, 3);
        Assert.Equal(0.0, lc.Reactions["N1"].Fx.Newtons, 3);
        Assert.Equal(50_000.0, lc.Reactions["N2"].Fy.Newtons, 3);

        Assert.Equal(37_500.0, lc.MemberResults["M12"].Stations[0].AxialForce.Newtons, 3);
        Assert.Equal(-62_500.0, lc.MemberResults["M13"].Stations[0].AxialForce.Newtons, 3);
        Assert.Equal(-62_500.0, lc.MemberResults["M23"].Stations[0].AxialForce.Newtons, 3);

        // Exact vertical displacement at N3 by virtual work:
        // delta_y = sum(N_i * n_i * L_i / (E * A))
        double ea = Steel.ElasticModulus.Pascals * sec.Area.SquareMeters;
        double expectedDy = -((2.0 * 62_500.0 * 0.625 * 5.0) + (37_500.0 * 0.375 * 6.0)) / ea;
        Assert.Equal(expectedDy, lc.Displacements["N3"].Dy.Meters, 10);
    }

    [Fact]
    public void SpaceTruss3D_Tripod_MatchesExact3DStatics()
    {
        // Symmetric 3D tripod: 3 legs from base triangle on Y=0 to apex N4=(0, 4, 0)
        // Base nodes at radius R=3m in XZ plane: (3,0,0), (-1.5,0,2.598076211), (-1.5,0,-2.598076211).
        // Each leg length L = sqrt(3^2 + 4^2) = 5 m. Vertical load Fy = -120 kN at apex.
        // Each leg axial force = -40 kN / (4/5) = -50 kN (compression).
        double r = 3.0;
        double h = 4.0;
        var sec = new CrossSection(
            "A1", "Rod", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.001),
            Inertia.FromMetersToFourth(1e-6),
            Inertia.FromMetersToFourth(1e-6),
            Inertia.FromMetersToFourth(1e-6));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.FromMeters(r), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(-0.5 * r), Length.Zero, Length.FromMeters(r * Math.Sqrt(3.0) * 0.5)))
            .WithNode(new StructuralNode("N3", Length.FromMeters(-0.5 * r), Length.Zero, Length.FromMeters(-r * Math.Sqrt(3.0) * 0.5)))
            .WithNode(new StructuralNode("N4", Length.Zero, Length.FromMeters(h), Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N4", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("M2", "N2", "N4", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("M3", "N3", "N4", Steel.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.Pinned("S2", "N2"))
            .WithSupport(NodalSupport.Pinned("S3", "N3"))
            .WithLoadCase(new LoadCase("LC1", "ApexLoad", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N4", fy: Force.FromKilonewtons(-120.0)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        Assert.Equal(-50_000.0, lc.MemberResults["M1"].Stations[0].AxialForce.Newtons, 3);
        Assert.Equal(-50_000.0, lc.MemberResults["M2"].Stations[0].AxialForce.Newtons, 3);
        Assert.Equal(-50_000.0, lc.MemberResults["M3"].Stations[0].AxialForce.Newtons, 3);
        Assert.Equal(40_000.0, lc.Reactions["N1"].Fy.Newtons, 3);
        Assert.Equal(40_000.0, lc.Reactions["N2"].Fy.Newtons, 3);
        Assert.Equal(40_000.0, lc.Reactions["N3"].Fy.Newtons, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CantileverBeam_EulerBernoulliAndTimoshenko_MatchClosedFormDeflectionAndDiagrams(bool shearDeformation)
    {
        double l = 4.0;
        double p = -20_000.0; // -20 kN downward

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = shearDeformation })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "Tip", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N2", fy: Force.FromNewtons(p)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        double e = Steel.ElasticModulus.Pascals;
        double g = Steel.ShearModulus.Pascals;
        double iz = RectSection.InertiaZ.MetersToFourth;
        double avy = RectSection.ShearAreaY.SquareMeters;

        double expectedTipV = (p * l * l * l / (3.0 * e * iz)) + (shearDeformation ? (p * l / (g * avy)) : 0.0);
        double expectedTipRz = p * l * l / (2.0 * e * iz);

        Assert.Equal(expectedTipV, lc.Displacements["N2"].Dy.Meters, 10);
        Assert.Equal(expectedTipRz, lc.Displacements["N2"].Rz.Radians, 10);
        Assert.Equal(-p, lc.Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal(-p * l, lc.Reactions["N1"].Mz.NewtonMeters, 4);

        // Verify all 11 stations along the cantilever
        MemberResult mr = lc.MemberResults["M1"];
        Assert.Equal(11, mr.Stations.Count);
        foreach (MemberStationResult st in mr.Stations)
        {
            double x = st.Position.Meters;
            Assert.Equal(-p, st.ShearY.Newtons, 4);
            Assert.Equal(p * (l - x), st.MomentZ.NewtonMeters, 4);

            double expectedVx = (p * x * x * ((3.0 * l) - x) / (6.0 * e * iz)) +
                                (shearDeformation ? (p * x / (g * avy)) : 0.0);
            Assert.Equal(expectedVx, st.LocalV.Meters, 10);
        }
    }

    [Fact]
    public void Cantilever3D_BiaxialBendingTorsionAxial_MatchesExact6DofResponse()
    {
        double l = 3.0;
        double fx = 50_000.0;
        double fy = -10_000.0;
        double fz = 8_000.0;
        double mx = 4_000.0;

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "3D", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad(
                "NL1", "LC1", "N2",
                fx: Force.FromNewtons(fx),
                fy: Force.FromNewtons(fy),
                fz: Force.FromNewtons(fz),
                mx: Moment.FromNewtonMeters(mx)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        double e = Steel.ElasticModulus.Pascals;
        double g = Steel.ShearModulus.Pascals;
        NodalDisplacement tip = lc.Displacements["N2"];

        Assert.Equal(fx * l / (e * RectSection.Area.SquareMeters), tip.Dx.Meters, 10);
        Assert.Equal(fy * l * l * l / (3.0 * e * RectSection.InertiaZ.MetersToFourth), tip.Dy.Meters, 10);
        Assert.Equal(fz * l * l * l / (3.0 * e * RectSection.InertiaY.MetersToFourth), tip.Dz.Meters, 10);
        Assert.Equal(mx * l / (g * RectSection.TorsionalConstant.MetersToFourth), tip.Rx.Radians, 10);
        Assert.Equal(-fz * l * l / (2.0 * e * RectSection.InertiaY.MetersToFourth), tip.Ry.Radians, 10);
        Assert.Equal(fy * l * l / (2.0 * e * RectSection.InertiaZ.MetersToFourth), tip.Rz.Radians, 10);

        MemberStationResult root = lc.MemberResults["M1"].Stations[0];
        Assert.Equal(fx, root.AxialForce.Newtons, 4);
        Assert.Equal(-fy, root.ShearY.Newtons, 4);
        Assert.Equal(-fz, root.ShearZ.Newtons, 4);
        Assert.Equal(mx, root.Torsion.NewtonMeters, 4);
        Assert.Equal(fy * l, root.MomentZ.NewtonMeters, 4);
        Assert.Equal(-fz * l, root.MomentY.NewtonMeters, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FixedFixedBeam_SingleElementUniformLoad_RecoversExactMidspanDeflectionAndMoments(bool shearDeformation)
    {
        double l = 6.0;
        double w = -15_000.0; // -15 kN/m downward

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = shearDeformation })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S2", "N2"))
            .WithLoadCase(new LoadCase("LC1", "UDL", LoadCaseCategory.Dead))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "LC1", "M1", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        Assert.Equal(-w * l / 2.0, lc.Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal(-w * l / 2.0, lc.Reactions["N2"].Fy.Newtons, 4);
        Assert.Equal(-w * l * l / 12.0, lc.Reactions["N1"].Mz.NewtonMeters, 4);
        Assert.Equal(w * l * l / 12.0, lc.Reactions["N2"].Mz.NewtonMeters, 4);

        MemberResult mr = lc.MemberResults["M1"];
        MemberStationResult mid = mr.Stations[5]; // xi = 0.5
        Assert.Equal(0.0, mid.ShearY.Newtons, 4);
        Assert.Equal(-w * l * l / 24.0, mid.MomentZ.NewtonMeters, 4);

        double expectedMidV = (w * Math.Pow(l, 4) / (384.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth))
                            + (shearDeformation ? (w * l * l / (8.0 * Steel.ShearModulus.Pascals * RectSection.ShearAreaY.SquareMeters)) : 0.0);
        Assert.Equal(expectedMidV, mid.LocalV.Meters, 10);
    }

    [Fact]
    public void SimplySupportedBeam_TriangularLoad_MatchesClosedFormReactionsMomentsAndDeflection()
    {
        double l = 6.0;
        double w0 = -12_000.0; // 0 at N1 -> -12 kN/m at N2

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S2", "N2"))
            .WithLoadCase(new LoadCase("LC1", "Tri", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL1", "LC1", "M1", LoadDirection.GlobalY,
                DistributedLoad.Zero, DistributedLoad.FromNewtonsPerMeter(w0)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        Assert.Equal(-w0 * l / 6.0, lc.Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal(-w0 * l / 3.0, lc.Reactions["N2"].Fy.Newtons, 4);

        MemberStationResult mid = lc.MemberResults["M1"].Stations[5];
        Assert.Equal(-w0 * l * l / 16.0, mid.MomentZ.NewtonMeters, 4);

        double expectedMidV = 5.0 * w0 * Math.Pow(l, 4) / (768.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth);
        Assert.Equal(expectedMidV, mid.LocalV.Meters, 10);
    }

    [Fact]
    public void EndReleases_FullAndPartial_MatchClosedFormSolutions()
    {
        // 1. Propped cantilever via ReleaseMz at J under uniform load w
        double l = 6.0;
        double w = -10_000.0;

        StructuralModel proppedModel = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id)
            {
                ShearDeformationFlag = false,
                EndReleases = new EndReleases(ReleaseMz: true),
            })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S2", "N2"))
            .WithLoadCase(new LoadCase("LC1", "UDL", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "LC1", "M1", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)));

        LinearStaticAnalysisResult proppedRes = LinearStaticSolver.Solve(proppedModel);
        Assert.True(proppedRes.IsSuccess);
        LoadCaseResult plc = proppedRes.LoadCaseResults["LC1"];

        Assert.Equal(-5.0 / 8.0 * w * l, plc.Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal(-1.0 / 8.0 * w * l * l, plc.Reactions["N1"].Mz.NewtonMeters, 4);
        Assert.Equal(-3.0 / 8.0 * w * l, plc.Reactions["N2"].Fy.Newtons, 4);
        Assert.Equal(0.0, plc.Reactions["N2"].Mz.NewtonMeters, 4);
        Assert.Equal(0.0, plc.MemberResults["M1"].Stations[^1].MomentZ.NewtonMeters, 4);

        // Midspan deflection of propped cantilever: v(L/2) = w * L^4 / (192 * EI)
        double expectedProppedMidV = w * Math.Pow(l, 4) / (192.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth);
        Assert.Equal(expectedProppedMidV, plc.MemberResults["M1"].Stations[5].LocalV.Meters, tolerance: 1e-12);

        // 2. Cantilever with partial rotational release spring k_theta at root
        double p = -10_000.0;
        double kTheta = 5.0e7; // N*m/rad

        StructuralModel partialModel = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "Tip", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N2", fy: Force.FromNewtons(p)));

        var opts = new LinearStaticOptions
        {
            PartialReleasesByMemberId = new Dictionary<string, (PartialEndReleaseStiffnesses, PartialEndReleaseStiffnesses)>
            {
                ["M1"] = (new PartialEndReleaseStiffnesses(Krz: kTheta), PartialEndReleaseStiffnesses.None),
            },
        };

        LinearStaticAnalysisResult partialRes = LinearStaticSolver.Solve(partialModel, opts);
        Assert.True(partialRes.IsSuccess);

        double expectedTipV = (p * l * l * l / (3.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth))
                            + (p * l * l / kTheta);
        Assert.Equal(expectedTipV, partialRes.LoadCaseResults["LC1"].Displacements["N2"].Dy.Meters, 10);
    }

    [Fact]
    public void RigidOffsets_FixedFixedBeamWithMidspanPointLoad_UsesClearSpanStiffness()
    {
        double l = 6.0;
        double offset = 1.0;
        double lcSpan = l - (2.0 * offset); // 4.0 m clear span
        double p = -24_000.0;

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id)
            {
                ShearDeformationFlag = false,
                RigidOffsets = new RigidOffsets(Length.FromMeters(offset), Length.FromMeters(offset)),
            })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S2", "N2"))
            .WithLoadCase(new LoadCase("LC1", "MidPoint", LoadCaseCategory.Live))
            .WithMemberPointLoad(new MemberPointLoad("PL1", "LC1", "M1", LoadDirection.GlobalY, Force.FromNewtons(p), 0.5));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        // Nodal fixed-end moment = clear-span FEM (P*Lc/8) + rigid offset arm (a * P/2)
        double expectedNodeMoment = (-p * lcSpan / 8.0) + (offset * (-p / 2.0));
        Assert.Equal(expectedNodeMoment, lc.Reactions["N1"].Mz.NewtonMeters, 4);

        // Midspan deflection = P * Lc^3 / (192 * EI)
        double expectedMidV = p * Math.Pow(lcSpan, 3) / (192.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth);
        Assert.Equal(expectedMidV, lc.MemberResults["M1"].Stations[5].LocalV.Meters, 10);
    }

    [Fact]
    public void ThermalLoads_AxialAndBendingGradient_MatchExactAnalyticalBehavior()
    {
        double l = 5.0;
        double deltaT = 40.0; // +40 K
        double gradY = 50.0;  // +50 K/m (top hotter -> bends downward)

        // 1. Free cantilever under axial + gradient thermal load
        StructuralModel freeModel = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("T1", "Thermal", LoadCaseCategory.Thermal))
            .WithMemberThermalLoad(new MemberThermalLoad("TH1", "T1", "M1", deltaT, gradientYKelvinPerMeter: gradY));

        LinearStaticAnalysisResult freeRes = LinearStaticSolver.Solve(freeModel);
        Assert.True(freeRes.IsSuccess);
        LoadCaseResult flc = freeRes.LoadCaseResults["T1"];

        double alpha = Steel.ThermalExpansionCoefficient;
        Assert.Equal(alpha * deltaT * l, flc.Displacements["N2"].Dx.Meters, 10);
        Assert.Equal(-0.5 * alpha * gradY * l * l, flc.Displacements["N2"].Dy.Meters, 10);
        Assert.Equal(-alpha * gradY * l, flc.Displacements["N2"].Rz.Radians, 10);

        // Stress-free thermal expansion & bending: zero internal forces and reactions
        Assert.Equal(0.0, flc.Reactions["N1"].Fx.Newtons, 4);
        Assert.Equal(0.0, flc.Reactions["N1"].Mz.NewtonMeters, 4);

        // Parabolic deflection exact at every station
        foreach (MemberStationResult st in flc.MemberResults["M1"].Stations)
        {
            double x = st.Position.Meters;
            Assert.Equal(-0.5 * alpha * gradY * x * x, st.LocalV.Meters, 10);
        }

        // 2. Fully fixed bar under +deltaT: pure compression N = -E * A * alpha * deltaT
        StructuralModel fixedModel = freeModel.WithSupport(NodalSupport.Fixed("S2", "N2"));
        LinearStaticAnalysisResult fixedRes = LinearStaticSolver.Solve(fixedModel);
        Assert.True(fixedRes.IsSuccess);
        LoadCaseResult xlc = fixedRes.LoadCaseResults["T1"];

        double expectedN = -Steel.ElasticModulus.Pascals * RectSection.Area.SquareMeters * alpha * deltaT;
        Assert.Equal(expectedN, xlc.MemberResults["M1"].Stations[5].AxialForce.Newtons, 3);
    }

    [Fact]
    public void SelfWeightAndLoadCombinations_SuperposeLinearly()
    {
        double l = 6.0;
        double liveP = -10_000.0;

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id))
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S2", "N2"))
            .WithLoadCase(new LoadCase("D", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("L", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0))
            .WithMemberPointLoad(new MemberPointLoad("PL1", "L", "M1", LoadDirection.GlobalY, Force.FromNewtons(liveP), 0.5))
            .WithLoadCombination(new LoadCombination("U1", "1.2D + 1.6L", LoadCombinationType.Lrfd, [
                new LoadCaseFactor("D", 1.2),
                new LoadCaseFactor("L", 1.6),
            ]));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);

        double swPerMeter = Steel.DensityKgPerCubicMeter * RectSection.Area.SquareMeters * model.Metadata.GravityMetersPerSecondSquared;
        double expectedDeadR = 0.5 * swPerMeter * l;
        double expectedLiveR = -0.5 * liveP;

        Assert.Equal(expectedDeadR, result.LoadCaseResults["D"].Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal(expectedLiveR, result.LoadCaseResults["L"].Reactions["N1"].Fy.Newtons, 4);
        Assert.Equal((1.2 * expectedDeadR) + (1.6 * expectedLiveR), result.LoadCombinationResults["U1"].Reactions["N1"].Fy.Newtons, 4);
    }

    [Fact]
    public void RollAngle90Degrees_SwapsMajorAndMinorBendingInertia()
    {
        double l = 4.0;
        double p = -10_000.0;

        // Roll 90 degrees about local X -> global Y now aligns with local Z (bending about local Y using Iy!)
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id)
            {
                RollAngle = Angle.FromDegrees(90.0),
                ShearDeformationFlag = false,
            })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "Tip", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N2", fy: Force.FromNewtons(p)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);

        double expectedTipDy = p * l * l * l / (3.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaY.MetersToFourth);
        Assert.Equal(expectedTipDy, result.LoadCaseResults["LC1"].Displacements["N2"].Dy.Meters, 10);
    }

    [Fact]
    public void ElasticSpringSupport_RecoversExactDeflectionAndSpringReaction()
    {
        double l = 4.0;
        double p = -10_000.0;
        double kSpring = 2.0e6; // N/m

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(RectSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", Steel.Id, RectSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(new NodalSupport("S2", "N2", springKyNewtonsPerMeter: kSpring))
            .WithLoadCase(new LoadCase("LC1", "Tip", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", "N2", fy: Force.FromNewtons(p)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(model);
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        double kBeam = 3.0 * Steel.ElasticModulus.Pascals * RectSection.InertiaZ.MetersToFourth / (l * l * l);
        double expectedDy = p / (kBeam + kSpring);
        double expectedSpringR = -kSpring * expectedDy;

        Assert.Equal(expectedDy, lc.Displacements["N2"].Dy.Meters, 10);
        Assert.Equal(expectedSpringR, lc.Reactions["N2"].Fy.Newtons, 4);
        Assert.Equal(-p, lc.Reactions["N1"].Fy.Newtons + lc.Reactions["N2"].Fy.Newtons, 4);
    }
}
