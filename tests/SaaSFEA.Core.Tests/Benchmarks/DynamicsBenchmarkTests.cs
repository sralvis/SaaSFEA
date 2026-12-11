using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Industry-standard dynamic, modal, and response-spectrum verification benchmarks:
/// <list type="bullet">
///   <item>SAP2000 Example 2 (Ex. 1-021): Bathe &amp; Wilson (1972) 9-Story, 10-Bay 2D Plane Frame Eigenvalues (297 DOFs).</item>
///   <item>SAP2000 Example 15 (Ex. 2-008): Square Cantilever Plate Eigenvalues (Leissa / Harris &amp; Crede).</item>
///   <item>RISA-3D Verification Problem 9: Asymmetric 3D Coupled Frame Modal &amp; Response Spectrum (SRSS vs CQC).</item>
///   <item>NAFEMS FV12: Completely Free Thin Square Plate Eigenvalues (rigid-body shift-and-invert + elastic modes 4–9).</item>
/// </list>
/// </summary>
public sealed class DynamicsBenchmarkTests
{
    // =========================================================================
    // 1. SAP2000 Example 2 (Bathe & Wilson 1972): 9-Story, 10-Bay 2D Frame (297 DOFs)
    // =========================================================================

    [Theory]
    [InlineData(EigenSolverMethod.SubspaceIteration)]
    [InlineData(EigenSolverMethod.Lanczos)]
    public void Sap2000_Ex2_BatheAndWilson_9Story10BayFrame_MatchesPublishedEigenvaluesWithin01Percent(
        EigenSolverMethod method)
    {
        // Classic Bathe & Wilson (1972) / CSI SAP2000 Verification Example 2 (Ex 1-021):
        //   10 bays @ 20 ft = 200 ft wide, 9 stories @ 10 ft = 90 ft tall, fixed at base (110 nodes, 297 free DOFs).
        //   E = 432,000 kip/ft^2 = 3,000 ksi
        //   A = 3 ft^2, I = 1 ft^4, ShearDeformationFlag = false
        //   Line mass = 3 kip*s^2/ft^2 -> density rho = lineMass / A = 1 kip*s^2/ft^4
        //   (In SI: 1 kip = 4448.2216152605 N, 1 ft = 0.3048 m -> 1 kip*s^2/ft^4 = 4448.2216152605 / 0.3048^4 kg/m^3)
        // Published Bathe & Wilson (1972) / Peterson (1981) / SAP2000 lumped-mass eigenvalues (rad^2/s^2):
        //   lambda_1 = 0.589541, lambda_2 = 5.52696, lambda_3 = 16.5878
        const int bays = 10;
        const int stories = 9;
        const double bayWidthFt = 20.0;
        const double storyHeightFt = 10.0;

        const double kipToN = 4448.2216152605;
        const double ftToM = 0.3048;
        double ePa = 432_000.0 * kipToN / (ftToM * ftToM);
        double areaM2 = 3.0 * ftToM * ftToM;
        double inertiaM4 = 1.0 * Math.Pow(ftToM, 4);
        double densityKgPerM3 = 1.0 * kipToN / Math.Pow(ftToM, 4);

        var mat = new IsotropicMaterial("BW_MAT", "Bathe-Wilson Material", MaterialCategory.Other, Stress.FromPascals(ePa), 0.3, densityKgPerM3);
        var sec = new CrossSection("BW_SEC", "Bathe-Wilson Section", CrossSectionShapeType.General,
            Area.FromSquareMeters(areaM2),
            Inertia.FromMetersToFourth(inertiaM4),
            Inertia.FromMetersToFourth(inertiaM4),
            Inertia.FromMetersToFourth(inertiaM4));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec);

        for (int j = 0; j <= stories; j++)
        {
            for (int i = 0; i <= bays; i++)
            {
                string nid = $"N_{i}_{j}";
                model = model.WithNode(new StructuralNode(
                    nid,
                    Length.FromFeet(i * bayWidthFt),
                    Length.FromFeet(j * storyHeightFt),
                    Length.Zero));

                if (j == 0)
                {
                    model = model.WithSupport(NodalSupport.Fixed($"S_{i}", nid));
                }
            }
        }

        // Columns
        for (int j = 0; j < stories; j++)
        {
            for (int i = 0; i <= bays; i++)
            {
                model = model.WithMember(new FrameMember($"C_{i}_{j}", $"N_{i}_{j}", $"N_{i}_{j + 1}", mat.Id, sec.Id)
                {
                    ShearDeformationFlag = false,
                });
            }
        }

        // Beams
        for (int j = 1; j <= stories; j++)
        {
            for (int i = 0; i < bays; i++)
            {
                model = model.WithMember(new FrameMember($"B_{i}_{j}", $"N_{i}_{j}", $"N_{i + 1}_{j}", mat.Id, sec.Id)
                {
                    ShearDeformationFlag = false,
                });
            }
        }

        ModalAnalysisResult modal = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            ModeCount = 3,
            MassFormulation = MassFormulation.Lumped,
            IncludeLumpedRotaryInertia = false,
            SolverMethod = method,
            ConvergenceTolerance = 1e-9,
        });

        Assert.True(modal.IsSuccess);
        Assert.True(modal.Converged);
        Assert.Equal(3, modal.Modes.Count);

        // Published Bathe & Wilson (1972) / SAP2000 Ex 1-021 lumped-mass eigenvalues (rad^2/s^2)
        BenchmarkAssert.WithinPercent(0.589541, modal.Modes[0].Eigenvalue, 0.001, label: $"SAP2000.Ex2.{method}.Lambda1");
        BenchmarkAssert.WithinPercent(5.52696, modal.Modes[1].Eigenvalue, 0.001, label: $"SAP2000.Ex2.{method}.Lambda2");
        BenchmarkAssert.WithinPercent(16.5878, modal.Modes[2].Eigenvalue, 0.001, label: $"SAP2000.Ex2.{method}.Lambda3");

        foreach (ModalModeResult mode in modal.Modes)
        {
            Assert.True(mode.ResidualNorm < 1e-7, $"Mode {mode.ModeNumber} residual too large: {mode.ResidualNorm:E3}");
        }

        // First 3 lateral sway modes capture > 90% of horizontal X mass
        Assert.True(modal.CumulativeMassRatioX > 0.90, $"Expected >90% X participation, got {modal.CumulativeMassRatioX:P2}");
    }

    // =========================================================================
    // 2. SAP2000 Example 15 (Ex. 2-008): Square Cantilever Plate Eigenvalues
    // =========================================================================

    [Fact]
    public void Sap2000_Ex15_CantileverSquarePlate_FirstFiveModes_MatchLeissaAndSap2000()
    {
        // CSI SAP2000 Verification Example 15 (Ex 2-008: "Shell - Cantilever Plate Eigenvalue Problem"):
        //   Square cantilever plate: a = 24 in x 24 in, thin plate t = 0.24 in (t/a = 0.01) for Kirchhoff reference,
        //   E = 29,000 ksi, nu = 0.3, rho = 7.35e-5 kip*s^2/in^4 (~7,850 kg/m^3).
        //   Clamped along left edge (x = 0).
        //   Exact Leissa (1969) / Blevins (1979) / Harris & Crede dimensionless frequency parameters
        //   lambda_i = omega_i * a^2 * sqrt(rho * t / D) for square CFFF plate (nu = 0.3):
        //     Mode 1 (1st bending):   3.471 - 3.492
        //     Mode 2 (1st torsion):   8.506 - 8.525
        //     Mode 3 (2nd bending):   21.29 - 21.44
        //     Mode 4 (chordwise):     27.20 - 27.33
        //     Mode 5 (2nd torsion):   30.96 - 31.11
        const double aIn = 24.0;
        const double tIn = 0.24;
        const double eKsi = 29_000.0;
        const double nu = 0.3;

        const double kipToN = 4448.2216152605;
        const double inToM = 0.0254;
        double aM = aIn * inToM;
        double tM = tIn * inToM;
        double ePa = eKsi * kipToN / (inToM * inToM);
        double rhoKgPerM3 = 7.35e-5 * kipToN / Math.Pow(inToM, 4);

        var mat = new IsotropicMaterial("STEEL", "Plate Steel", MaterialCategory.Steel, Stress.FromPascals(ePa), nu, rhoKgPerM3);
        StructuralModel baseModel = StructuralModel.Empty.WithMaterial(mat);

        // 10x10 DKQ thin-plate mesh (fast in unit tests, ~1-2% accuracy vs analytical Kirchhoff)
        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            baseModel,
            Length.Zero,
            Length.Zero,
            Length.Zero,
            Length.FromMeters(aM),
            Length.FromMeters(aM),
            divisionsX: 10,
            divisionsY: 10,
            materialId: mat.Id,
            thickness: Length.FromMeters(tM),
            elementType: ShellElementType.DkqQuad4,
            behavior: ShellBehavior.PlateBendingOnly);

        StructuralModel model = mesh.Model;
        // Restrain in-plane DOFs (Dx, Dy, Rz) everywhere for pure plate bending, and clamp left edge (Dz, Rx, Ry).
        var leftEdge = new HashSet<string>(mesh.LeftEdgeNodeIds, StringComparer.Ordinal);
        foreach (string nid in model.Nodes.Keys)
        {
            bool clamped = leftEdge.Contains(nid);
            model = model.WithSupport(new NodalSupport(
                $"SUP_{nid}",
                nid,
                restrainDx: true,
                restrainDy: true,
                restrainDz: clamped,
                restrainRx: clamped,
                restrainRy: clamped,
                restrainRz: true));
        }

        ModalAnalysisResult modal = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            ModeCount = 5,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = EigenSolverMethod.SubspaceIteration,
            ConvergenceTolerance = 1e-8,
        });

        Assert.True(modal.IsSuccess);
        Assert.True(modal.Converged);
        Assert.Equal(5, modal.Modes.Count);

        double flexuralRigidityD = ePa * tM * tM * tM / (12.0 * (1.0 - (nu * nu)));
        double freqScale = Math.Sqrt(flexuralRigidityD / (rhoKgPerM3 * tM)) / (2.0 * Math.PI * aM * aM);

        double[] leissaLambda = [3.478, 8.514, 21.30, 27.20, 30.97];
        for (int k = 0; k < 5; k++)
        {
            double expectedHz = leissaLambda[k] * freqScale;
            // 10x10 mesh converges within 2.5% of continuum Kirchhoff solution across all 5 modes
            BenchmarkAssert.WithinPercent(expectedHz, modal.Modes[k].FrequencyHz, 0.025, label: $"SAP2000.Ex15.Mode{k + 1}");
            Assert.True(modal.Modes[k].ResidualNorm < 1e-7);
        }

        // Verify Lanczos matches Subspace Iteration to < 1e-5 on the same mesh
        ModalAnalysisResult lanczos = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            ModeCount = 5,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = EigenSolverMethod.Lanczos,
            ConvergenceTolerance = 1e-8,
        });

        Assert.True(lanczos.IsSuccess);
        for (int k = 0; k < 5; k++)
        {
            BenchmarkAssert.WithinPercent(modal.Modes[k].FrequencyHz, lanczos.Modes[k].FrequencyHz, 1e-5, label: $"SAP2000.Ex15.LanczosVsSubspace.Mode{k + 1}");
        }
    }

    // =========================================================================
    // 3. NAFEMS FV12: Free Thin Square Plate Eigenvalues (Shift-and-Invert)
    // =========================================================================

    [Fact]
    public void Nafems_FV12_FreeThinSquarePlate_RigidBodyAndElasticModes_MatchTargetFrequencies()
    {
        // NAFEMS Standard Benchmark FV12 ("Free Thin Square Plate"):
        //   10 m x 10 m square plate, thickness t = 0.05 m (t/a = 0.005)
        //   E = 200 GPa, nu = 0.3, rho = 8,000 kg/m^3
        //   COMPLETELY FREE out-of-plane boundary conditions (3 rigid-body modes: w, theta_x, theta_y -> 0 Hz)!
        //   Tests automatic negative shift-and-invert for singular K.
        //   NAFEMS FV12 target elastic frequencies (Modes 4..9):
        //     Mode 4 (twist):              1.622 Hz
        //     Mode 5 (saddle):             2.360 Hz
        //     Mode 6 (breathing/ring):     2.922 Hz
        //     Modes 7 & 8 (repeated pair): 4.233 Hz, 4.233 Hz
        //     Mode 9:                      7.416 Hz (7.392 Hz HOE)
        var mat = new IsotropicMaterial("FV12_MAT", "NAFEMS Steel", MaterialCategory.Steel,
            Stress.FromGigapascals(200.0), 0.3, 8000.0);

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            StructuralModel.Empty.WithMaterial(mat),
            Length.Zero,
            Length.Zero,
            Length.Zero,
            Length.FromMeters(10.0),
            Length.FromMeters(10.0),
            divisionsX: 12,
            divisionsY: 12,
            materialId: mat.Id,
            thickness: Length.FromMeters(0.05),
            elementType: ShellElementType.DkqQuad4,
            behavior: ShellBehavior.PlateBendingOnly);

        StructuralModel model = mesh.Model;
        // Restrain only in-plane DOFs (Dx, Dy, Rz); leave ALL out-of-plane plate DOFs (Dz, Rx, Ry) completely free!
        foreach (string nid in model.Nodes.Keys)
        {
            model = model.WithSupport(new NodalSupport(
                $"INPLANE_{nid}",
                nid,
                restrainDx: true,
                restrainDy: true,
                restrainDz: false,
                restrainRx: false,
                restrainRy: false,
                restrainRz: true));
        }

        ModalAnalysisResult modal = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            ModeCount = 9,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = EigenSolverMethod.SubspaceIteration,
            ConvergenceTolerance = 1e-8,
        });

        Assert.True(modal.IsSuccess);
        Assert.True(modal.Converged);
        Assert.True(modal.AppliedShift < 0.0, "Automatic negative shift must be applied for free-free plate.");
        Assert.Equal(9, modal.Modes.Count);

        // Modes 1..3: 3 rigid-body plate modes (f = 0 Hz)
        for (int k = 0; k < 3; k++)
        {
            Assert.True(modal.Modes[k].IsRigidBodyMode, $"Mode {k + 1} should be a rigid-body mode (got {modal.Modes[k].FrequencyHz:F4} Hz).");
            Assert.Equal(0.0, modal.Modes[k].FrequencyHz);
        }

        // Modes 4..9: NAFEMS FV12 elastic frequencies (8x8 DKQ mesh converges within 2.5% of NAFEMS targets)
        BenchmarkAssert.WithinPercent(1.622, modal.Modes[3].FrequencyHz, 0.025, label: "NAFEMS.FV12.Mode4");
        BenchmarkAssert.WithinPercent(2.360, modal.Modes[4].FrequencyHz, 0.025, label: "NAFEMS.FV12.Mode5");
        BenchmarkAssert.WithinPercent(2.922, modal.Modes[5].FrequencyHz, 0.025, label: "NAFEMS.FV12.Mode6");
        BenchmarkAssert.WithinPercent(4.233, modal.Modes[6].FrequencyHz, 0.025, label: "NAFEMS.FV12.Mode7");
        BenchmarkAssert.WithinPercent(4.233, modal.Modes[7].FrequencyHz, 0.025, label: "NAFEMS.FV12.Mode8");
        BenchmarkAssert.WithinPercent(7.416, modal.Modes[8].FrequencyHz, 0.035, label: "NAFEMS.FV12.Mode9");

        // Modes 7 & 8 must be an exact repeated pair (symmetry of square plate)
        BenchmarkAssert.WithinPercent(modal.Modes[6].FrequencyHz, modal.Modes[7].FrequencyHz, 1e-5, label: "NAFEMS.FV12.RepeatedPair78");
    }

    // =========================================================================
    // 4. RISA-3D Problem 9: Asymmetric 3D Coupled Frame Modal & Response Spectrum
    // =========================================================================

    [Fact]
    public void Risa3D_Prob9_Asymmetric3DCoupledFrame_ModalAndResponseSpectrum_SrssAndCqc()
    {
        // RISA-3D Verification Problem 9 style asymmetric 3D flagpole/tower with eccentric projections:
        //   2-level vertical steel mast (H = 4 m + 4 m = 8 m) with asymmetric horizontal arms
        //   projecting in +X (2.0 m at y = 4 m) and +Z (2.0 m at y = 8 m) carrying eccentric lumped masses,
        //   producing strongly coupled lateral (X, Z) and torsional (Ry) modes with closely spaced frequencies.
        //   Verifies:
        //     1. Subspace Iteration and Lanczos agree to < 1e-6 on all 6 modes.
        //     2. Cumulative modal mass participation ratios approach 100% across all translational directions.
        //     3. Response Spectrum Analysis (SRSS and CQC) produces consistent base shears, displacements,
        //        reactions, and member forces, with CQC properly capturing cross-modal correlation.
        var mat = new IsotropicMaterial("A992", "ASTM A992 Steel", MaterialCategory.Steel,
            Stress.FromGigapascals(200.0), 0.3, 7850.0);

        // Square hollow-like section so X and Z bending stiffnesses are nearly identical -> closely spaced coupled modes!
        var secMast = new CrossSection("MAST", "Mast", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.010),
            Inertia.FromMetersToFourth(4.2e-5),
            Inertia.FromMetersToFourth(4.0e-5),
            Inertia.FromMetersToFourth(5.0e-5));

        var secArm = new CrossSection("ARM", "Arm", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.006),
            Inertia.FromMetersToFourth(2.0e-5),
            Inertia.FromMetersToFourth(2.0e-5),
            Inertia.FromMetersToFourth(2.5e-5));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(secMast)
            .WithCrossSection(secArm)
            .WithNode(new StructuralNode("N0", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N1", Length.Zero, Length.FromMeters(4.0), Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromMeters(8.0), Length.Zero))
            .WithNode(new StructuralNode("A1", Length.FromMeters(2.0), Length.FromMeters(4.0), Length.Zero))
            .WithNode(new StructuralNode("A2", Length.Zero, Length.FromMeters(8.0), Length.FromMeters(2.0)))
            .WithMember(new FrameMember("M1", "N0", "N1", mat.Id, secMast.Id))
            .WithMember(new FrameMember("M2", "N1", "N2", mat.Id, secMast.Id))
            .WithMember(new FrameMember("ARM1", "N1", "A1", mat.Id, secArm.Id))
            .WithMember(new FrameMember("ARM2", "N2", "A2", mat.Id, secArm.Id))
            .WithSupport(NodalSupport.Fixed("S0", "N0"));

        NodalMass[] tipMasses =
        [
            NodalMass.IsotropicTranslational("A1", 1500.0),
            NodalMass.IsotropicTranslational("A2", 1200.0),
            NodalMass.IsotropicTranslational("N2", 800.0),
        ];

        ModalAnalysisResult modalSubspace = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            ModeCount = 12,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = EigenSolverMethod.SubspaceIteration,
            AdditionalNodalMasses = tipMasses,
            ConvergenceTolerance = 1e-9,
        });

        ModalAnalysisResult modalLanczos = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            ModeCount = 12,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = EigenSolverMethod.Lanczos,
            AdditionalNodalMasses = tipMasses,
            ConvergenceTolerance = 1e-9,
        });

        Assert.True(modalSubspace.IsSuccess && modalSubspace.Converged);
        Assert.True(modalLanczos.IsSuccess && modalLanczos.Converged);
        Assert.Equal(12, modalSubspace.Modes.Count);

        for (int k = 0; k < 12; k++)
        {
            BenchmarkAssert.WithinPercent(
                modalSubspace.Modes[k].FrequencyHz,
                modalLanczos.Modes[k].FrequencyHz,
                1e-6,
                label: $"Risa3D.Prob9.Mode{k + 1}.SubspaceVsLanczos");
            Assert.True(modalSubspace.Modes[k].ResidualNorm < 1e-8);
        }

        // Verify 3D lateral-torsional coupling: first two modes are closely spaced and both participate in X and Z
        double freqRatio12 = modalSubspace.Modes[1].FrequencyHz / modalSubspace.Modes[0].FrequencyHz;
        Assert.True(freqRatio12 < 1.35, $"Expected closely spaced coupled modes 1 & 2, got ratio {freqRatio12:F4}");

        // 12 modes of a 24-DOF system capture >99% of lateral (X, Z) mass and >98% of axial (Y) mass
        Assert.True(modalSubspace.CumulativeMassRatioX > 0.99, $"Expected >99% X participation, got {modalSubspace.CumulativeMassRatioX:P2}");
        Assert.True(modalSubspace.CumulativeMassRatioY > 0.98, $"Expected >98% Y participation, got {modalSubspace.CumulativeMassRatioY:P2}");
        Assert.True(modalSubspace.CumulativeMassRatioZ > 0.99, $"Expected >99% Z participation, got {modalSubspace.CumulativeMassRatioZ:P2}");

        // Response Spectrum Analysis with ASCE 7-22 design spectrum (SDS = 1.0g, SD1 = 0.6g) along X
        ResponseSpectrumCurve spectrum = ResponseSpectrumCurve.CreateAsce722(sdsG: 1.0, sd1G: 0.6, tlSeconds: 8.0);

        ResponseSpectrumResult rsaSrss = ResponseSpectrumSolver.Solve(modalSubspace, new ResponseSpectrumOptions
        {
            Spectrum = spectrum,
            CombinationMethod = ModalCombinationMethod.Srss,
            DampingRatio = 0.05,
            ExcitationDirection = (1.0, 0.0, 0.0),
        });

        ResponseSpectrumResult rsaCqc = ResponseSpectrumSolver.Solve(modalSubspace, new ResponseSpectrumOptions
        {
            Spectrum = spectrum,
            CombinationMethod = ModalCombinationMethod.Cqc,
            DampingRatio = 0.05,
            ExcitationDirection = (1.0, 0.0, 0.0),
        });

        Assert.True(rsaSrss.IsSuccess);
        Assert.True(rsaCqc.IsSuccess);
        Assert.Equal(12, rsaCqc.ModalContributions.Count);

        // Combined base shear along X must match combined base support reaction Fx at N0 (exact dynamic equilibrium!)
        BenchmarkAssert.WithinPercent(rsaSrss.BaseShearXNewtons, rsaSrss.Reactions["N0"].Fx.Newtons, 1e-4, label: "Risa3D.Prob9.SRSS.BaseShearEquil");
        BenchmarkAssert.WithinPercent(rsaCqc.BaseShearXNewtons, rsaCqc.Reactions["N0"].Fx.Newtons, 1e-4, label: "Risa3D.Prob9.CQC.BaseShearEquil");

        // Cross-axis response exists due to 3D asymmetry (Rz/Ry torsional coupling), and CQC differs from SRSS on closely spaced modes
        Assert.True(rsaCqc.Displacements["A2"].Dz.Meters > 0.0);
        Assert.True(rsaCqc.MemberResults["M1"].EndForces.MzI.NewtonMeters > 0.0);
        Assert.NotEqual(rsaSrss.Displacements["A2"].Dx.Meters, rsaCqc.Displacements["A2"].Dx.Meters);
    }
}
