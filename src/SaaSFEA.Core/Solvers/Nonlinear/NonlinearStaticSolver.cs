using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers.Nonlinear;

/// <summary>
/// Global 2D/3D iterative nonlinear static finite element solver supporting:
/// <list type="bullet">
///   <item>Second-order P-Delta analysis via consistent or string geometric stiffness (<c>K_E + K_G</c>),</item>
///   <item>Iterative tension-only and compression-only member and soil-spring status updates with oscillation guards,</item>
///   <item>Exact master-slave <see cref="RigidDiaphragm"/> kinematic constraints (<c>K_red = T_D^T * K * T_D</c>),</item>
///   <item>Direct nonlinear solving of both primary <see cref="LoadCase"/>s and factored <see cref="LoadCombination"/>s.</item>
/// </list>
/// </summary>
public static class NonlinearStaticSolver
{
    private sealed class PreparedMember
    {
        public required FrameMember Member { get; init; }
        public required Material Material { get; init; }
        public required CrossSection Section { get; init; }
        public required ElementTransformation Transform { get; init; }
        public required double ClearLengthMeters { get; init; }
        public required double PhiY { get; init; }
        public required double PhiZ { get; init; }
        public required PartialEndReleaseStiffnesses? StartPartial { get; init; }
        public required PartialEndReleaseStiffnesses? EndPartial { get; init; }
        public required double[] KElasticClear12x12 { get; init; }
        public required StaticCondensationResult ElasticCondensation { get; init; }
        public required double[] KElasticNodeLocal12x12 { get; init; }
        public required double[] KElasticGlobal12x12 { get; init; }
        public required int[] FullDofIndices12 { get; init; }
    }

    private sealed class PreparedShell
    {
        public required ShellElement Shell { get; init; }
        public required StructuralNode[] Nodes { get; init; }
        public required Material Material { get; init; }
        public required ShellLocalFrame Frame { get; init; }
        public required ShellConstitutiveMatrix Constitutive { get; init; }
        public required double[] KGlobal { get; init; }
        public required int[] FullDofIndices { get; init; }
    }

    private sealed class NonlinearSpringEntry
    {
        public required string Key { get; init; }
        public required string SupportId { get; init; }
        public required string NodeId { get; init; }
        public required int NodeIndex { get; init; }
        public required StructuralDof Dof { get; init; }
        public required int FullDofIndex { get; init; }
        public required double Stiffness { get; init; }
        public required TensionCompressionFlag Behavior { get; init; }
    }

    private sealed class LinearSupportAgg
    {
        private readonly bool[] _restrained = new bool[6];
        private readonly double[] _linearSprings = new double[6];

        public void Merge(NodalSupport s, bool nonlinearSpringsEnabled)
        {
            _restrained[0] |= s.RestrainDx;
            _restrained[1] |= s.RestrainDy;
            _restrained[2] |= s.RestrainDz;
            _restrained[3] |= s.RestrainRx;
            _restrained[4] |= s.RestrainRy;
            _restrained[5] |= s.RestrainRz;

            if (!nonlinearSpringsEnabled || s.SpringKxBehavior == TensionCompressionFlag.Both)
                _linearSprings[0] += s.SpringKxNewtonsPerMeter;
            if (!nonlinearSpringsEnabled || s.SpringKyBehavior == TensionCompressionFlag.Both)
                _linearSprings[1] += s.SpringKyNewtonsPerMeter;
            if (!nonlinearSpringsEnabled || s.SpringKzBehavior == TensionCompressionFlag.Both)
                _linearSprings[2] += s.SpringKzNewtonsPerMeter;

            _linearSprings[3] += s.SpringKrxNewtonMetersPerRad;
            _linearSprings[4] += s.SpringKryNewtonMetersPerRad;
            _linearSprings[5] += s.SpringKrzNewtonMetersPerRad;
        }

        public bool IsRestrained(StructuralDof dof) => _restrained[(int)dof];
        public double GetLinearSpring(StructuralDof dof) => _linearSprings[(int)dof];
    }

    /// <summary>
    /// Executes a nonlinear static analysis of <paramref name="model"/> for all defined
    /// <see cref="StructuralModel.LoadCases"/> and <see cref="StructuralModel.LoadCombinations"/>.
    /// Each load combination is solved directly as a combined factored load vector rather than by linear superposition.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional nonlinear solver configuration; defaults to <see cref="NonlinearSolverOptions.Default"/>.</param>
    /// <returns>A <see cref="NonlinearAnalysisResult"/> with convergence telemetry and recovered responses.</returns>
    public static NonlinearAnalysisResult Solve(
        StructuralModel model,
        NonlinearSolverOptions? options = null) =>
        Solve(model, options, progressCallback: null, CancellationToken.None);

    /// <summary>
    /// Solves all load cases and load combinations in <paramref name="model"/> using iterative
    /// nonlinear analysis, reporting per-iteration convergence telemetry and honoring cancellation.
    /// </summary>
    /// <param name="model">The structural model to analyze.</param>
    /// <param name="options">Optional nonlinear solver options.</param>
    /// <param name="progressCallback">Optional callback invoked after each nonlinear iteration.</param>
    /// <param name="cancellationToken">Token monitored between iterations and load cases.</param>
    /// <returns>Validation, convergence history, active member/spring flags, and recovered responses.</returns>
    public static NonlinearAnalysisResult Solve(
        StructuralModel model,
        NonlinearSolverOptions? options,
        Action<NonlinearProgressReport>? progressCallback,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= NonlinearSolverOptions.Default;

        ValidateOptions(options);

        ModelValidationResult validation = model.Validate();
        if (!validation.IsValid)
        {
            return new NonlinearAnalysisResult(
                IsSuccess: false,
                ValidationResult: validation,
                LoadCaseResults: new Dictionary<string, NonlinearLoadCaseResult>(),
                LoadCombinationResults: new Dictionary<string, NonlinearLoadCaseResult>());
        }

        // 1. Deterministic node ordering and index lookup.
        List<StructuralNode> orderedNodes = [.. model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal)];
        var nodeIndexLookup = new Dictionary<string, int>(orderedNodes.Count, StringComparer.Ordinal);
        for (int i = 0; i < orderedNodes.Count; i++)
        {
            nodeIndexLookup[orderedNodes[i].Id] = i;
        }

        // 2. Aggregate supports and extract nonlinear (T/C-only) translational soil springs.
        var supportByNode = new Dictionary<string, LinearSupportAgg>(StringComparer.Ordinal);
        var nonlinearSprings = new List<NonlinearSpringEntry>();

        foreach (NodalSupport sup in model.Supports.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            if (!supportByNode.TryGetValue(sup.NodeId, out LinearSupportAgg? agg))
            {
                agg = new LinearSupportAgg();
                supportByNode[sup.NodeId] = agg;
            }

            agg.Merge(sup, options.EnableTensionCompressionOnly);

            if (options.EnableTensionCompressionOnly)
            {
                int ni = nodeIndexLookup[sup.NodeId];
                TryAddNonlinearSpring(nonlinearSprings, sup, ni, StructuralDof.Dx, sup.SpringKxNewtonsPerMeter, sup.SpringKxBehavior, options.Dimension);
                TryAddNonlinearSpring(nonlinearSprings, sup, ni, StructuralDof.Dy, sup.SpringKyNewtonsPerMeter, sup.SpringKyBehavior, options.Dimension);
                TryAddNonlinearSpring(nonlinearSprings, sup, ni, StructuralDof.Dz, sup.SpringKzNewtonsPerMeter, sup.SpringKzBehavior, options.Dimension);
            }
        }

        // Remove any nonlinear spring whose DOF is also rigidly restrained on the same node.
        nonlinearSprings.RemoveAll(sp =>
            supportByNode.TryGetValue(sp.NodeId, out LinearSupportAgg? agg) && agg.IsRestrained(sp.Dof));

        var nonlinearSpringDofs = new HashSet<int>(nonlinearSprings.Select(s => s.FullDofIndex));

        // 3. Determine active unrestrained DOFs (including diaphragm master DOFs).
        var frameNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (FrameMember m in model.Members.Values)
        {
            if (m.MemberType == FrameMemberType.Frame)
            {
                frameNodes.Add(m.StartNodeId);
                frameNodes.Add(m.EndNodeId);
            }
        }

        foreach (ShellElement sh in model.Shells.Values)
        {
            for (int i = 0; i < sh.NodeIds.Count; i++)
            {
                frameNodes.Add(sh.NodeIds[i]);
            }
        }

        var forcedActiveDofs = new HashSet<(string NodeId, StructuralDof Dof)>();
        foreach (NodalLoad nl in model.NodalLoads.Values)
        {
            if (nl.Mx.NewtonMeters != 0.0) forcedActiveDofs.Add((nl.NodeId, StructuralDof.Rx));
            if (nl.My.NewtonMeters != 0.0) forcedActiveDofs.Add((nl.NodeId, StructuralDof.Ry));
            if (nl.Mz.NewtonMeters != 0.0) forcedActiveDofs.Add((nl.NodeId, StructuralDof.Rz));
        }

        if (options.EnableRigidDiaphragms)
        {
            foreach (RigidDiaphragm d in model.RigidDiaphragms.Values)
            {
                if (options.Dimension == AnalysisDimension.PlaneXY2D && d.Plane != DiaphragmPlane.XY)
                {
                    continue;
                }

                // Ensure master and slave in-plane DOFs are active so kinematic coupling always applies.
                (StructuralDof t1, StructuralDof t2, StructuralDof r) = GetDiaphragmDofs(d.Plane);
                forcedActiveDofs.Add((d.MasterNodeId, t1));
                forcedActiveDofs.Add((d.MasterNodeId, t2));
                forcedActiveDofs.Add((d.MasterNodeId, r));
                foreach (string slaveId in d.SlaveNodeIds)
                {
                    forcedActiveDofs.Add((slaveId, t1));
                    forcedActiveDofs.Add((slaveId, t2));
                    forcedActiveDofs.Add((slaveId, r));
                }
            }
        }

        var isDofActive = new bool[orderedNodes.Count * 6];
        for (int ni = 0; ni < orderedNodes.Count; ni++)
        {
            StructuralNode node = orderedNodes[ni];
            supportByNode.TryGetValue(node.Id, out LinearSupportAgg? sup);
            bool isFrameNode = frameNodes.Contains(node.Id);

            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                if (!IsDofActiveInDimension(dof, options.Dimension))
                {
                    continue;
                }

                if (sup is not null && sup.IsRestrained(dof))
                {
                    continue;
                }

                int fullIdx = (ni * 6) + d;
                bool isRotational = d >= 3;
                bool hasSpring = (sup is not null && sup.GetLinearSpring(dof) > 0.0) || nonlinearSpringDofs.Contains(fullIdx);
                if (isRotational && !isFrameNode && !hasSpring && !forcedActiveDofs.Contains((node.Id, dof)))
                {
                    continue;
                }

                isDofActive[fullIdx] = true;
            }
        }

        // 4. Build exact master-slave rigid diaphragm transformation map.
        RigidDiaphragmConstraintMap constraintMap = RigidDiaphragmConstraintMap.Build(
            model,
            orderedNodes,
            nodeIndexLookup,
            isDofActive,
            options.EnableRigidDiaphragms,
            options.Dimension);

        // 5. Prepare elastic member and shell data.
        List<PreparedMember> preparedMembers = PrepareMembers(model, nodeIndexLookup, options);
        List<PreparedShell> preparedShells = PrepareShells(model, nodeIndexLookup);

        // Group loads by LoadCaseId for O(1) lookup.
        Dictionary<string, List<NodalLoad>> nodalLoadsByCase = model.NodalLoads.Values
            .GroupBy(l => l.LoadCaseId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        Dictionary<(string, string), List<MemberPointLoad>> pointLoadsByCaseMember = model.MemberPointLoads.Values
            .GroupBy(l => (l.LoadCaseId, l.MemberId))
            .ToDictionary(g => g.Key, g => g.ToList());

        Dictionary<(string, string), List<MemberDistributedLoad>> distLoadsByCaseMember = model.MemberDistributedLoads.Values
            .GroupBy(l => (l.LoadCaseId, l.MemberId))
            .ToDictionary(g => g.Key, g => g.ToList());

        Dictionary<(string, string), List<MemberThermalLoad>> thermalLoadsByCaseMember = model.MemberThermalLoads.Values
            .GroupBy(l => (l.LoadCaseId, l.MemberId))
            .ToDictionary(g => g.Key, g => g.ToList());

        Dictionary<(string, string), List<AreaPressureLoad>> areaLoadsByCaseShell = model.AreaPressureLoads.Values
            .GroupBy(l => (l.LoadCaseId, l.ShellId))
            .ToDictionary(g => g.Key, g => g.ToList());

        // 6. Solve each primary load case.
        var loadCaseResults = new Dictionary<string, NonlinearLoadCaseResult>(model.LoadCases.Count, StringComparer.Ordinal);
        bool allSucceeded = true;
        int totalCases = model.LoadCases.Count + model.LoadCombinations.Count;
        int caseIndex = 0;

        foreach (LoadCase lc in model.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            caseIndex++;

            NonlinearLoadCaseResult res = SolveSingleCase(
                lc.Id,
                [new LoadCaseFactor(lc.Id, 1.0)],
                model,
                orderedNodes,
                nodeIndexLookup,
                supportByNode,
                nonlinearSprings,
                constraintMap,
                preparedMembers,
                preparedShells,
                nodalLoadsByCase,
                pointLoadsByCaseMember,
                distLoadsByCaseMember,
                thermalLoadsByCaseMember,
                areaLoadsByCaseShell,
                options,
                caseIndex,
                totalCases,
                isCombination: false,
                progressCallback,
                cancellationToken);

            loadCaseResults[lc.Id] = res;
            if (!res.IsSuccess)
            {
                allSucceeded = false;
            }
        }

        // 7. Solve each load combination directly (no linear superposition for nonlinear analysis).
        var comboResults = new Dictionary<string, NonlinearLoadCaseResult>(model.LoadCombinations.Count, StringComparer.Ordinal);
        foreach (LoadCombination combo in model.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            caseIndex++;

            NonlinearLoadCaseResult res = SolveSingleCase(
                combo.Id,
                combo.Factors,
                model,
                orderedNodes,
                nodeIndexLookup,
                supportByNode,
                nonlinearSprings,
                constraintMap,
                preparedMembers,
                preparedShells,
                nodalLoadsByCase,
                pointLoadsByCaseMember,
                distLoadsByCaseMember,
                thermalLoadsByCaseMember,
                areaLoadsByCaseShell,
                options,
                caseIndex,
                totalCases,
                isCombination: true,
                progressCallback,
                cancellationToken);

            comboResults[combo.Id] = res;
            if (!res.IsSuccess)
            {
                allSucceeded = false;
            }
        }

        return new NonlinearAnalysisResult(
            IsSuccess: allSucceeded,
            ValidationResult: validation,
            LoadCaseResults: loadCaseResults,
            LoadCombinationResults: comboResults);
    }

    private static NonlinearLoadCaseResult SolveSingleCase(
        string caseId,
        IReadOnlyList<LoadCaseFactor> factors,
        StructuralModel model,
        List<StructuralNode> orderedNodes,
        Dictionary<string, int> nodeIndexLookup,
        Dictionary<string, LinearSupportAgg> supportByNode,
        List<NonlinearSpringEntry> nonlinearSprings,
        RigidDiaphragmConstraintMap constraintMap,
        List<PreparedMember> preparedMembers,
        List<PreparedShell> preparedShells,
        Dictionary<string, List<NodalLoad>> nodalLoadsByCase,
        Dictionary<(string, string), List<MemberPointLoad>> pointLoadsByCaseMember,
        Dictionary<(string, string), List<MemberDistributedLoad>> distLoadsByCaseMember,
        Dictionary<(string, string), List<MemberThermalLoad>> thermalLoadsByCaseMember,
        Dictionary<(string, string), List<AreaPressureLoad>> areaLoadsByCaseShell,
        NonlinearSolverOptions options,
        int caseIndex,
        int totalCases,
        bool isCombination,
        Action<NonlinearProgressReport>? progressCallback,
        CancellationToken cancellationToken)
    {
        int fullDofCount = orderedNodes.Count * 6;
        int reducedDofCount = constraintMap.ReducedDofCount;
        int memberCount = preparedMembers.Count;
        int shellCount = preparedShells.Count;
        int nlSpringCount = nonlinearSprings.Count;

        // Precompute combined factored nodal loads, member fixed-end forces, and shell equivalent nodal loads.
        var nodalAppliedGlobal = new double[fullDofCount];
        foreach (LoadCaseFactor f in factors)
        {
            if (f.Factor == 0.0) continue;
            if (nodalLoadsByCase.TryGetValue(f.LoadCaseId, out List<NodalLoad>? caseNodalLoads))
            {
                foreach (NodalLoad nl in caseNodalLoads)
                {
                    int nBase = nodeIndexLookup[nl.NodeId] * 6;
                    double s = f.Factor;
                    nodalAppliedGlobal[nBase + 0] += s * nl.Fx.Newtons;
                    nodalAppliedGlobal[nBase + 1] += s * nl.Fy.Newtons;
                    nodalAppliedGlobal[nBase + 2] += s * nl.Fz.Newtons;
                    nodalAppliedGlobal[nBase + 3] += s * nl.Mx.NewtonMeters;
                    nodalAppliedGlobal[nBase + 4] += s * nl.My.NewtonMeters;
                    nodalAppliedGlobal[nBase + 5] += s * nl.Mz.NewtonMeters;
                }
            }
        }

        var resolvedByMember = new ResolvedMemberLoads[memberCount];
        var f0ClearByMember = new double[memberCount][];
        var f0RigidByMember = new double[memberCount][];
        var f0ElasticNodeLocalByMember = new double[memberCount][];
        var f0ElasticGlobalByMember = new double[memberCount][];

        Span<double> tmpF0Clear = stackalloc double[12];
        Span<double> tmpF0Rigid = stackalloc double[12];
        Span<double> tmpF0Cond = stackalloc double[12];
        Span<double> tmpF0NodeLocal = stackalloc double[12];

        for (int ei = 0; ei < memberCount; ei++)
        {
            PreparedMember pm = preparedMembers[ei];
            var combinedPoints = new List<LocalPointLoad>();
            var combinedDists = new List<LocalDistributedLoad>();
            double combinedDeltaT = 0.0;
            double combinedGradY = 0.0;
            double combinedGradZ = 0.0;
            var f0ClearSum = new double[12];
            var f0RigidSum = new double[12];

            foreach (LoadCaseFactor f in factors)
            {
                if (f.Factor == 0.0) continue;
                LoadCase lc = model.LoadCases[f.LoadCaseId];
                var key = (lc.Id, pm.Member.Id);

                IEnumerable<MemberPointLoad> pLoads = pointLoadsByCaseMember.TryGetValue(key, out var pl) ? pl : [];
                IEnumerable<MemberDistributedLoad> dLoads = distLoadsByCaseMember.TryGetValue(key, out var dl) ? dl : [];
                IEnumerable<MemberThermalLoad> tLoads = thermalLoadsByCaseMember.TryGetValue(key, out var tl) ? tl : [];

                ResolvedMemberLoads resolved = FixedEndForces.ResolveLoads(
                    pm.Member,
                    pm.Material,
                    pm.Section,
                    pm.Transform,
                    lc,
                    model.Metadata.GravityMetersPerSecondSquared,
                    pLoads,
                    dLoads,
                    tLoads);

                double s = f.Factor;
                foreach (LocalPointLoad lp in resolved.PointLoads)
                {
                    combinedPoints.Add(new LocalPointLoad(
                        lp.PositionMeters,
                        s * lp.Px, s * lp.Py, s * lp.Pz,
                        s * lp.Mx, s * lp.My, s * lp.Mz));
                }

                foreach (LocalDistributedLoad ld in resolved.DistributedLoads)
                {
                    combinedDists.Add(new LocalDistributedLoad(
                        ld.StartPositionMeters, ld.EndPositionMeters,
                        s * ld.QxStart, s * ld.QxEnd,
                        s * ld.QyStart, s * ld.QyEnd,
                        s * ld.QzStart, s * ld.QzEnd));
                }

                combinedDeltaT += s * resolved.UniformDeltaTKelvin;
                combinedGradY += s * resolved.GradientYKelvinPerMeter;
                combinedGradZ += s * resolved.GradientZKelvinPerMeter;

                FixedEndForces.ComputeClearSpanFixedEndForces(
                    resolved,
                    pm.Member.MemberType,
                    pm.Transform.LengthMeters,
                    pm.Member.RigidOffsets.StartOffset.Meters,
                    pm.Member.RigidOffsets.EndOffset.Meters,
                    pm.Material.LongitudinalElasticModulus.Pascals,
                    pm.Section.Area.SquareMeters,
                    pm.Section.InertiaY.MetersToFourth,
                    pm.Section.InertiaZ.MetersToFourth,
                    pm.Material.LongitudinalThermalExpansion,
                    pm.PhiY,
                    pm.PhiZ,
                    tmpF0Clear,
                    tmpF0Rigid);

                for (int k = 0; k < 12; k++)
                {
                    f0ClearSum[k] += s * tmpF0Clear[k];
                    f0RigidSum[k] += s * tmpF0Rigid[k];
                }
            }

            resolvedByMember[ei] = new ResolvedMemberLoads(
                combinedPoints, combinedDists, combinedDeltaT, combinedGradY, combinedGradZ);
            f0ClearByMember[ei] = f0ClearSum;
            f0RigidByMember[ei] = f0RigidSum;

            pm.ElasticCondensation.CondenseForceVector(f0ClearSum, tmpF0Cond);
            RigidOffsetTransformation.TransformForceVector12(
                tmpF0Cond,
                pm.Member.RigidOffsets.StartOffset.Meters,
                pm.Member.RigidOffsets.EndOffset.Meters,
                tmpF0NodeLocal);
            for (int k = 0; k < 12; k++)
            {
                tmpF0NodeLocal[k] += f0RigidSum[k];
            }

            f0ElasticNodeLocalByMember[ei] = tmpF0NodeLocal.ToArray();
            var f0Global = new double[12];
            pm.Transform.LocalToGlobalVector12(tmpF0NodeLocal, f0Global);
            f0ElasticGlobalByMember[ei] = f0Global;
        }

        var fEqGlobalByShell = new double[shellCount][];
        for (int si = 0; si < shellCount; si++)
        {
            PreparedShell ps = preparedShells[si];
            int nDofs = ps.Nodes.Length * 6;
            var fEqSum = new double[nDofs];
            var fEqTmp = new double[nDofs];

            foreach (LoadCaseFactor f in factors)
            {
                if (f.Factor == 0.0) continue;
                LoadCase lc = model.LoadCases[f.LoadCaseId];
                var key = (lc.Id, ps.Shell.Id);
                IEnumerable<AreaPressureLoad> aLoads = areaLoadsByCaseShell.TryGetValue(key, out var al) ? al : [];

                ShellLoadVectors.ComputeEquivalentNodalLoadsGlobal(
                    ps.Shell,
                    ps.Nodes,
                    ps.Frame,
                    ps.Material,
                    lc,
                    model.Metadata.GravityMetersPerSecondSquared,
                    aLoads,
                    fEqTmp);

                double s = f.Factor;
                for (int k = 0; k < nDofs; k++)
                {
                    fEqSum[k] += s * fEqTmp[k];
                }
            }

            fEqGlobalByShell[si] = fEqSum;
        }

        // Iterative nonlinear state arrays.
        var memberActive = new bool[memberCount];
        Array.Fill(memberActive, true);
        var springActive = new bool[nlSpringCount];
        Array.Fill(springActive, true);

        var axialForces = new double[memberCount];
        var prevAxialForces = new double[memberCount];
        var fullDisp = new double[fullDofCount];
        var prevFullDisp = new double[fullDofCount];
        var reducedRhs = new double[reducedDofCount];
        var reducedDisp = new double[reducedDofCount];

        // Per-iteration element total stiffnesses (saved from final iteration for exact post-processing).
        var currentKNodeLocal = new double[memberCount][];
        var currentCondensation = new StaticCondensationResult[memberCount];
        var currentF0NodeLocal = new double[memberCount][];

        var history = new List<NonlinearIterationRecord>();
        var seenStatusHashes = new HashSet<string>(StringComparer.Ordinal);

        bool hasAnyNonlinearMember = options.EnableTensionCompressionOnly &&
            preparedMembers.Any(m => m.Member.TensionCompressionFlag != TensionCompressionFlag.Both);
        bool hasAnyNonlinearSpring = options.EnableTensionCompressionOnly && nlSpringCount > 0;
        bool isLinearOnly = !options.EnablePDelta && !hasAnyNonlinearMember && !hasAnyNonlinearSpring;

        bool converged = false;
        double lastRelDisp = double.PositiveInfinity;
        double lastRelAxial = double.PositiveInfinity;
        double lastSolveResidual = 0.0;
        IReadOnlyList<SolverDiagnostic> lastDiagnostics = [];

        Span<double> kClearTotal = stackalloc double[144];
        Span<double> kGeomClear = stackalloc double[144];
        Span<double> kNodeLocalSpan = stackalloc double[144];
        Span<double> kGlobalSpan = stackalloc double[144];
        Span<double> f0GlobalSpan = stackalloc double[12];
        Span<double> dElemGlobal = stackalloc double[12];
        Span<double> dElemNodeLocal = stackalloc double[12];
        Span<double> fEndNodeLocal = stackalloc double[12];
        Span<double> emptyF0 = [];

        int initialTriplets = Math.Max((memberCount * 144) + (shellCount * 576) + nlSpringCount, 64);

        for (int iter = 1; iter <= options.MaxIterations; iter++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Copy(fullDisp, prevFullDisp, fullDofCount);
            Array.Copy(axialForces, prevAxialForces, memberCount);
            Array.Clear(reducedRhs);

            var coo = new CooMatrixBuilder(reducedDofCount, reducedDofCount, initialTriplets);

            // A. Assemble nodal applied loads into reduced RHS.
            for (int fullIdx = 0; fullIdx < fullDofCount; fullIdx++)
            {
                if (nodalAppliedGlobal[fullIdx] != 0.0)
                {
                    constraintMap.AccumulateRhs(reducedRhs, fullIdx, nodalAppliedGlobal[fullIdx]);
                }
            }

            // B. Assemble active frame/truss members (K_E + K_G) and equivalent nodal loads.
            for (int ei = 0; ei < memberCount; ei++)
            {
                PreparedMember pm = preparedMembers[ei];
                bool isActive = memberActive[ei];

                if (!isActive && options.InactiveMemberStiffnessFactor <= 0.0)
                {
                    currentKNodeLocal[ei] = pm.KElasticNodeLocal12x12;
                    currentCondensation[ei] = pm.ElasticCondensation;
                    currentF0NodeLocal[ei] = f0ElasticNodeLocalByMember[ei];
                    continue;
                }

                double nAxial = (options.EnablePDelta && iter > 1 && isActive) ? axialForces[ei] : 0.0;
                double[] kNodeLocalArr;
                StaticCondensationResult cond;
                double[] f0NodeLocalArr;

                if (nAxial != 0.0)
                {
                    pm.KElasticClear12x12.AsSpan().CopyTo(kClearTotal);
                    if (pm.Member.MemberType == FrameMemberType.Truss)
                    {
                        GeometricStiffnessMatrix.BuildLocalStringStiffness3D(nAxial, pm.ClearLengthMeters, kGeomClear);
                    }
                    else
                    {
                        GeometricStiffnessMatrix.BuildLocalFrameGeometricStiffness3D(
                            nAxial, pm.ClearLengthMeters, kGeomClear, options.PDeltaFormulation);
                    }

                    for (int k = 0; k < 144; k++)
                    {
                        kClearTotal[k] += kGeomClear[k];
                    }

                    cond = pm.Member.MemberType == FrameMemberType.Truss
                        ? StaticCondensation.Condense(kClearTotal, emptyF0, EndReleases.Fixed, EndReleases.Fixed)
                        : StaticCondensation.Condense(
                            kClearTotal, emptyF0, pm.Member.StartReleases, pm.Member.EndReleases, pm.StartPartial, pm.EndPartial);

                    kNodeLocalArr = new double[144];
                    RigidOffsetTransformation.TransformStiffness12x12(
                        cond.CondensedStiffness,
                        pm.Member.RigidOffsets.StartOffset.Meters,
                        pm.Member.RigidOffsets.EndOffset.Meters,
                        kNodeLocalArr);

                    pm.Transform.TransformStiffnessToGlobal12x12(kNodeLocalArr, kGlobalSpan);

                    // Re-condense clear-span fixed-end forces with K_E + K_G condensation when end releases exist.
                    if (pm.Member.MemberType == FrameMemberType.Frame &&
                        (pm.Member.StartReleases.HasAnyRelease || pm.Member.EndReleases.HasAnyRelease))
                    {
                        cond.CondenseForceVector(f0ClearByMember[ei], tmpF0Cond);
                        RigidOffsetTransformation.TransformForceVector12(
                            tmpF0Cond,
                            pm.Member.RigidOffsets.StartOffset.Meters,
                            pm.Member.RigidOffsets.EndOffset.Meters,
                            tmpF0NodeLocal);
                        for (int k = 0; k < 12; k++)
                        {
                            tmpF0NodeLocal[k] += f0RigidByMember[ei][k];
                        }

                        f0NodeLocalArr = tmpF0NodeLocal.ToArray();
                        pm.Transform.LocalToGlobalVector12(f0NodeLocalArr, f0GlobalSpan);
                    }
                    else
                    {
                        f0NodeLocalArr = f0ElasticNodeLocalByMember[ei];
                        f0ElasticGlobalByMember[ei].AsSpan().CopyTo(f0GlobalSpan);
                    }
                }
                else
                {
                    cond = pm.ElasticCondensation;
                    kNodeLocalArr = pm.KElasticNodeLocal12x12;
                    pm.KElasticGlobal12x12.AsSpan().CopyTo(kGlobalSpan);
                    f0NodeLocalArr = f0ElasticNodeLocalByMember[ei];
                    f0ElasticGlobalByMember[ei].AsSpan().CopyTo(f0GlobalSpan);
                }

                if (!isActive)
                {
                    double scale = options.InactiveMemberStiffnessFactor;
                    for (int k = 0; k < 144; k++)
                    {
                        kGlobalSpan[k] *= scale;
                    }
                }
                else
                {
                    for (int k = 0; k < 12; k++)
                    {
                        constraintMap.AccumulateRhs(reducedRhs, pm.FullDofIndices12[k], -f0GlobalSpan[k]);
                    }
                }

                constraintMap.AssembleElementStiffness(coo, pm.FullDofIndices12, kGlobalSpan);

                currentKNodeLocal[ei] = kNodeLocalArr;
                currentCondensation[ei] = cond;
                currentF0NodeLocal[ei] = f0NodeLocalArr;
            }

            // C. Assemble shell elements and equivalent nodal loads.
            for (int si = 0; si < shellCount; si++)
            {
                PreparedShell ps = preparedShells[si];
                constraintMap.AssembleElementStiffness(coo, ps.FullDofIndices, ps.KGlobal);

                double[] fEq = fEqGlobalByShell[si];
                for (int k = 0; k < fEq.Length; k++)
                {
                    constraintMap.AccumulateRhs(reducedRhs, ps.FullDofIndices[k], fEq[k]);
                }
            }

            // D. Assemble linear support springs and active nonlinear soil springs.
            foreach ((string nodeId, LinearSupportAgg sup) in supportByNode)
            {
                int nBase = nodeIndexLookup[nodeId] * 6;
                for (int d = 0; d < 6; d++)
                {
                    double ks = sup.GetLinearSpring((StructuralDof)d);
                    if (ks > 0.0)
                    {
                        constraintMap.AssembleDiagonalSpring(coo, nBase + d, ks);
                    }
                }
            }

            for (int spi = 0; spi < nlSpringCount; spi++)
            {
                if (springActive[spi])
                {
                    NonlinearSpringEntry sp = nonlinearSprings[spi];
                    constraintMap.AssembleDiagonalSpring(coo, sp.FullDofIndex, sp.Stiffness);
                }
            }

            // E. Factorize and solve reduced system K_red * d_red = F_red.
            CsrMatrix kRed = coo.ToCsr();
            SparseFactorization factorization = SparseDirectSolver.Factorize(
                kRed, constraintMap.ReducedDofMap, options.SparseSolverOptions);

            if (factorization.HasFatalFailure)
            {
                lastDiagnostics = factorization.Diagnostics;
                return BuildFailedCaseResult(caseId, iter, lastRelDisp, lastRelAxial, lastDiagnostics, memberActive, preparedMembers, springActive, nonlinearSprings, history);
            }

            Array.Clear(reducedDisp);
            SparseSolveResult solveResult = factorization.Solve(reducedRhs, reducedDisp);
            lastDiagnostics = solveResult.Diagnostics;
            lastSolveResidual = solveResult.RelativeResidualNorm;

            if (!solveResult.IsSuccess)
            {
                return BuildFailedCaseResult(caseId, iter, lastRelDisp, lastRelAxial, lastDiagnostics, memberActive, preparedMembers, springActive, nonlinearSprings, history);
            }

            // F. Expand reduced displacements to full 6-DOF nodal displacements via T_D.
            constraintMap.ExpandDisplacements(reducedDisp, fullDisp);

            // G. Recover member axial forces and evaluate tension/compression-only status changes.
            var memberFlipCandidates = new List<(int Index, bool DesiredActive, double ViolationMagnitude)>();
            var springFlipCandidates = new List<(int Index, bool DesiredActive, double ViolationMagnitude)>();

            for (int ei = 0; ei < memberCount; ei++)
            {
                PreparedMember pm = preparedMembers[ei];
                GatherElementGlobalDisplacements(fullDisp, pm.FullDofIndices12, dElemGlobal);
                pm.Transform.GlobalToLocalVector12(dElemGlobal, dElemNodeLocal);

                if (memberActive[ei])
                {
                    Multiply12x12PlusVec(currentKNodeLocal[ei], dElemNodeLocal, currentF0NodeLocal[ei], fEndNodeLocal);
                    double nAxial = 0.5 * (-fEndNodeLocal[0] + fEndNodeLocal[6]);
                    axialForces[ei] = nAxial;

                    if (options.EnableTensionCompressionOnly)
                    {
                        if (pm.Member.TensionCompressionFlag == TensionCompressionFlag.TensionOnly &&
                            nAxial < -options.StatusZeroToleranceNewtons)
                        {
                            memberFlipCandidates.Add((ei, false, -nAxial));
                        }
                        else if (pm.Member.TensionCompressionFlag == TensionCompressionFlag.CompressionOnly &&
                                 nAxial > options.StatusZeroToleranceNewtons)
                        {
                            memberFlipCandidates.Add((ei, false, nAxial));
                        }
                    }
                }
                else
                {
                    axialForces[ei] = 0.0;

                    // Evaluate trial elastic axial force from current nodal displacements to check reactivation.
                    Multiply12x12PlusVec(pm.KElasticNodeLocal12x12, dElemNodeLocal, f0ElasticNodeLocalByMember[ei], fEndNodeLocal);
                    double nTrial = 0.5 * (-fEndNodeLocal[0] + fEndNodeLocal[6]);

                    if (pm.Member.TensionCompressionFlag == TensionCompressionFlag.TensionOnly &&
                        nTrial > options.StatusZeroToleranceNewtons)
                    {
                        memberFlipCandidates.Add((ei, true, nTrial));
                    }
                    else if (pm.Member.TensionCompressionFlag == TensionCompressionFlag.CompressionOnly &&
                             nTrial < -options.StatusZeroToleranceNewtons)
                    {
                        memberFlipCandidates.Add((ei, true, -nTrial));
                    }
                }
            }

            if (options.EnableTensionCompressionOnly)
            {
                for (int spi = 0; spi < nlSpringCount; spi++)
                {
                    NonlinearSpringEntry sp = nonlinearSprings[spi];
                    double u = fullDisp[sp.FullDofIndex];
                    double trialReaction = -sp.Stiffness * u;

                    bool desiredActive = sp.Behavior switch
                    {
                        // Compression-only soil spring: active when bearing (R >= 0, u <= 0); uplifts when R < -tol (u > +tol/k).
                        TensionCompressionFlag.CompressionOnly => trialReaction >= -options.StatusZeroToleranceNewtons,
                        // Tension-only tie-down spring: active when pulling down (R <= 0, u >= 0); slack when R > +tol (u < -tol/k).
                        TensionCompressionFlag.TensionOnly => trialReaction <= options.StatusZeroToleranceNewtons,
                        _ => true,
                    };

                    if (desiredActive != springActive[spi])
                    {
                        springFlipCandidates.Add((spi, desiredActive, Math.Abs(trialReaction)));
                    }
                }
            }

            int statusChanges = memberFlipCandidates.Count + springFlipCandidates.Count;

            // Compute convergence norms.
            double dispDiffNorm = 0.0;
            double dispNorm = 0.0;
            for (int i = 0; i < fullDofCount; i++)
            {
                double diff = fullDisp[i] - prevFullDisp[i];
                dispDiffNorm += diff * diff;
                dispNorm += fullDisp[i] * fullDisp[i];
            }

            lastRelDisp = Math.Sqrt(dispDiffNorm) / Math.Max(Math.Sqrt(dispNorm), 1e-12);

            double maxAxialDiff = 0.0;
            double maxAxialMag = 0.0;
            for (int ei = 0; ei < memberCount; ei++)
            {
                double dN = Math.Abs(axialForces[ei] - prevAxialForces[ei]);
                if (dN > maxAxialDiff) maxAxialDiff = dN;
                double mN = Math.Abs(axialForces[ei]);
                if (mN > maxAxialMag) maxAxialMag = mN;
            }

            lastRelAxial = maxAxialDiff / Math.Max(maxAxialMag, 1.0);

            history.Add(new NonlinearIterationRecord(iter, lastRelDisp, lastRelAxial, statusChanges));

            // Check convergence.
            bool iterConverged = false;
            if (statusChanges == 0)
            {
                bool pDeltaNeeded = options.EnablePDelta && maxAxialMag > 0.0;
                if (isLinearOnly ||
                    (iter == 1 && !pDeltaNeeded) ||
                    (iter >= 2 && lastRelDisp <= options.DisplacementTolerance && lastRelAxial <= options.AxialForceTolerance))
                {
                    iterConverged = true;
                    converged = true;
                }
            }

            progressCallback?.Invoke(new NonlinearProgressReport(
                caseIndex,
                totalCases,
                caseId,
                isCombination,
                iter,
                options.MaxIterations,
                lastRelDisp,
                lastRelAxial,
                statusChanges,
                iterConverged));

            if (iterConverged)
            {
                break;
            }

            if (statusChanges != 0)
            {
                // Apply status updates with oscillation guard: if flipping all candidates produces a previously
                // visited state, flip only the single candidate with largest violation magnitude.
                string proposedHash = ComputeProposedStatusHash(memberActive, springActive, memberFlipCandidates, springFlipCandidates);
                if (seenStatusHashes.Add(proposedHash))
                {
                    foreach (var c in memberFlipCandidates) memberActive[c.Index] = c.DesiredActive;
                    foreach (var c in springFlipCandidates) springActive[c.Index] = c.DesiredActive;
                }
                else
                {
                    // Single-element damped update to break cycling.
                    double maxMemberV = memberFlipCandidates.Count > 0 ? memberFlipCandidates.Max(c => c.ViolationMagnitude) : -1.0;
                    double maxSpringV = springFlipCandidates.Count > 0 ? springFlipCandidates.Max(c => c.ViolationMagnitude) : -1.0;
                    if (maxMemberV >= maxSpringV && memberFlipCandidates.Count > 0)
                    {
                        var best = memberFlipCandidates.OrderByDescending(c => c.ViolationMagnitude).First();
                        memberActive[best.Index] = best.DesiredActive;
                    }
                    else if (springFlipCandidates.Count > 0)
                    {
                        var best = springFlipCandidates.OrderByDescending(c => c.ViolationMagnitude).First();
                        springActive[best.Index] = best.DesiredActive;
                    }
                }
            }
        }

        // H. Post-process final converged (or final-iteration) state into LoadCaseResult.
        LoadCaseResult loadCaseResult = RecoverFinalResults(
            caseId,
            converged,
            lastSolveResidual,
            lastDiagnostics,
            orderedNodes,
            nodeIndexLookup,
            supportByNode,
            nonlinearSprings,
            springActive,
            preparedMembers,
            memberActive,
            currentKNodeLocal,
            currentCondensation,
            currentF0NodeLocal,
            f0ClearByMember,
            resolvedByMember,
            axialForces,
            preparedShells,
            fEqGlobalByShell,
            fullDisp,
            nodalAppliedGlobal,
            options);

        var memberStateDict = new Dictionary<string, bool>(memberCount, StringComparer.Ordinal);
        for (int ei = 0; ei < memberCount; ei++)
        {
            memberStateDict[preparedMembers[ei].Member.Id] = memberActive[ei];
        }

        var springStateDict = new Dictionary<string, bool>(nlSpringCount, StringComparer.Ordinal);
        for (int spi = 0; spi < nlSpringCount; spi++)
        {
            springStateDict[nonlinearSprings[spi].Key] = springActive[spi];
        }

        return new NonlinearLoadCaseResult(
            LoadCaseId: caseId,
            IsSuccess: converged,
            Converged: converged,
            IterationCount: history.Count,
            FinalRelativeDisplacementChange: lastRelDisp,
            FinalRelativeAxialForceChange: lastRelAxial,
            Result: loadCaseResult,
            MemberActiveStates: memberStateDict,
            SupportSpringActiveStates: springStateDict,
            IterationHistory: history);
    }

    private static LoadCaseResult RecoverFinalResults(
        string caseId,
        bool isSuccess,
        double relativeResidualNorm,
        IReadOnlyList<SolverDiagnostic> diagnostics,
        List<StructuralNode> orderedNodes,
        Dictionary<string, int> nodeIndexLookup,
        Dictionary<string, LinearSupportAgg> supportByNode,
        List<NonlinearSpringEntry> nonlinearSprings,
        bool[] springActive,
        List<PreparedMember> preparedMembers,
        bool[] memberActive,
        double[][] currentKNodeLocal,
        StaticCondensationResult[] currentCondensation,
        double[][] currentF0NodeLocal,
        double[][] f0ClearByMember,
        ResolvedMemberLoads[] resolvedByMember,
        double[] axialForces,
        List<PreparedShell> preparedShells,
        double[][] fEqGlobalByShell,
        double[] fullDisp,
        double[] nodalAppliedGlobal,
        NonlinearSolverOptions options)
    {
        int nodeCount = orderedNodes.Count;
        var nodalInternalGlobal = new double[nodeCount * 6];

        var displacements = new Dictionary<string, NodalDisplacement>(nodeCount, StringComparer.Ordinal);
        for (int ni = 0; ni < nodeCount; ni++)
        {
            string nodeId = orderedNodes[ni].Id;
            int b = ni * 6;
            displacements[nodeId] = new NodalDisplacement(
                nodeId,
                Length.FromMeters(fullDisp[b + 0]),
                Length.FromMeters(fullDisp[b + 1]),
                Length.FromMeters(fullDisp[b + 2]),
                Angle.FromRadians(fullDisp[b + 3]),
                Angle.FromRadians(fullDisp[b + 4]),
                Angle.FromRadians(fullDisp[b + 5]));
        }

        var memberResults = new Dictionary<string, MemberResult>(preparedMembers.Count, StringComparer.Ordinal);
        Span<double> dElemGlobal = stackalloc double[12];
        Span<double> dElemNodeLocal = stackalloc double[12];
        Span<double> dElemClearNodal = stackalloc double[12];
        Span<double> dElemClearFull = stackalloc double[12];
        Span<double> fEndNodeLocal = stackalloc double[12];
        Span<double> fEndGlobal = stackalloc double[12];

        for (int ei = 0; ei < preparedMembers.Count; ei++)
        {
            PreparedMember pm = preparedMembers[ei];
            GatherElementGlobalDisplacements(fullDisp, pm.FullDofIndices12, dElemGlobal);
            pm.Transform.GlobalToLocalVector12(dElemGlobal, dElemNodeLocal);

            if (!memberActive[ei])
            {
                memberResults[pm.Member.Id] = BuildInactiveMemberResult(
                    pm.Member.Id, pm.Transform.LengthMeters, dElemNodeLocal, options.MemberStations);
                continue;
            }

            Multiply12x12PlusVec(currentKNodeLocal[ei], dElemNodeLocal, currentF0NodeLocal[ei], fEndNodeLocal);
            pm.Transform.LocalToGlobalVector12(fEndNodeLocal, fEndGlobal);

            int startBase = nodeIndexLookup[pm.Member.StartNodeId] * 6;
            int endBase = nodeIndexLookup[pm.Member.EndNodeId] * 6;
            for (int d = 0; d < 6; d++)
            {
                nodalInternalGlobal[startBase + d] += fEndGlobal[d];
                nodalInternalGlobal[endBase + d] += fEndGlobal[6 + d];
            }

            RigidOffsetTransformation.TransformDisplacementVector12(
                dElemNodeLocal,
                pm.Member.RigidOffsets.StartOffset.Meters,
                pm.Member.RigidOffsets.EndOffset.Meters,
                dElemClearNodal);

            currentCondensation[ei].RecoverElementDisplacements(
                dElemClearNodal,
                f0ClearByMember[ei],
                dElemClearFull);

            MemberResult recovered = MemberForceRecovery.Recover(
                pm.Member.Id,
                pm.Member.MemberType,
                pm.Transform.LengthMeters,
                pm.Member.RigidOffsets.StartOffset.Meters,
                pm.Member.RigidOffsets.EndOffset.Meters,
                pm.Material.LongitudinalElasticModulus.Pascals,
                pm.Material.EffectiveShearModulus.Pascals,
                pm.Section.Area.SquareMeters,
                pm.Section.InertiaY.MetersToFourth,
                pm.Section.InertiaZ.MetersToFourth,
                pm.Section.ShearAreaY.SquareMeters,
                pm.Section.ShearAreaZ.SquareMeters,
                pm.Material.LongitudinalThermalExpansion,
                pm.PhiY,
                pm.PhiZ,
                dElemNodeLocal,
                dElemClearFull,
                fEndNodeLocal,
                f0ClearByMember[ei],
                resolvedByMember[ei],
                options.MemberStations);

            // Include exact second-order P-Delta / P-delta moment contribution along stations:
            // Mz_2nd(x) = Mz_1st(x) + N * (v(x) - v(0)),  My_2nd(x) = My_1st(x) - N * (w(x) - w(0)).
            if (options.EnablePDelta && pm.Member.MemberType == FrameMemberType.Frame && axialForces[ei] != 0.0)
            {
                double nAxial = axialForces[ei];
                double v0 = recovered.Stations[0].LocalV.Meters;
                double w0 = recovered.Stations[0].LocalW.Meters;
                var adjusted = new MemberStationResult[recovered.Stations.Count];
                for (int s = 0; s < recovered.Stations.Count; s++)
                {
                    MemberStationResult st = recovered.Stations[s];
                    double mz2 = st.MomentZ.NewtonMeters + (nAxial * (st.LocalV.Meters - v0));
                    double my2 = st.MomentY.NewtonMeters - (nAxial * (st.LocalW.Meters - w0));
                    adjusted[s] = st with
                    {
                        MomentY = Moment.FromNewtonMeters(my2),
                        MomentZ = Moment.FromNewtonMeters(mz2),
                    };
                }

                recovered = new MemberResult(recovered.MemberId, recovered.Length, recovered.EndForces, adjusted);
            }

            memberResults[pm.Member.Id] = recovered;
        }

        // Shell stress recovery & internal force accumulation.
        var shellResults = new Dictionary<string, ShellElementResult>(preparedShells.Count, StringComparer.Ordinal);
        Span<double> dShellGlobal24 = stackalloc double[24];
        Span<double> dShellLocal24 = stackalloc double[24];

        for (int si = 0; si < preparedShells.Count; si++)
        {
            PreparedShell ps = preparedShells[si];
            int nNodes = ps.Nodes.Length;
            int nDofs = nNodes * 6;
            Span<double> dGlobal = dShellGlobal24[..nDofs];
            Span<double> dLocal = dShellLocal24[..nDofs];

            for (int k = 0; k < nDofs; k++)
            {
                dGlobal[k] = fullDisp[ps.FullDofIndices[k]];
            }

            double[] fEqGlobal = fEqGlobalByShell[si];
            for (int r = 0; r < nDofs; r++)
            {
                double sum = -fEqGlobal[r];
                int rowOffset = r * nDofs;
                for (int c = 0; c < nDofs; c++)
                {
                    sum += ps.KGlobal[rowOffset + c] * dGlobal[c];
                }

                nodalInternalGlobal[ps.FullDofIndices[r]] += sum;
            }

            ps.Frame.GlobalToLocalDofs(dGlobal, dLocal);
            shellResults[ps.Shell.Id] = ShellStressRecovery.Recover(ps.Shell, ps.Frame, ps.Constitutive, dLocal);
        }

        // Support reactions (rigid restraints + linear springs + active nonlinear soil springs).
        var activeNonlinearSpringStiffness = new double[nodeCount * 6];
        for (int spi = 0; spi < nonlinearSprings.Count; spi++)
        {
            if (springActive[spi])
            {
                activeNonlinearSpringStiffness[nonlinearSprings[spi].FullDofIndex] += nonlinearSprings[spi].Stiffness;
            }
        }

        var reactions = new Dictionary<string, SupportReaction>(supportByNode.Count, StringComparer.Ordinal);
        Span<double> rVec = stackalloc double[6];

        foreach ((string nodeId, LinearSupportAgg sup) in supportByNode)
        {
            int nBase = nodeIndexLookup[nodeId] * 6;
            rVec.Clear();

            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                if (!IsDofActiveInDimension(dof, options.Dimension))
                {
                    continue;
                }

                if (sup.IsRestrained(dof))
                {
                    rVec[d] = nodalInternalGlobal[nBase + d] - nodalAppliedGlobal[nBase + d];
                }
                else
                {
                    double ks = sup.GetLinearSpring(dof) + activeNonlinearSpringStiffness[nBase + d];
                    if (ks > 0.0)
                    {
                        rVec[d] = -ks * fullDisp[nBase + d];
                    }
                }
            }

            reactions[nodeId] = new SupportReaction(
                nodeId,
                Force.FromNewtons(rVec[0]),
                Force.FromNewtons(rVec[1]),
                Force.FromNewtons(rVec[2]),
                Moment.FromNewtonMeters(rVec[3]),
                Moment.FromNewtonMeters(rVec[4]),
                Moment.FromNewtonMeters(rVec[5]));
        }

        return new LoadCaseResult(
            caseId,
            IsSuccess: isSuccess,
            RelativeResidualNorm: relativeResidualNorm,
            Displacements: displacements,
            Reactions: reactions,
            MemberResults: memberResults,
            Diagnostics: diagnostics,
            ShellResults: shellResults);
    }

    private static MemberResult BuildInactiveMemberResult(
        string memberId,
        double totalLengthMeters,
        ReadOnlySpan<double> dNodeLocal12,
        int stationCount)
    {
        var endForces = new MemberEndForces(
            memberId,
            Force.Zero, Force.Zero, Force.Zero,
            Moment.Zero, Moment.Zero, Moment.Zero,
            Force.Zero, Force.Zero, Force.Zero,
            Moment.Zero, Moment.Zero, Moment.Zero);

        var stations = new MemberStationResult[stationCount];
        for (int i = 0; i < stationCount; i++)
        {
            double rel = (double)i / (stationCount - 1);
            double u = ((1.0 - rel) * dNodeLocal12[0]) + (rel * dNodeLocal12[6]);
            double v = ((1.0 - rel) * dNodeLocal12[1]) + (rel * dNodeLocal12[7]);
            double w = ((1.0 - rel) * dNodeLocal12[2]) + (rel * dNodeLocal12[8]);
            stations[i] = new MemberStationResult(
                Length.FromMeters(rel * totalLengthMeters),
                rel,
                Force.Zero, Force.Zero, Force.Zero,
                Moment.Zero, Moment.Zero, Moment.Zero,
                Length.FromMeters(u), Length.FromMeters(v), Length.FromMeters(w));
        }

        return new MemberResult(memberId, Length.FromMeters(totalLengthMeters), endForces, stations);
    }

    private static NonlinearLoadCaseResult BuildFailedCaseResult(
        string caseId,
        int iterations,
        double relDisp,
        double relAxial,
        IReadOnlyList<SolverDiagnostic> diagnostics,
        bool[] memberActive,
        List<PreparedMember> preparedMembers,
        bool[] springActive,
        List<NonlinearSpringEntry> nonlinearSprings,
        List<NonlinearIterationRecord> history)
    {
        var memberStateDict = new Dictionary<string, bool>(preparedMembers.Count, StringComparer.Ordinal);
        for (int i = 0; i < preparedMembers.Count; i++) memberStateDict[preparedMembers[i].Member.Id] = memberActive[i];

        var springStateDict = new Dictionary<string, bool>(nonlinearSprings.Count, StringComparer.Ordinal);
        for (int i = 0; i < nonlinearSprings.Count; i++) springStateDict[nonlinearSprings[i].Key] = springActive[i];

        var emptyResult = new LoadCaseResult(
            caseId,
            IsSuccess: false,
            RelativeResidualNorm: double.NaN,
            Displacements: new Dictionary<string, NodalDisplacement>(),
            Reactions: new Dictionary<string, SupportReaction>(),
            MemberResults: new Dictionary<string, MemberResult>(),
            Diagnostics: diagnostics);

        return new NonlinearLoadCaseResult(
            caseId,
            IsSuccess: false,
            Converged: false,
            IterationCount: iterations,
            FinalRelativeDisplacementChange: relDisp,
            FinalRelativeAxialForceChange: relAxial,
            Result: emptyResult,
            MemberActiveStates: memberStateDict,
            SupportSpringActiveStates: springStateDict,
            IterationHistory: history);
    }

    private static List<PreparedMember> PrepareMembers(
        StructuralModel model,
        Dictionary<string, int> nodeIndexLookup,
        NonlinearSolverOptions options)
    {
        var list = new List<PreparedMember>(model.Members.Count);
        Span<double> emptyF0 = [];

        foreach (FrameMember member in model.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            StructuralNode startNode = model.Nodes[member.StartNodeId];
            StructuralNode endNode = model.Nodes[member.EndNodeId];
            StructuralNode? kNode = member.OrientationNodeId is not null ? model.Nodes[member.OrientationNodeId] : null;
            Material material = model.Materials[member.MaterialId];
            CrossSection section = model.CrossSections[member.CrossSectionId];

            ElementTransformation transform = ElementTransformation.Create(
                startNode, endNode, member.RollAngle, kNode);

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

            var kElasticClear = new double[144];
            double phiY = 0.0;
            double phiZ = 0.0;

            if (member.MemberType == FrameMemberType.Truss)
            {
                TrussElementStiffness.BuildLocalStiffness3D(e, a, clearLen, kElasticClear);
            }
            else
            {
                phiY = FrameElementStiffness.ComputeShearParameter(e, iz, g, avy, clearLen, member.ShearDeformationFlag);
                phiZ = FrameElementStiffness.ComputeShearParameter(e, iy, g, avz, clearLen, member.ShearDeformationFlag);
                FrameElementStiffness.BuildLocalStiffness3D(
                    e, g, a, iy, iz, j, avy, avz, clearLen, member.ShearDeformationFlag, kElasticClear);
            }

            PartialEndReleaseStiffnesses? startPartial = null;
            PartialEndReleaseStiffnesses? endPartial = null;
            if (options.PartialReleasesByMemberId is not null &&
                options.PartialReleasesByMemberId.TryGetValue(member.Id, out var partialPair))
            {
                startPartial = partialPair.Start;
                endPartial = partialPair.End;
            }

            StaticCondensationResult condensation = member.MemberType == FrameMemberType.Truss
                ? StaticCondensation.Condense(kElasticClear, emptyF0, EndReleases.Fixed, EndReleases.Fixed)
                : StaticCondensation.Condense(
                    kElasticClear, emptyF0, member.StartReleases, member.EndReleases, startPartial, endPartial);

            var kNodeLocal = new double[144];
            RigidOffsetTransformation.TransformStiffness12x12(
                condensation.CondensedStiffness, startOff, endOff, kNodeLocal);

            var kGlobal = new double[144];
            transform.TransformStiffnessToGlobal12x12(kNodeLocal, kGlobal);

            int startBase = nodeIndexLookup[member.StartNodeId] * 6;
            int endBase = nodeIndexLookup[member.EndNodeId] * 6;
            var fullDofs = new int[12];
            for (int d = 0; d < 6; d++)
            {
                fullDofs[d] = startBase + d;
                fullDofs[6 + d] = endBase + d;
            }

            list.Add(new PreparedMember
            {
                Member = member,
                Material = material,
                Section = section,
                Transform = transform,
                ClearLengthMeters = clearLen,
                PhiY = phiY,
                PhiZ = phiZ,
                StartPartial = startPartial,
                EndPartial = endPartial,
                KElasticClear12x12 = kElasticClear,
                ElasticCondensation = condensation,
                KElasticNodeLocal12x12 = kNodeLocal,
                KElasticGlobal12x12 = kGlobal,
                FullDofIndices12 = fullDofs,
            });
        }

        return list;
    }

    private static List<PreparedShell> PrepareShells(
        StructuralModel model,
        Dictionary<string, int> nodeIndexLookup)
    {
        var list = new List<PreparedShell>(model.Shells.Count);
        Span<double> kLocal24 = stackalloc double[576];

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

            Span<double> kLocalSlice = kLocal24[..(nDofs * nDofs)];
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

            list.Add(new PreparedShell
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

        return list;
    }

    private static void TryAddNonlinearSpring(
        List<NonlinearSpringEntry> list,
        NodalSupport sup,
        int nodeIndex,
        StructuralDof dof,
        double stiffness,
        TensionCompressionFlag behavior,
        AnalysisDimension dimension)
    {
        if (stiffness <= 0.0 || behavior == TensionCompressionFlag.Both || !IsDofActiveInDimension(dof, dimension))
        {
            return;
        }

        list.Add(new NonlinearSpringEntry
        {
            Key = $"{sup.Id}:{dof}",
            SupportId = sup.Id,
            NodeId = sup.NodeId,
            NodeIndex = nodeIndex,
            Dof = dof,
            FullDofIndex = (nodeIndex * 6) + (int)dof,
            Stiffness = stiffness,
            Behavior = behavior,
        });
    }

    private static void GatherElementGlobalDisplacements(
        double[] fullDisp,
        int[] fullDofIndices12,
        Span<double> dElemGlobal12)
    {
        for (int k = 0; k < 12; k++)
        {
            dElemGlobal12[k] = fullDisp[fullDofIndices12[k]];
        }
    }

    private static void Multiply12x12PlusVec(
        ReadOnlySpan<double> mat12x12,
        ReadOnlySpan<double> vec12,
        ReadOnlySpan<double> add12,
        Span<double> dest12)
    {
        for (int r = 0; r < 12; r++)
        {
            double sum = add12[r];
            int rowOffset = r * 12;
            for (int c = 0; c < 12; c++)
            {
                sum += mat12x12[rowOffset + c] * vec12[c];
            }

            dest12[r] = sum;
        }
    }

    private static string ComputeProposedStatusHash(
        bool[] memberActive,
        bool[] springActive,
        List<(int Index, bool DesiredActive, double ViolationMagnitude)> memberFlips,
        List<(int Index, bool DesiredActive, double ViolationMagnitude)> springFlips)
    {
        var chars = new char[memberActive.Length + 1 + springActive.Length];
        for (int i = 0; i < memberActive.Length; i++) chars[i] = memberActive[i] ? '1' : '0';
        foreach (var f in memberFlips) chars[f.Index] = f.DesiredActive ? '1' : '0';
        chars[memberActive.Length] = '|';
        int offset = memberActive.Length + 1;
        for (int i = 0; i < springActive.Length; i++) chars[offset + i] = springActive[i] ? '1' : '0';
        foreach (var f in springFlips) chars[offset + f.Index] = f.DesiredActive ? '1' : '0';
        return new string(chars);
    }

    private static (StructuralDof T1, StructuralDof T2, StructuralDof R) GetDiaphragmDofs(DiaphragmPlane plane) =>
        plane switch
        {
            DiaphragmPlane.XZ => (StructuralDof.Dx, StructuralDof.Dz, StructuralDof.Ry),
            DiaphragmPlane.XY => (StructuralDof.Dx, StructuralDof.Dy, StructuralDof.Rz),
            DiaphragmPlane.YZ => (StructuralDof.Dy, StructuralDof.Dz, StructuralDof.Rx),
            _ => (StructuralDof.Dx, StructuralDof.Dz, StructuralDof.Ry),
        };

    private static bool IsDofActiveInDimension(StructuralDof dof, AnalysisDimension dimension) =>
        dimension == AnalysisDimension.Space3D ||
        dof is StructuralDof.Dx or StructuralDof.Dy or StructuralDof.Rz;

    private static void ValidateOptions(NonlinearSolverOptions options)
    {
        if (options.MaxIterations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxIterations, "MaxIterations must be at least 1.");
        }

        if (!double.IsFinite(options.DisplacementTolerance) || options.DisplacementTolerance <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.DisplacementTolerance, "DisplacementTolerance must be finite and positive.");
        }

        if (!double.IsFinite(options.AxialForceTolerance) || options.AxialForceTolerance <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.AxialForceTolerance, "AxialForceTolerance must be finite and positive.");
        }

        if (!double.IsFinite(options.StatusZeroToleranceNewtons) || options.StatusZeroToleranceNewtons < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.StatusZeroToleranceNewtons, "StatusZeroToleranceNewtons must be finite and non-negative.");
        }

        if (!double.IsFinite(options.InactiveMemberStiffnessFactor) || options.InactiveMemberStiffnessFactor < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.InactiveMemberStiffnessFactor, "InactiveMemberStiffnessFactor must be finite and non-negative.");
        }

        if (options.MemberStations < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MemberStations, "MemberStations must be at least 2.");
        }
    }
}
