using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Solvers;

/// <summary>
/// Unit and closed-form analytical verification tests for consistent/lumped mass matrix assembly,
/// Subspace Iteration and Lanczos generalized eigensolvers, Modal Analysis, Response Spectrum (SRSS/CQC),
/// and Linear Buckling analysis.
/// </summary>
public sealed class DynamicsSolverTests
{
    // =========================================================================
    // 1. Element Mass Matrix Properties (Symmetry, Total Mass Conservation)
    // =========================================================================

    [Theory]
    [InlineData(MassFormulation.Consistent)]
    [InlineData(MassFormulation.Lumped)]
    public void MassMatrixAssembly_FrameAndTruss_IsSymmetricAndConservesTotalMass(MassFormulation formulation)
    {
        const double rho = 7850.0;
        const double area = 0.012;
        const double iy = 1.5e-4;
        const double iz = 2.8e-4;
        const double len = 4.5;
        double expectedMass = rho * area * len;

        var mFrame = new double[144];
        MassMatrixAssembly.BuildLocalFrameMass3D(rho, area, iy, iz, len, formulation, mFrame, includeLumpedRotaryInertia: true);
        AssertSymmetric(mFrame, 12);

        // Rigid-body unit translation in X, Y, Z must integrate to exact total mass rho * A * L
        for (int axis = 0; axis < 3; axis++)
        {
            var r = new double[12];
            r[axis] = 1.0;
            r[6 + axis] = 1.0;
            double mAxis = QuadraticForm(mFrame, 12, r);
            BenchmarkAssert.WithinPercent(expectedMass, mAxis, 1e-10, label: $"Frame.{formulation}.Axis{axis}");
        }

        var mTruss = new double[144];
        MassMatrixAssembly.BuildLocalTrussMass3D(rho, area, len, formulation, mTruss);
        AssertSymmetric(mTruss, 12);
        for (int axis = 0; axis < 3; axis++)
        {
            var r = new double[12];
            r[axis] = 1.0;
            r[6 + axis] = 1.0;
            double mAxis = QuadraticForm(mTruss, 12, r);
            BenchmarkAssert.WithinPercent(expectedMass, mAxis, 1e-10, label: $"Truss.{formulation}.Axis{axis}");
        }
    }

    [Theory]
    [InlineData(MassFormulation.Consistent)]
    [InlineData(MassFormulation.Lumped)]
    public void MassMatrixAssembly_TriangleAndQuadShells_IsSymmetricAndConservesTotalMass(MassFormulation formulation)
    {
        const double rho = 2500.0;
        const double t = 0.20;

        var triNodes = new[]
        {
            new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero),
            new StructuralNode("N2", Length.FromMeters(3.0), Length.Zero, Length.Zero),
            new StructuralNode("N3", Length.FromMeters(1.0), Length.FromMeters(2.0), Length.Zero),
        };
        ShellLocalFrame triFrame = ShellLocalFrame.Create(triNodes);
        double expectedTriMass = rho * t * triFrame.AreaSquareMeters;

        var mTri = new double[18 * 18];
        MassMatrixAssembly.BuildLocalShellMass(triFrame, rho, t, formulation, mTri, includeLumpedRotaryInertia: true);
        AssertSymmetric(mTri, 18);

        for (int axis = 0; axis < 3; axis++)
        {
            var r = new double[18];
            for (int n = 0; n < 3; n++) r[(n * 6) + axis] = 1.0;
            BenchmarkAssert.WithinPercent(expectedTriMass, QuadraticForm(mTri, 18, r), 1e-10, label: $"Tri.{formulation}.Axis{axis}");
        }

        // Distorted quadrilateral to verify area-weighted lumped & Gauss consistent mass conservation
        var quadNodes = new[]
        {
            new StructuralNode("Q1", Length.Zero, Length.Zero, Length.Zero),
            new StructuralNode("Q2", Length.FromMeters(2.4), Length.FromMeters(0.2), Length.Zero),
            new StructuralNode("Q3", Length.FromMeters(2.0), Length.FromMeters(1.8), Length.Zero),
            new StructuralNode("Q4", Length.FromMeters(-0.2), Length.FromMeters(1.5), Length.Zero),
        };
        ShellLocalFrame quadFrame = ShellLocalFrame.Create(quadNodes);
        double expectedQuadMass = rho * t * quadFrame.AreaSquareMeters;

        var mQuad = new double[24 * 24];
        MassMatrixAssembly.BuildLocalShellMass(quadFrame, rho, t, formulation, mQuad, includeLumpedRotaryInertia: true);
        AssertSymmetric(mQuad, 24);

        for (int axis = 0; axis < 3; axis++)
        {
            var r = new double[24];
            for (int n = 0; n < 4; n++) r[(n * 6) + axis] = 1.0;
            BenchmarkAssert.WithinPercent(expectedQuadMass, QuadraticForm(mQuad, 24, r), 1e-10, label: $"Quad.{formulation}.Axis{axis}");
        }
    }

    // =========================================================================
    // 2. SDOF Oscillator: Exact Frequency, 100% Mass Participation, Exact RSA
    // =========================================================================

    [Theory]
    [InlineData(EigenSolverMethod.SubspaceIteration)]
    [InlineData(EigenSolverMethod.Lanczos)]
    public void SdofCantilever_ExactFrequencyMassParticipationAndResponseSpectrum(EigenSolverMethod method)
    {
        // Massless cantilever column (density = 0) with lumped tip mass m = 10,000 kg at top node N2.
        // Restrain axial & rotational tip DOFs (shear-building SDOF: k = 12*E*Iz / L^3, omega = sqrt(k/m)).
        const double e = 200e9;
        const double iz = 5.0e-5;
        const double h = 4.0;
        const double massKg = 10_000.0;
        double kLateral = 12.0 * e * iz / (h * h * h);
        double expectedOmega = Math.Sqrt(kLateral / massKg);
        double expectedFreqHz = expectedOmega / (2.0 * Math.PI);
        double expectedPeriod = 1.0 / expectedFreqHz;

        var mat = new IsotropicMaterial("M", "Massless Steel", MaterialCategory.Steel, Stress.FromPascals(e), 0.3, 0.0);
        var sec = new CrossSection("S", "Col", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.02),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromMeters(h), Length.Zero))
            .WithMember(new FrameMember("C1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(new NodalSupport("S2", "N2", restrainDy: true, restrainRz: true));

        ModalAnalysisResult modal = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            ModeCount = 1,
            SolverMethod = method,
            IncludeElementSelfMass = false,
            AdditionalNodalMasses = [new NodalMass("N2", massXKg: massKg)],
        });

        Assert.True(modal.IsSuccess);
        Assert.True(modal.Converged);
        Assert.Single(modal.Modes);

        ModalModeResult m1 = modal.Modes[0];
        BenchmarkAssert.WithinPercent(expectedOmega, m1.CircularFrequencyRadPerSec, 1e-6, label: $"{method}.Omega");
        BenchmarkAssert.WithinPercent(expectedFreqHz, m1.FrequencyHz, 1e-6, label: $"{method}.Freq");
        BenchmarkAssert.WithinPercent(expectedPeriod, m1.PeriodSeconds, 1e-6, label: $"{method}.Period");
        BenchmarkAssert.WithinPercent(1.0, m1.MassParticipationRatioX, 1e-6, label: $"{method}.RatioX");
        BenchmarkAssert.WithinPercent(massKg, m1.EffectiveModalMassXKg, 1e-6, label: $"{method}.EffMassX");
        Assert.True(m1.ResidualNorm < 1e-10);

        // Response Spectrum with constant Sa = 0.5 g along global X:
        // Exact SDOF displacement u = Sa / omega^2, exact base shear Vb = m * Sa.
        const double saG = 0.5;
        double saMps2 = saG * model.Metadata.GravityMetersPerSecondSquared;
        double expectedDisp = saMps2 / (expectedOmega * expectedOmega);
        double expectedBaseShear = massKg * saMps2;

        ResponseSpectrumResult rsa = ResponseSpectrumSolver.Solve(modal, new ResponseSpectrumOptions
        {
            Spectrum = ResponseSpectrumCurve.CreateConstant(saG),
            CombinationMethod = ModalCombinationMethod.Cqc,
            DampingRatio = 0.05,
            ExcitationDirection = (1.0, 0.0, 0.0),
        });

        Assert.True(rsa.IsSuccess);
        BenchmarkAssert.WithinPercent(expectedDisp, rsa.Displacements["N2"].Dx.Meters, 1e-6, label: $"{method}.RsaDisp");
        BenchmarkAssert.WithinPercent(expectedBaseShear, rsa.BaseShearXNewtons, 1e-6, label: $"{method}.RsaBaseShear");
        BenchmarkAssert.WithinPercent(expectedBaseShear, rsa.Reactions["N1"].Fx.Newtons, 1e-6, label: $"{method}.RsaReactFx");
    }

    // =========================================================================
    // 3. Uniform Euler-Bernoulli Cantilever Beam: Closed-Form Modes 1..3
    // =========================================================================

    [Theory]
    [InlineData(EigenSolverMethod.SubspaceIteration)]
    [InlineData(EigenSolverMethod.Lanczos)]
    public void UniformCantileverBeam_ConsistentMass_MatchesClosedFormModes1To3(EigenSolverMethod method)
    {
        // Uniform Euler-Bernoulli cantilever beam discretized with 16 elements:
        // Exact beta_n * L roots of cos(beta*L)*cosh(beta*L) + 1 = 0:
        //   beta1*L = 1.87510407, beta2*L = 4.69409113, beta3*L = 7.85475744
        //   f_n = (beta_n * L)^2 / (2 * pi * L^2) * sqrt(E * Iz / (rho * A))
        const double l = 6.0;
        const int nElem = 16;
        const double e = 200e9;
        const double rho = 7850.0;
        const double b = 0.1;
        const double h = 0.2;
        double area = b * h;
        double iz = b * h * h * h / 12.0;
        double iy = h * b * b * b / 12.0;

        var mat = new IsotropicMaterial("ST", "Steel", MaterialCategory.Steel, Stress.FromPascals(e), 0.3, rho);
        var sec = new CrossSection("RECT", "Rect", CrossSectionShapeType.General,
            Area.FromSquareMeters(area),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iy + iz));

        StructuralModel model = StructuralModel.Empty.WithMaterial(mat).WithCrossSection(sec);
        for (int i = 0; i <= nElem; i++)
        {
            model = model.WithNode(new StructuralNode($"N{i}", Length.FromMeters(l * i / nElem), Length.Zero, Length.Zero));
        }

        for (int i = 0; i < nElem; i++)
        {
            model = model.WithMember(new FrameMember($"M{i}", $"N{i}", $"N{i + 1}", mat.Id, sec.Id) { ShearDeformationFlag = false });
        }

        model = model.WithSupport(NodalSupport.Fixed("S0", "N0"));

        ModalAnalysisResult modal = ModalAnalysisSolver.Solve(model, new ModalAnalysisOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            ModeCount = 4,
            MassFormulation = MassFormulation.Consistent,
            SolverMethod = method,
        });

        Assert.True(modal.IsSuccess);
        Assert.True(modal.Converged);

        double factor = Math.Sqrt(e * iz / (rho * area)) / (2.0 * Math.PI * l * l);
        double[] betaL = [1.87510407, 4.69409113, 7.85475744];

        for (int k = 0; k < 3; k++)
        {
            double expectedHz = betaL[k] * betaL[k] * factor;
            BenchmarkAssert.WithinPercent(expectedHz, modal.Modes[k].FrequencyHz, 0.002, label: $"Cantilever.{method}.Mode{k + 1}");
            Assert.True(modal.Modes[k].ResidualNorm < 1e-8);
        }

        // First 4 modes capture > 90% of vertical (Y) mass (exact continuum 4-mode sum is ~89.9% of total mass)
        Assert.True(modal.CumulativeMassRatioY > 0.90, $"Expected >90% Y mass participation, got {modal.CumulativeMassRatioY:P2}");
    }

    // =========================================================================
    // 4. CQC Correlation Coefficient & SRSS vs CQC Properties
    // =========================================================================

    [Fact]
    public void CqcCorrelation_ExactSymmetryDiagonalAndLimitingBehavior()
    {
        // Diagonal rho_ii == 1.0 for any omega, zeta
        double rhoDiag = ResponseSpectrumSolver.ComputeCqcCorrelation(12.5, 12.5, 0.05, 0.05);
        BenchmarkAssert.WithinPercent(1.0, rhoDiag, 1e-12, label: "CQC.Diag");

        // Symmetry: rho_ij == rho_ji even for unequal damping ratios
        double rho12 = ResponseSpectrumSolver.ComputeCqcCorrelation(10.0, 11.2, 0.03, 0.07);
        double rho21 = ResponseSpectrumSolver.ComputeCqcCorrelation(11.2, 10.0, 0.07, 0.03);
        BenchmarkAssert.WithinPercent(rho12, rho21, 1e-12, label: "CQC.Symmetry");

        // Closely spaced modes (r = 1.01, zeta = 5%): strong correlation (> 0.98)
        double rhoClose = ResponseSpectrumSolver.ComputeCqcCorrelation(10.0, 10.1, 0.05, 0.05);
        Assert.True(rhoClose > 0.98, $"Expected closely spaced rho > 0.98, got {rhoClose:F6}");

        // Well-separated modes (r = 5.0, zeta = 5%): negligible correlation (< 0.005)
        double rhoFar = ResponseSpectrumSolver.ComputeCqcCorrelation(10.0, 50.0, 0.05, 0.05);
        Assert.True(rhoFar < 0.005, $"Expected well-separated rho < 0.005, got {rhoFar:F6}");

        // Signed modal cancellation in CQC vs SRSS:
        // Two nearly identical modes with opposite-sign responses (+100, -100):
        // SRSS gives 141.42, while CQC properly accounts for cancellation (~0)!
        double[] resp = [100.0, -100.0];
        double[] omegas = [10.0, 10.01];
        double[] zetas = [0.05, 0.05];
        double srss = ResponseSpectrumSolver.CombineModalResponses(resp, omegas, zetas, ModalCombinationMethod.Srss);
        double cqc = ResponseSpectrumSolver.CombineModalResponses(resp, omegas, zetas, ModalCombinationMethod.Cqc);
        BenchmarkAssert.WithinPercent(100.0 * Math.Sqrt(2.0), srss, 1e-10, label: "SRSS.Opposite");
        Assert.True(cqc < 2.0, $"Expected CQC near-cancellation for opposite-sign closely-spaced modes, got {cqc:F4}");
    }

    // =========================================================================
    // 5. Linear Buckling: Exact Euler Columns (All 4 End Conditions) & Indefinite K_G
    // =========================================================================

    [Theory]
    [InlineData("PinPin", 1.0, EigenSolverMethod.SubspaceIteration)]
    [InlineData("PinPin", 1.0, EigenSolverMethod.Lanczos)]
    [InlineData("Cantilever", 2.0, EigenSolverMethod.SubspaceIteration)]
    [InlineData("Cantilever", 2.0, EigenSolverMethod.Lanczos)]
    [InlineData("FixedFixed", 0.5, EigenSolverMethod.SubspaceIteration)]
    [InlineData("FixedPinned", 0.6991556596, EigenSolverMethod.SubspaceIteration)]
    public void LinearBuckling_EulerColumns_MatchesClosedFormCriticalLoadWithin01Percent(
        string boundaryCondition,
        double effectiveLengthFactorK,
        EigenSolverMethod method)
    {
        // Column of length L = 10 m, E = 200 GPa, Iz = 1.0e-4 m^4, discretized into 8 elements.
        // Reference axial compression P_ref = 1000 kN -> lambda_cr = P_cr / P_ref = pi^2 * E * Iz / ((K * L)^2 * P_ref).
        const double l = 10.0;
        const int nElem = 8;
        const double e = 200e9;
        const double iz = 1.0e-4;
        const double pRefKn = 1000.0;

        double expectedPcrN = Math.PI * Math.PI * e * iz / Math.Pow(effectiveLengthFactorK * l, 2);
        double expectedLambda = expectedPcrN / (pRefKn * 1000.0);

        var mat = new IsotropicMaterial("ST", "Steel", MaterialCategory.Steel, Stress.FromPascals(e), 0.3, 7850.0);
        var sec = new CrossSection("COL", "Column", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.02),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithLoadCase(new LoadCase("AXIAL", "Reference Compression", LoadCaseCategory.Live));

        for (int i = 0; i <= nElem; i++)
        {
            model = model.WithNode(new StructuralNode($"N{i}", Length.Zero, Length.FromMeters(l * i / nElem), Length.Zero));
        }

        for (int i = 0; i < nElem; i++)
        {
            model = model.WithMember(new FrameMember($"C{i}", $"N{i}", $"N{i + 1}", mat.Id, sec.Id) { ShearDeformationFlag = false });
        }

        // Apply boundary conditions at base N0 and top N{nElem}
        string topId = $"N{nElem}";
        model = boundaryCondition switch
        {
            "PinPin" => model
                .WithSupport(new NodalSupport("S0", "N0", restrainDx: true, restrainDy: true))
                .WithSupport(new NodalSupport("ST", topId, restrainDx: true)),
            "Cantilever" => model
                .WithSupport(NodalSupport.Fixed("S0", "N0")),
            "FixedFixed" => model
                .WithSupport(NodalSupport.Fixed("S0", "N0"))
                .WithSupport(new NodalSupport("ST", topId, restrainDx: true, restrainRz: true)),
            "FixedPinned" => model
                .WithSupport(NodalSupport.Fixed("S0", "N0"))
                .WithSupport(new NodalSupport("ST", topId, restrainDx: true)),
            _ => throw new ArgumentOutOfRangeException(nameof(boundaryCondition)),
        };

        model = model.WithNodalLoad(new NodalLoad("P_TOP", "AXIAL", topId, fy: Force.FromKilonewtons(-pRefKn)));

        LinearBucklingResult buckling = LinearBucklingSolver.Solve(model, "AXIAL", new LinearBucklingOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            ModeCount = 2,
            SolverMethod = method,
        });

        Assert.True(buckling.IsSuccess);
        Assert.True(buckling.Converged);
        Assert.True(buckling.Modes.Count >= 1);

        BucklingModeResult m1 = buckling.Modes[0];
        BenchmarkAssert.WithinPercent(expectedLambda, m1.LoadFactor, 0.001, label: $"Euler.{boundaryCondition}.{method}");
        Assert.True(m1.ResidualNorm < 1e-8);
    }

    [Fact]
    public void LinearBuckling_MixedTensionCompressionFrame_HandlesIndefiniteGeometricStiffness()
    {
        // Two independent cantilever columns in the same model:
        //   Column A under compression (-1000 kN) -> positive buckling load factor lambda_cr > 0
        //   Column B under tension (+2000 kN) -> negative buckling load factor (only buckles if load reverses)
        // Verifies indefinite K_G is handled cleanly and default IncludeNegativeModes=false returns the compressive mode!
        const double l = 6.0;
        const double e = 200e9;
        const double iz = 5.0e-5;
        const double pCompKn = 1000.0;

        double expectedPcrN = Math.PI * Math.PI * e * iz / (4.0 * l * l);
        double expectedLambda = expectedPcrN / (pCompKn * 1000.0);

        var mat = new IsotropicMaterial("ST", "Steel", MaterialCategory.Steel, Stress.FromPascals(e), 0.3, 7850.0);
        var sec = new CrossSection("COL", "Column", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.01),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(iz));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithLoadCase(new LoadCase("LC1", "Mixed Axial", LoadCaseCategory.Live));

        // 4 elements per column
        for (int i = 0; i <= 4; i++)
        {
            model = model
                .WithNode(new StructuralNode($"A{i}", Length.Zero, Length.FromMeters(l * i / 4.0), Length.Zero))
                .WithNode(new StructuralNode($"B{i}", Length.FromMeters(5.0), Length.FromMeters(l * i / 4.0), Length.Zero));
        }

        for (int i = 0; i < 4; i++)
        {
            model = model
                .WithMember(new FrameMember($"MA{i}", $"A{i}", $"A{i + 1}", mat.Id, sec.Id) { ShearDeformationFlag = false })
                .WithMember(new FrameMember($"MB{i}", $"B{i}", $"B{i + 1}", mat.Id, sec.Id) { ShearDeformationFlag = false });
        }

        model = model
            .WithSupport(NodalSupport.Fixed("SA", "A0"))
            .WithSupport(NodalSupport.Fixed("SB", "B0"))
            .WithNodalLoad(new NodalLoad("LA", "LC1", "A4", fy: Force.FromKilonewtons(-pCompKn)))
            .WithNodalLoad(new NodalLoad("LB", "LC1", "B4", fy: Force.FromKilonewtons(+2.0 * pCompKn)));

        LinearBucklingResult buckling = LinearBucklingSolver.Solve(model, "LC1", new LinearBucklingOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            ModeCount = 2,
            IncludeNegativeModes = false,
        });

        Assert.True(buckling.IsSuccess);
        Assert.True(buckling.Converged);
        Assert.True(buckling.Modes.Count >= 1);
        Assert.True(buckling.Modes[0].LoadFactor > 0.0);
        BenchmarkAssert.WithinPercent(expectedLambda, buckling.Modes[0].LoadFactor, 0.001, label: "MixedIndefinite.Lambda1");
    }

    private static void AssertSymmetric(double[] mat, int n)
    {
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                double diff = Math.Abs(mat[(i * n) + j] - mat[(j * n) + i]);
                Assert.True(diff <= 1e-12 * Math.Max(Math.Abs(mat[(i * n) + j]), 1.0),
                    $"Matrix asymmetry at ({i},{j}): {mat[(i * n) + j]} vs {mat[(j * n) + i]}");
            }
        }
    }

    private static double QuadraticForm(double[] mat, int n, double[] v)
    {
        double sum = 0.0;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                sum += v[i] * mat[(i * n) + j] * v[j];
            }
        }

        return sum;
    }
}
