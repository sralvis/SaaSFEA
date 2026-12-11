using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Elements;

public sealed class ShellElementTests
{
    private static IsotropicMaterial Steel =>
        new("MAT_STEEL", "Structural Steel", MaterialCategory.Steel, Stress.FromGigapascals(200.0), 0.3, 7850.0);

    [Theory]
    [InlineData(ShellElementType.DktTriangle3)]
    [InlineData(ShellElementType.MindlinQuad4)]
    [InlineData(ShellElementType.DkqQuad4)]
    public void LocalStiffness_IsSymmetric_AndHasZeroRigidBodyStrainEnergy(ShellElementType elementType)
    {
        StructuralNode[] nodes = elementType == ShellElementType.DktTriangle3
            ? [
                new("N1", Length.FromMeters(0.0), Length.FromMeters(0.0), Length.FromMeters(0.0)),
                new("N2", Length.FromMeters(1.5), Length.FromMeters(0.2), Length.FromMeters(0.1)),
                new("N3", Length.FromMeters(0.4), Length.FromMeters(1.2), Length.FromMeters(0.3)),
            ]
            : [
                new("N1", Length.FromMeters(0.0), Length.FromMeters(0.0), Length.FromMeters(0.0)),
                new("N2", Length.FromMeters(1.4), Length.FromMeters(0.1), Length.FromMeters(0.0)),
                new("N3", Length.FromMeters(1.2), Length.FromMeters(1.1), Length.FromMeters(0.0)),
                new("N4", Length.FromMeters(0.1), Length.FromMeters(0.9), Length.FromMeters(0.0)),
            ];

        ShellLocalFrame frame = ShellLocalFrame.Create(nodes);
        ShellConstitutiveMatrix constitutive = ShellConstitutiveMatrix.Create(Steel, 0.05);

        int nNodes = nodes.Length;
        int nDof = nNodes * 6;
        var kLocal = new double[nDof * nDof];

        if (elementType == ShellElementType.DktTriangle3)
        {
            DktTriangleShellElement.BuildLocalStiffness(frame, constitutive, ShellBehavior.Shell, 1e-3, kLocal);
        }
        else
        {
            Quad4ShellElement.BuildLocalStiffness(frame, constitutive, elementType, ShellBehavior.Shell, 1e-3, kLocal);
        }

        // 1. Symmetry check
        double maxEntry = 0.0;
        for (int i = 0; i < kLocal.Length; i++)
        {
            maxEntry = Math.Max(maxEntry, Math.Abs(kLocal[i]));
        }

        for (int r = 0; r < nDof; r++)
        {
            for (int c = r + 1; c < nDof; c++)
            {
                double diff = Math.Abs(kLocal[(r * nDof) + c] - kLocal[(c * nDof) + r]);
                Assert.True(diff <= 1e-10 * maxEntry, $"Asymmetry at ({r},{c}): diff={diff:E3}");
            }
        }

        // 2. All 6 rigid-body modes in local coordinates must produce ~0 strain energy (d^T * K * d == 0)
        // Modes: Tx, Ty, Tz, Rx (w = +y, θx = +1), Ry (w = -x, θy = +1), Rz (u = -y, v = +x, θz = +1)
        var modes = new double[6][];
        for (int m = 0; m < 6; m++)
        {
            modes[m] = new double[nDof];
        }

        for (int i = 0; i < nNodes; i++)
        {
            double x = frame.LocalX[i];
            double y = frame.LocalY[i];
            int b = i * 6;

            modes[0][b + 0] = 1.0; // Tx
            modes[1][b + 1] = 1.0; // Ty
            modes[2][b + 2] = 1.0; // Tz

            modes[3][b + 2] = y;   // Rx: w = +y, θx = +1
            modes[3][b + 3] = 1.0;

            modes[4][b + 2] = -x;  // Ry: w = -x, θy = +1
            modes[4][b + 4] = 1.0;

            modes[5][b + 0] = -y;  // Rz: u = -y, v = +x, θz = +1
            modes[5][b + 1] = x;
            modes[5][b + 5] = 1.0;
        }

        for (int m = 0; m < 6; m++)
        {
            double[] d = modes[m];
            double energy = 0.0;
            for (int r = 0; r < nDof; r++)
            {
                double kd = 0.0;
                for (int c = 0; c < nDof; c++)
                {
                    kd += kLocal[(r * nDof) + c] * d[c];
                }

                energy += d[r] * kd;
            }

            Assert.True(
                Math.Abs(energy) <= 1e-10 * maxEntry,
                $"Rigid-body mode {m} for {elementType} has non-zero strain energy {energy:E3} (maxEntry={maxEntry:E3}).");
        }
    }

    [Fact]
    public void ShellElement_GuardsRejectInvalidGeometryAndParameters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShellElement.CreateQuad4("S1", "N1", "N2", "N3", "N4", "M1", Length.Zero));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShellElement.CreateQuad4("S1", "N1", "N2", "N3", "N4", "M1", Length.FromMeters(-0.1)));

        Assert.Throws<ArgumentException>(() =>
            ShellElement.CreateTriangle3("S1", "N1", "N1", "N3", "M1", Length.FromMeters(0.1)));

        Assert.Throws<ArgumentException>(() =>
            new ShellElement("S1", ["N1", "N2", "N3"], "M1", Length.FromMeters(0.1), ShellElementType.MindlinQuad4));
    }

    [Fact]
    public void RectangularShellMesher_StitchesSlabAndWallAtSharedEdge_AndSupportsAllTrianglePatterns()
    {
        StructuralModel model = StructuralModel.Empty.WithMaterial(Steel);

        RectangularMeshResult slab = RectangularShellMesher.MeshHorizontalSlabXZ(
            model,
            originX: Length.Zero,
            originZ: Length.Zero,
            elevationY: Length.FromMeters(3.0),
            spanX: Length.FromMeters(4.0),
            spanZ: Length.FromMeters(4.0),
            divisionsX: 2,
            divisionsZ: 2,
            materialId: Steel.Id,
            thickness: Length.FromMeters(0.2),
            elementType: ShellElementType.MindlinQuad4,
            idPrefix: "SLAB");

        Assert.Equal(4, slab.ShellIds.Count);
        Assert.Equal(9, slab.Model.Nodes.Count);

        // Attach a vertical wall along z = 0 from y = 0 to y = 3: top edge shares 3 nodes with slab!
        RectangularMeshResult wall = RectangularShellMesher.MeshVerticalWallXY(
            slab.Model,
            originX: Length.Zero,
            baseElevationY: Length.Zero,
            planeZ: Length.Zero,
            widthX: Length.FromMeters(4.0),
            heightY: Length.FromMeters(3.0),
            divisionsX: 2,
            divisionsY: 2,
            materialId: Steel.Id,
            thickness: Length.FromMeters(0.25),
            elementType: ShellElementType.DktTriangle3,
            trianglePattern: TriangleSplitPattern.Alternating,
            idPrefix: "WALL");

        // 9 slab nodes + (9 - 3 shared) = 15 total nodes
        Assert.Equal(15, wall.Model.Nodes.Count);
        Assert.Equal(8, wall.ShellIds.Count); // 2x2 cells * 2 triangles

        // Verify UnionJack creates 4 triangles per cell + center node
        RectangularMeshResult uj = RectangularShellMesher.MeshHorizontalSlabXY(
            StructuralModel.Empty.WithMaterial(Steel),
            Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(2.0), Length.FromMeters(2.0),
            divisionsX: 2, divisionsY: 2,
            materialId: Steel.Id,
            thickness: Length.FromMeters(0.1),
            elementType: ShellElementType.DktTriangle3,
            trianglePattern: TriangleSplitPattern.UnionJack,
            idPrefix: "UJ");

        Assert.Equal(16, uj.ShellIds.Count); // 4 cells * 4 triangles
        Assert.Equal(13, uj.Model.Nodes.Count); // 9 grid + 4 cell centers
    }

    [Fact]
    public void ShellSelfWeight_HorizontalSlab_MatchesExactTotalWeightInSupportReactions()
    {
        double spanX = 4.0;
        double spanZ = 3.0;
        double thickness = 0.2;
        double density = 2400.0;
        double g = 9.80665;

        var concrete = new IsotropicMaterial(
            "MAT_CONC", "Concrete", MaterialCategory.Concrete,
            Stress.FromGigapascals(25.0), 0.2, density);

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithLoadCase(new LoadCase("DL", "Dead Load", LoadCaseCategory.Dead, selfWeightFactor: 1.0));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXZ(
            model,
            Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(spanX), Length.FromMeters(spanZ),
            divisionsX: 4, divisionsZ: 4,
            materialId: concrete.Id,
            thickness: Length.FromMeters(thickness),
            elementType: ShellElementType.MindlinQuad4);

        model = mesh.Model;
        foreach (string nid in mesh.PerimeterNodeIds)
        {
            model = model.WithSupport(NodalSupport.Pinned($"SUP_{nid}", nid));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        LoadCaseResult dl = analysis.LoadCaseResults["DL"];
        double totalRy = dl.Reactions.Values.Sum(r => r.Fy.Newtons);
        double expectedWeight = density * spanX * spanZ * thickness * g;

        Assert.Equal(expectedWeight, totalRy, precision: 3);
    }

    [Fact]
    public void ShellLoadCombination_RecomputesVonMisesNonlinearlyFromSuperposedStresses()
    {
        // Single quad under uniaxial X tension in LC1 and uniaxial Y tension in LC2.
        // In LC1: σx = S, σy = 0 -> VM = S.
        // In LC2: σx = 0, σy = S -> VM = S.
        // In COMBO = 1*LC1 + 1*LC2: σx = S, σy = S -> VM = sqrt(S^2 - S^2 + S^2) = S (NOT 2*S!).
        var mat = new IsotropicMaterial("M1", "Iso", MaterialCategory.Steel, Stress.FromGigapascals(200.0), 0.0, 0.0);
        double t = 0.01;
        double sigma = 100e6; // 100 MPa
        double edgeForce = sigma * t * 1.0; // 1 m edge

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(1.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(1.0), Length.FromMeters(1.0), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.Zero, Length.FromMeters(1.0), Length.Zero))
            .WithShell(ShellElement.CreateQuad4("S1", "N1", "N2", "N3", "N4", mat.Id, Length.FromMeters(t), ShellElementType.MindlinQuad4))
            .WithSupport(new NodalSupport("SUP1", "N1", restrainDx: true, restrainDy: true, restrainDz: true, restrainRx: true, restrainRy: true))
            .WithSupport(new NodalSupport("SUP2", "N2", restrainDy: true, restrainDz: true, restrainRx: true, restrainRy: true))
            .WithSupport(new NodalSupport("SUP4", "N4", restrainDx: true, restrainDz: true, restrainRx: true, restrainRy: true))
            .WithSupport(new NodalSupport("SUP3", "N3", restrainDz: true, restrainRx: true, restrainRy: true))
            .WithLoadCase(new LoadCase("LC1", "X Tension", LoadCaseCategory.Live))
            .WithLoadCase(new LoadCase("LC2", "Y Tension", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("FX2", "LC1", "N2", fx: Force.FromNewtons(0.5 * edgeForce)))
            .WithNodalLoad(new NodalLoad("FX3", "LC1", "N3", fx: Force.FromNewtons(0.5 * edgeForce)))
            .WithNodalLoad(new NodalLoad("FY3", "LC2", "N3", fy: Force.FromNewtons(0.5 * edgeForce)))
            .WithNodalLoad(new NodalLoad("FY4", "LC2", "N4", fy: Force.FromNewtons(0.5 * edgeForce)))
            .WithLoadCombination(new LoadCombination("C1", "Biaxial", LoadCombinationType.Service, [new("LC1", 1.0), new("LC2", 1.0)]));

        LinearStaticAnalysisResult res = LinearStaticSolver.Solve(model);
        Assert.True(res.IsSuccess);

        ShellStressPoint comboCentroid = res.LoadCombinationResults["C1"].ShellResults["S1"].Centroid;
        Assert.InRange(Math.Abs(comboCentroid.SigmaXxMid.ToMegapascals() - 100.0), 0.0, 1e-6);
        Assert.InRange(Math.Abs(comboCentroid.SigmaYyMid.ToMegapascals() - 100.0), 0.0, 1e-6);
        Assert.InRange(Math.Abs(comboCentroid.VonMisesMid.ToMegapascals() - 100.0), 0.0, 1e-6);
    }
}
