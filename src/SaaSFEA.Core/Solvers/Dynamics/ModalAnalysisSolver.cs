using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers.Dynamics;

/// <summary>
/// Configuration options for <see cref="ModalAnalysisSolver"/>.
/// </summary>
public sealed record ModalAnalysisOptions
{
    /// <summary>Gets the default modal analysis options (12 modes, consistent mass, Subspace Iteration, 3D).</summary>
    public static ModalAnalysisOptions Default { get; } = new();

    /// <summary>Gets the number of lowest vibration modes to extract (must be &gt;= 1; defaults to 12).</summary>
    public int ModeCount { get; init; } = 12;

    /// <summary>Gets the element mass discretization formulation (consistent or lumped).</summary>
    public MassFormulation MassFormulation { get; init; } = MassFormulation.Consistent;

    /// <summary>Gets the sparse generalized eigenvalue algorithm (Subspace Iteration or Lanczos).</summary>
    public EigenSolverMethod SolverMethod { get; init; } = EigenSolverMethod.SubspaceIteration;

    /// <summary>Gets the active dimensional space for the analysis.</summary>
    public AnalysisDimension Dimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>
    /// Gets whether to assemble mass from element material densities (<c>ρ</c>).
    /// Set to <see langword="false"/> to use only <see cref="AdditionalNodalMasses"/>.
    /// </summary>
    public bool IncludeElementSelfMass { get; init; } = true;

    /// <summary>
    /// Gets whether to include diagonal rotational inertia on rotational DOFs when
    /// <see cref="MassFormulation"/> is <see cref="MassFormulation.Lumped"/>. Defaults to <see langword="false"/>.
    /// </summary>
    public bool IncludeLumpedRotaryInertia { get; init; }

    /// <summary>Gets whether to enforce <see cref="StructuralModel.RigidDiaphragms"/> kinematic constraints.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>Gets optional concentrated nodal masses added to the assembled mass matrix.</summary>
    public IReadOnlyList<NodalMass>? AdditionalNodalMasses { get; init; }

    /// <summary>
    /// Gets an optional explicit eigenvalue shift <c>σ</c> (in <c>rad²/s²</c>) for shift-and-invert factorization
    /// <c>K - σ*M</c>. When <see langword="null"/>, zero shift is attempted first and an automatic negative shift
    /// is applied for free-free or partially unconstrained models with rigid-body modes.
    /// </summary>
    public double? ShiftRadiansPerSecondSquared { get; init; }

    /// <summary>Gets the maximum number of eigensolver iterations or Lanczos steps (defaults to 200).</summary>
    public int MaxIterations { get; init; } = 200;

    /// <summary>Gets the relative eigenvalue convergence tolerance (defaults to <c>1e-8</c>).</summary>
    public double ConvergenceTolerance { get; init; } = 1e-8;

    /// <summary>Gets the underlying sparse direct solver configuration.</summary>
    public SparseSolverOptions SparseSolverOptions { get; init; } = SparseSolverOptions.Default;

    /// <summary>
    /// Gets optional partial end-release spring stiffnesses keyed by <see cref="FrameMember.Id"/>.
    /// </summary>
    public IReadOnlyDictionary<string, (PartialEndReleaseStiffnesses Start, PartialEndReleaseStiffnesses End)>?
        PartialReleasesByMemberId { get; init; }
}

/// <summary>
/// Represents a single extracted natural vibration mode from <see cref="ModalAnalysisSolver"/>.
/// </summary>
public sealed record ModalModeResult
{
    /// <summary>Gets the 1-based mode index ordered by ascending natural frequency.</summary>
    public int ModeNumber { get; init; }

    /// <summary>Gets the generalized eigenvalue <c>λ = ω²</c> in <c>rad²/s²</c>.</summary>
    public double Eigenvalue { get; init; }

    /// <summary>Gets the circular natural frequency <c>ω = sqrt(λ)</c> in <c>rad/s</c>.</summary>
    public double CircularFrequencyRadPerSec { get; init; }

    /// <summary>Gets the cyclic natural frequency <c>f = ω / (2π)</c> in Hertz (<c>Hz</c>).</summary>
    public double FrequencyHz { get; init; }

    /// <summary>Gets the natural period <c>T = 1 / f</c> in seconds (<see cref="double.PositiveInfinity"/> for rigid-body modes).</summary>
    public double PeriodSeconds { get; init; }

    /// <summary>Gets whether this mode is a zero-frequency rigid-body mode (<c>f ≈ 0</c>).</summary>
    public bool IsRigidBodyMode { get; init; }

    /// <summary>Gets the relative eigenpair residual norm <c>||Kφ - λMφ|| / (||Kφ|| + λ||Mφ||)</c>.</summary>
    public double ResidualNorm { get; init; }

    /// <summary>Gets the mass-normalized mode shape (<c>φᵀ M φ = 1</c>) expanded to all structural nodes.</summary>
    public required IReadOnlyDictionary<string, NodalDisplacement> ModeShape { get; init; }

    /// <summary>Gets the modal participation factor <c>Γ_x = φᵀ M ι_x</c> for global X excitation (<c>√kg</c>).</summary>
    public double ParticipationFactorX { get; init; }

    /// <summary>Gets the modal participation factor <c>Γ_y = φᵀ M ι_y</c> for global Y excitation (<c>√kg</c>).</summary>
    public double ParticipationFactorY { get; init; }

    /// <summary>Gets the modal participation factor <c>Γ_z = φᵀ M ι_z</c> for global Z excitation (<c>√kg</c>).</summary>
    public double ParticipationFactorZ { get; init; }

    /// <summary>Gets the effective modal mass <c>M*_x = Γ_x²</c> along global X in kilograms.</summary>
    public double EffectiveModalMassXKg { get; init; }

    /// <summary>Gets the effective modal mass <c>M*_y = Γ_y²</c> along global Y in kilograms.</summary>
    public double EffectiveModalMassYKg { get; init; }

    /// <summary>Gets the effective modal mass <c>M*_z = Γ_z²</c> along global Z in kilograms.</summary>
    public double EffectiveModalMassZKg { get; init; }

    /// <summary>Gets the modal mass participation ratio <c>M*_x / M_tot,x</c> in <c>[0, 1]</c>.</summary>
    public double MassParticipationRatioX { get; init; }

    /// <summary>Gets the modal mass participation ratio <c>M*_y / M_tot,y</c> in <c>[0, 1]</c>.</summary>
    public double MassParticipationRatioY { get; init; }

    /// <summary>Gets the modal mass participation ratio <c>M*_z / M_tot,z</c> in <c>[0, 1]</c>.</summary>
    public double MassParticipationRatioZ { get; init; }

    /// <summary>Mass-normalized eigenvector in reduced free-DOF coordinates for downstream dynamic solvers.</summary>
    internal double[] ReducedEigenvector { get; init; } = [];
}

/// <summary>
/// Complete result returned by <see cref="ModalAnalysisSolver.Solve"/>.
/// </summary>
public sealed record ModalAnalysisResult
{
    /// <summary>Gets whether modal analysis completed successfully.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Gets whether the eigensolver met the requested convergence tolerance.</summary>
    public bool Converged { get; init; }

    /// <summary>Gets the number of eigensolver iterations or Lanczos steps executed.</summary>
    public int Iterations { get; init; }

    /// <summary>Gets the eigenvalue shift <c>σ</c> (in <c>rad²/s²</c>) used during shift-and-invert factorization.</summary>
    public double AppliedShift { get; init; }

    /// <summary>Gets the model validation result.</summary>
    public required ModelValidationResult ValidationResult { get; init; }

    /// <summary>Gets any sparse factorization or eigensolver diagnostics.</summary>
    public required IReadOnlyList<SolverDiagnostic> Diagnostics { get; init; }

    /// <summary>Gets the extracted vibration modes ordered by ascending frequency.</summary>
    public required IReadOnlyList<ModalModeResult> Modes { get; init; }

    /// <summary>Gets the total participating translational mass along global X in kilograms.</summary>
    public double TotalMassXKg { get; init; }

    /// <summary>Gets the total participating translational mass along global Y in kilograms.</summary>
    public double TotalMassYKg { get; init; }

    /// <summary>Gets the total participating translational mass along global Z in kilograms.</summary>
    public double TotalMassZKg { get; init; }

    /// <summary>Gets the cumulative modal mass participation ratio along global X across all extracted modes.</summary>
    public double CumulativeMassRatioX { get; init; }

    /// <summary>Gets the cumulative modal mass participation ratio along global Y across all extracted modes.</summary>
    public double CumulativeMassRatioY { get; init; }

    /// <summary>Gets the cumulative modal mass participation ratio along global Z across all extracted modes.</summary>
    public double CumulativeMassRatioZ { get; init; }

    /// <summary>Internal assembled dynamic context reused by <see cref="ResponseSpectrumSolver"/>.</summary>
    internal DynamicAssemblyContext? Context { get; init; }
}

/// <summary>
/// Shared internal assembly context holding prepared elements, DOF mappings, rigid diaphragm constraints,
/// and global elastic stiffness matrix for modal, response-spectrum, and buckling solvers.
/// </summary>
internal sealed class DynamicAssemblyContext
{
    internal sealed class PreparedMember
    {
        public required FrameMember Member { get; init; }
        public required Material Material { get; init; }
        public required CrossSection Section { get; init; }
        public required ElementTransformation Transform { get; init; }
        public required double ClearLengthMeters { get; init; }
        public required double PhiY { get; init; }
        public required double PhiZ { get; init; }
        public required StaticCondensationResult Condensation { get; init; }
        public required double[] KLocalNode12x12 { get; init; }
        public required double[] KGlobal12x12 { get; init; }
        public required int[] FullDofIndices12 { get; init; }
    }

    internal sealed class PreparedShell
    {
        public required ShellElement Shell { get; init; }
        public required StructuralNode[] Nodes { get; init; }
        public required Material Material { get; init; }
        public required ShellLocalFrame Frame { get; init; }
        public required ShellConstitutiveMatrix Constitutive { get; init; }
        public required double[] KGlobal { get; init; }
        public required int[] FullDofIndices { get; init; }
    }

    internal sealed class SupportAggregate
    {
        private readonly bool[] _restrained = new bool[6];
        private readonly double[] _springs = new double[6];

        public void Merge(NodalSupport s)
        {
            _restrained[0] |= s.RestrainDx;
            _restrained[1] |= s.RestrainDy;
            _restrained[2] |= s.RestrainDz;
            _restrained[3] |= s.RestrainRx;
            _restrained[4] |= s.RestrainRy;
            _restrained[5] |= s.RestrainRz;

            _springs[0] += s.SpringKxNewtonsPerMeter;
            _springs[1] += s.SpringKyNewtonsPerMeter;
            _springs[2] += s.SpringKzNewtonsPerMeter;
            _springs[3] += s.SpringKrxNewtonMetersPerRad;
            _springs[4] += s.SpringKryNewtonMetersPerRad;
            _springs[5] += s.SpringKrzNewtonMetersPerRad;
        }

        public bool IsRestrained(StructuralDof dof) => _restrained[(int)dof];
        public double GetSpring(StructuralDof dof) => _springs[(int)dof];
    }

    public required StructuralModel Model { get; init; }
    public required AnalysisDimension Dimension { get; init; }
    public required List<StructuralNode> OrderedNodes { get; init; }
    public required Dictionary<string, int> NodeIndexLookup { get; init; }
    public required Dictionary<string, SupportAggregate> SupportsByNode { get; init; }
    public required RigidDiaphragmConstraintMap ConstraintMap { get; init; }
    public required List<PreparedMember> PreparedMembers { get; init; }
    public required List<PreparedShell> PreparedShells { get; init; }
    public required CsrMatrix ElasticStiffness { get; init; }

    public static bool IsDofActiveInDimension(StructuralDof dof, AnalysisDimension dimension) =>
        dimension == AnalysisDimension.Space3D ||
        dof is StructuralDof.Dx or StructuralDof.Dy or StructuralDof.Rz;

    public static DynamicAssemblyContext Build(
        StructuralModel model,
        AnalysisDimension dimension,
        bool enableRigidDiaphragms,
        IReadOnlyDictionary<string, (PartialEndReleaseStiffnesses Start, PartialEndReleaseStiffnesses End)>? partialReleases)
    {
        List<StructuralNode> orderedNodes = [.. model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal)];
        var nodeIndexLookup = new Dictionary<string, int>(orderedNodes.Count, StringComparer.Ordinal);
        for (int i = 0; i < orderedNodes.Count; i++)
        {
            nodeIndexLookup[orderedNodes[i].Id] = i;
        }

        var supportsByNode = new Dictionary<string, SupportAggregate>(StringComparer.Ordinal);
        foreach (NodalSupport s in model.Supports.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            if (!supportsByNode.TryGetValue(s.NodeId, out SupportAggregate? agg))
            {
                agg = new SupportAggregate();
                supportsByNode[s.NodeId] = agg;
            }

            agg.Merge(s);
        }

        var rotationalNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (FrameMember member in model.Members.Values)
        {
            if (member.MemberType == FrameMemberType.Frame)
            {
                rotationalNodes.Add(member.StartNodeId);
                rotationalNodes.Add(member.EndNodeId);
            }
        }

        foreach (ShellElement shell in model.Shells.Values)
        {
            for (int i = 0; i < shell.NodeIds.Count; i++)
            {
                rotationalNodes.Add(shell.NodeIds[i]);
            }
        }

        // Also keep rotational DOFs active at diaphragm master nodes
        if (enableRigidDiaphragms)
        {
            foreach (RigidDiaphragm d in model.RigidDiaphragms.Values)
            {
                rotationalNodes.Add(d.MasterNodeId);
            }
        }

        var isDofActive = new bool[orderedNodes.Count * 6];
        for (int ni = 0; ni < orderedNodes.Count; ni++)
        {
            StructuralNode node = orderedNodes[ni];
            supportsByNode.TryGetValue(node.Id, out SupportAggregate? sup);
            bool hasRot = rotationalNodes.Contains(node.Id);

            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                if (!IsDofActiveInDimension(dof, dimension))
                {
                    continue;
                }

                if (sup is not null && sup.IsRestrained(dof))
                {
                    continue;
                }

                bool hasSpring = sup is not null && sup.GetSpring(dof) > 0.0;
                if (d >= 3 && !hasRot && !hasSpring)
                {
                    continue;
                }

                isDofActive[(ni * 6) + d] = true;
            }
        }

        RigidDiaphragmConstraintMap constraintMap = RigidDiaphragmConstraintMap.Build(
            model, orderedNodes, nodeIndexLookup, isDofActive, enableRigidDiaphragms, dimension);

        int redCount = constraintMap.ReducedDofCount;
        int initialTriplets = Math.Max((model.Members.Count * 144) + (model.Shells.Count * 576), 64);
        var cooK = new CooMatrixBuilder(redCount, redCount, initialTriplets);

        var preparedMembers = new List<PreparedMember>(model.Members.Count);
        var preparedShells = new List<PreparedShell>(model.Shells.Count);

        Span<double> kClear = stackalloc double[144];
        Span<double> emptyF0 = [];

        foreach (FrameMember member in model.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            StructuralNode startNode = model.Nodes[member.StartNodeId];
            StructuralNode endNode = model.Nodes[member.EndNodeId];
            StructuralNode? kNode = member.OrientationNodeId is not null ? model.Nodes[member.OrientationNodeId] : null;
            Material material = model.Materials[member.MaterialId];
            CrossSection section = model.CrossSections[member.CrossSectionId];

            ElementTransformation transform = ElementTransformation.Create(startNode, endNode, member.RollAngle, kNode);
            double startOff = member.RigidOffsets.StartOffset.Meters;
            double endOff = member.RigidOffsets.EndOffset.Meters;
            double clearLen = transform.LengthMeters - startOff - endOff;

            double e = material.LongitudinalElasticModulus.Pascals;
            double g = material.EffectiveShearModulus.Pascals;
            double a = section.Area.SquareMeters;
            double iy = section.InertiaY.MetersToFourth;
            double iz = section.InertiaZ.MetersToFourth;
            double j = section.TorsionalConstant.MetersToFourth;
            double avy = section.ShearAreaY.SquareMeters;
            double avz = section.ShearAreaZ.SquareMeters;

            double phiY = 0.0;
            double phiZ = 0.0;

            if (member.MemberType == FrameMemberType.Truss)
            {
                TrussElementStiffness.BuildLocalStiffness3D(e, a, clearLen, kClear);
            }
            else
            {
                phiY = FrameElementStiffness.ComputeShearParameter(e, iz, g, avy, clearLen, member.ShearDeformationFlag);
                phiZ = FrameElementStiffness.ComputeShearParameter(e, iy, g, avz, clearLen, member.ShearDeformationFlag);
                FrameElementStiffness.BuildLocalStiffness3D(
                    e, g, a, iy, iz, j, avy, avz, clearLen, member.ShearDeformationFlag, kClear);
            }

            PartialEndReleaseStiffnesses? startPartial = null;
            PartialEndReleaseStiffnesses? endPartial = null;
            if (partialReleases is not null && partialReleases.TryGetValue(member.Id, out var pair))
            {
                startPartial = pair.Start;
                endPartial = pair.End;
            }

            StaticCondensationResult condensation = member.MemberType == FrameMemberType.Truss
                ? StaticCondensation.Condense(kClear, emptyF0, EndReleases.Fixed, EndReleases.Fixed)
                : StaticCondensation.Condense(kClear, emptyF0, member.StartReleases, member.EndReleases, startPartial, endPartial);

            var kLocalNode = new double[144];
            RigidOffsetTransformation.TransformStiffness12x12(condensation.CondensedStiffness, startOff, endOff, kLocalNode);

            var kGlobal = new double[144];
            transform.TransformStiffnessToGlobal12x12(kLocalNode, kGlobal);

            int startBase = nodeIndexLookup[member.StartNodeId] * 6;
            int endBase = nodeIndexLookup[member.EndNodeId] * 6;
            var fullDofs = new int[12];
            for (int d = 0; d < 6; d++)
            {
                fullDofs[d] = startBase + d;
                fullDofs[6 + d] = endBase + d;
            }

            constraintMap.AssembleElementStiffness(cooK, fullDofs, kGlobal);

            preparedMembers.Add(new PreparedMember
            {
                Member = member,
                Material = material,
                Section = section,
                Transform = transform,
                ClearLengthMeters = clearLen,
                PhiY = phiY,
                PhiZ = phiZ,
                Condensation = condensation,
                KLocalNode12x12 = kLocalNode,
                KGlobal12x12 = kGlobal,
                FullDofIndices12 = fullDofs,
            });
        }

        Span<double> kShellLocal24 = stackalloc double[576];
        foreach (ShellElement shell in model.Shells.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            int nNodes = shell.NodeIds.Count;
            int nDofs = nNodes * 6;
            var nodes = new StructuralNode[nNodes];
            for (int i = 0; i < nNodes; i++)
            {
                nodes[i] = model.Nodes[shell.NodeIds[i]];
            }

            Material material = model.Materials[shell.MaterialId];
            ShellLocalFrame frame = ShellLocalFrame.Create(nodes, shell.MaterialAngle);
            ShellConstitutiveMatrix constitutive = ShellConstitutiveMatrix.Create(
                material, shell.Thickness.Meters, shell.ShearCorrectionFactor);

            Span<double> kLocalSlice = kShellLocal24[..(nDofs * nDofs)];
            if (shell.ElementType == ShellElementType.DktTriangle3)
            {
                DktTriangleShellElement.BuildLocalStiffness(
                    frame, constitutive, shell.Behavior, shell.DrillingStiffnessFactor, kLocalSlice);
            }
            else
            {
                Quad4ShellElement.BuildLocalStiffness(
                    frame, constitutive, shell.ElementType, shell.Behavior, shell.DrillingStiffnessFactor, kLocalSlice);
            }

            var kGlobal = new double[nDofs * nDofs];
            frame.TransformStiffnessToGlobal(kLocalSlice, kGlobal);

            var fullDofs = new int[nDofs];
            for (int i = 0; i < nNodes; i++)
            {
                int nBase = nodeIndexLookup[shell.NodeIds[i]] * 6;
                for (int d = 0; d < 6; d++)
                {
                    fullDofs[(i * 6) + d] = nBase + d;
                }
            }

            constraintMap.AssembleElementStiffness(cooK, fullDofs, kGlobal);

            preparedShells.Add(new PreparedShell
            {
                Shell = shell,
                Nodes = nodes,
                Material = material,
                Frame = frame,
                Constitutive = constitutive,
                KGlobal = kGlobal,
                FullDofIndices = fullDofs,
            });
        }

        // Add linear support spring stiffnesses
        foreach ((string nodeId, SupportAggregate sup) in supportsByNode)
        {
            int nBase = nodeIndexLookup[nodeId] * 6;
            for (int d = 0; d < 6; d++)
            {
                double ks = sup.GetSpring((StructuralDof)d);
                if (ks > 0.0)
                {
                    constraintMap.AssembleDiagonalSpring(cooK, nBase + d, ks);
                }
            }
        }

        return new DynamicAssemblyContext
        {
            Model = model,
            Dimension = dimension,
            OrderedNodes = orderedNodes,
            NodeIndexLookup = nodeIndexLookup,
            SupportsByNode = supportsByNode,
            ConstraintMap = constraintMap,
            PreparedMembers = preparedMembers,
            PreparedShells = preparedShells,
            ElasticStiffness = cooK.ToCsr(),
        };
    }

    public Dictionary<string, NodalDisplacement> BuildNodalDisplacements(ReadOnlySpan<double> fullNodalDisp)
    {
        var result = new Dictionary<string, NodalDisplacement>(OrderedNodes.Count, StringComparer.Ordinal);
        for (int ni = 0; ni < OrderedNodes.Count; ni++)
        {
            string nodeId = OrderedNodes[ni].Id;
            int b = ni * 6;
            result[nodeId] = new NodalDisplacement(
                nodeId,
                Length.FromMeters(fullNodalDisp[b + 0]),
                Length.FromMeters(fullNodalDisp[b + 1]),
                Length.FromMeters(fullNodalDisp[b + 2]),
                Angle.FromRadians(fullNodalDisp[b + 3]),
                Angle.FromRadians(fullNodalDisp[b + 4]),
                Angle.FromRadians(fullNodalDisp[b + 5]));
        }

        return result;
    }

    public CsrMatrix AssembleGlobalMass(
        MassFormulation formulation,
        bool includeElementSelfMass,
        bool includeLumpedRotaryInertia,
        IReadOnlyList<NodalMass>? additionalNodalMasses)
    {
        int redCount = ConstraintMap.ReducedDofCount;
        int initialTriplets = Math.Max((PreparedMembers.Count * 144) + (PreparedShells.Count * 576), 64);
        var cooM = new CooMatrixBuilder(redCount, redCount, initialTriplets);

        if (includeElementSelfMass)
        {
            Span<double> mClear = stackalloc double[144];
            Span<double> mLocalNode = stackalloc double[144];
            Span<double> mGlobal12 = stackalloc double[144];

            foreach (PreparedMember pm in PreparedMembers)
            {
                double rho = pm.Material.DensityKgPerCubicMeter;
                if (rho <= 0.0)
                {
                    continue;
                }

                if (pm.Member.MemberType == FrameMemberType.Truss)
                {
                    MassMatrixAssembly.BuildLocalTrussMass3D(
                        rho,
                        pm.Section.Area.SquareMeters,
                        pm.ClearLengthMeters,
                        formulation,
                        mClear);
                }
                else
                {
                    MassMatrixAssembly.BuildLocalFrameMass3D(
                        rho,
                        pm.Section.Area.SquareMeters,
                        pm.Section.InertiaY.MetersToFourth,
                        pm.Section.InertiaZ.MetersToFourth,
                        pm.ClearLengthMeters,
                        formulation,
                        mClear,
                        includeLumpedRotaryInertia);
                }

                RigidOffsetTransformation.TransformStiffness12x12(
                    mClear,
                    pm.Member.RigidOffsets.StartOffset.Meters,
                    pm.Member.RigidOffsets.EndOffset.Meters,
                    mLocalNode);

                pm.Transform.TransformStiffnessToGlobal12x12(mLocalNode, mGlobal12);
                ConstraintMap.AssembleElementStiffness(cooM, pm.FullDofIndices12, mGlobal12);
            }

            Span<double> mShellLocal = stackalloc double[576];
            Span<double> mShellGlobal = stackalloc double[576];

            foreach (PreparedShell ps in PreparedShells)
            {
                double rho = ps.Material.DensityKgPerCubicMeter;
                if (rho <= 0.0)
                {
                    continue;
                }

                int nDofs = ps.Nodes.Length * 6;
                int matSize = nDofs * nDofs;
                Span<double> mLoc = mShellLocal[..matSize];
                Span<double> mGlob = mShellGlobal[..matSize];

                MassMatrixAssembly.BuildLocalShellMass(
                    ps.Frame,
                    rho,
                    ps.Shell.Thickness.Meters,
                    formulation,
                    mLoc,
                    includeLumpedRotaryInertia);

                ps.Frame.TransformStiffnessToGlobal(mLoc, mGlob);
                ConstraintMap.AssembleElementStiffness(cooM, ps.FullDofIndices, mGlob);
            }
        }

        if (additionalNodalMasses is not null)
        {
            foreach (NodalMass nm in additionalNodalMasses)
            {
                if (!NodeIndexLookup.TryGetValue(nm.NodeId, out int nodeIdx))
                {
                    throw new ArgumentException($"Additional nodal mass references unknown node '{nm.NodeId}'.", nameof(additionalNodalMasses));
                }

                int nBase = nodeIdx * 6;
                for (int d = 0; d < 6; d++)
                {
                    double mVal = nm.GetComponent(d);
                    if (mVal > 0.0)
                    {
                        ConstraintMap.AssembleDiagonalSpring(cooM, nBase + d, mVal);
                    }
                }
            }
        }

        return cooM.ToCsr();
    }
}

/// <summary>
/// Global 2D/3D Modal Analysis eigenvalue solver computing natural frequencies, periods,
/// mass-normalized mode shapes, modal participation factors, and effective modal mass participation ratios
/// for frame, truss, and plate/shell structures (including free-free structures with rigid-body modes).
/// </summary>
public static class ModalAnalysisSolver
{
    private const double TwoPi = 2.0 * Math.PI;
    private const double RigidBodyEigenvalueTolerance = 1e-6;

    /// <summary>
    /// Solves the undamped free-vibration generalized eigenvalue problem <c>K * φ = ω² * M * φ</c>
    /// for <paramref name="model"/>.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional modal analysis configuration; defaults to <see cref="ModalAnalysisOptions.Default"/>.</param>
    /// <returns>A <see cref="ModalAnalysisResult"/> containing natural frequencies, periods, mode shapes, and mass participation ratios.</returns>
    public static ModalAnalysisResult Solve(
        StructuralModel model,
        ModalAnalysisOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= ModalAnalysisOptions.Default;

        if (options.ModeCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.ModeCount, "ModeCount must be at least 1.");
        }

        if (options.MaxIterations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxIterations, "MaxIterations must be at least 1.");
        }

        if (options.ConvergenceTolerance <= 0.0 || !double.IsFinite(options.ConvergenceTolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.ConvergenceTolerance, "ConvergenceTolerance must be strictly positive.");
        }

        ModelValidationResult validation = model.Validate();
        if (!validation.IsValid)
        {
            return new ModalAnalysisResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = 0,
                AppliedShift = 0.0,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
            };
        }

        DynamicAssemblyContext context = DynamicAssemblyContext.Build(
            model,
            options.Dimension,
            options.EnableRigidDiaphragms,
            options.PartialReleasesByMemberId);

        int redCount = context.ConstraintMap.ReducedDofCount;
        if (redCount == 0)
        {
            return new ModalAnalysisResult
            {
                IsSuccess = true,
                Converged = true,
                Iterations = 0,
                AppliedShift = 0.0,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
                Context = context,
            };
        }

        CsrMatrix kRed = context.ElasticStiffness;
        CsrMatrix mRed = context.AssembleGlobalMass(
            options.MassFormulation,
            options.IncludeElementSelfMass,
            options.IncludeLumpedRotaryInertia,
            options.AdditionalNodalMasses);

        GeneralizedEigenResult eigen = GeneralizedEigenSolver.Solve(
            kRed,
            mRed,
            options.ModeCount,
            options.SolverMethod,
            EigenSelectionMode.SmallestFromShift,
            context.ConstraintMap.ReducedDofMap,
            options.ShiftRadiansPerSecondSquared,
            options.MaxIterations,
            options.ConvergenceTolerance,
            options.SparseSolverOptions);

        if (!eigen.IsSuccess)
        {
            return new ModalAnalysisResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = eigen.Iterations,
                AppliedShift = eigen.AppliedShift,
                ValidationResult = validation,
                Diagnostics = eigen.Diagnostics,
                Modes = [],
                Context = context,
            };
        }

        // Build global translational influence vectors iota_x, iota_y, iota_z in reduced coordinates
        var iotaX = new double[redCount];
        var iotaY = new double[redCount];
        var iotaZ = new double[redCount];
        DofMap dofMap = context.ConstraintMap.ReducedDofMap;
        for (int r = 0; r < redCount; r++)
        {
            switch (dofMap[r].Dof)
            {
                case StructuralDof.Dx: iotaX[r] = 1.0; break;
                case StructuralDof.Dy: iotaY[r] = 1.0; break;
                case StructuralDof.Dz: iotaZ[r] = 1.0; break;
            }
        }

        var mIotaX = new double[redCount];
        var mIotaY = new double[redCount];
        var mIotaZ = new double[redCount];
        mRed.Multiply(iotaX, mIotaX);
        mRed.Multiply(iotaY, mIotaY);
        mRed.Multiply(iotaZ, mIotaZ);

        double totalMassX = Dot(iotaX, mIotaX);
        double totalMassY = Dot(iotaY, mIotaY);
        double totalMassZ = Dot(iotaZ, mIotaZ);

        double maxLambda = eigen.Pairs.Count > 0 ? eigen.Pairs.Max(p => Math.Abs(p.Eigenvalue)) : 0.0;
        double rigidTol = Math.Max(RigidBodyEigenvalueTolerance, 1e-10 * maxLambda);

        var modes = new List<ModalModeResult>(eigen.Pairs.Count);
        var mPhi = new double[redCount];
        var fullMode = new double[context.OrderedNodes.Count * 6];
        double cumRatioX = 0.0;
        double cumRatioY = 0.0;
        double cumRatioZ = 0.0;

        for (int idx = 0; idx < eigen.Pairs.Count; idx++)
        {
            GeneralizedEigenPair pair = eigen.Pairs[idx];
            double[] phi = (double[])pair.Eigenvector.Clone();

            // Mass-normalize: phi^T * M * phi = 1
            mRed.Multiply(phi, mPhi);
            double modalMass = Dot(phi, mPhi);
            if (modalMass > 1e-30)
            {
                double invSqrtM = 1.0 / Math.Sqrt(modalMass);
                for (int r = 0; r < redCount; r++)
                {
                    phi[r] *= invSqrtM;
                }
            }

            // Deterministic sign convention: make largest-magnitude entry positive
            int maxIdx = 0;
            double maxAbs = 0.0;
            for (int r = 0; r < redCount; r++)
            {
                double abs = Math.Abs(phi[r]);
                if (abs > maxAbs)
                {
                    maxAbs = abs;
                    maxIdx = r;
                }
            }

            if (phi[maxIdx] < 0.0)
            {
                for (int r = 0; r < redCount; r++)
                {
                    phi[r] = -phi[r];
                }
            }

            double lambda = pair.Eigenvalue;
            bool isRigidBody = lambda <= rigidTol;
            double clampedLambda = isRigidBody ? 0.0 : lambda;
            double omega = Math.Sqrt(clampedLambda);
            double freqHz = omega / TwoPi;
            double periodSec = freqHz > 0.0 ? 1.0 / freqHz : double.PositiveInfinity;

            double gammaX = Dot(phi, mIotaX);
            double gammaY = Dot(phi, mIotaY);
            double gammaZ = Dot(phi, mIotaZ);

            double effMassX = gammaX * gammaX;
            double effMassY = gammaY * gammaY;
            double effMassZ = gammaZ * gammaZ;

            double ratioX = totalMassX > 1e-30 ? effMassX / totalMassX : 0.0;
            double ratioY = totalMassY > 1e-30 ? effMassY / totalMassY : 0.0;
            double ratioZ = totalMassZ > 1e-30 ? effMassZ / totalMassZ : 0.0;

            cumRatioX += ratioX;
            cumRatioY += ratioY;
            cumRatioZ += ratioZ;

            context.ConstraintMap.ExpandDisplacements(phi, fullMode);
            Dictionary<string, NodalDisplacement> modeShape = context.BuildNodalDisplacements(fullMode);

            modes.Add(new ModalModeResult
            {
                ModeNumber = idx + 1,
                Eigenvalue = clampedLambda,
                CircularFrequencyRadPerSec = omega,
                FrequencyHz = freqHz,
                PeriodSeconds = periodSec,
                IsRigidBodyMode = isRigidBody,
                ResidualNorm = pair.ResidualNorm,
                ModeShape = modeShape,
                ParticipationFactorX = gammaX,
                ParticipationFactorY = gammaY,
                ParticipationFactorZ = gammaZ,
                EffectiveModalMassXKg = effMassX,
                EffectiveModalMassYKg = effMassY,
                EffectiveModalMassZKg = effMassZ,
                MassParticipationRatioX = ratioX,
                MassParticipationRatioY = ratioY,
                MassParticipationRatioZ = ratioZ,
                ReducedEigenvector = phi,
            });
        }

        return new ModalAnalysisResult
        {
            IsSuccess = true,
            Converged = eigen.Converged,
            Iterations = eigen.Iterations,
            AppliedShift = eigen.AppliedShift,
            ValidationResult = validation,
            Diagnostics = eigen.Diagnostics,
            Modes = modes,
            TotalMassXKg = totalMassX,
            TotalMassYKg = totalMassY,
            TotalMassZKg = totalMassZ,
            CumulativeMassRatioX = cumRatioX,
            CumulativeMassRatioY = cumRatioY,
            CumulativeMassRatioZ = cumRatioZ,
            Context = context,
        };
    }

    private static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        double sum = 0.0;
        for (int i = 0; i < x.Length; i++)
        {
            sum += x[i] * y[i];
        }

        return sum;
    }
}
