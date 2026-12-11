using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers;

/// <summary>
/// Global 2D/3D linear static finite element solver for frame and truss structures.
/// Assembles the global stiffness matrix in CSR format, factorizes once via <see cref="SparseDirectSolver"/>,
/// solves all primary <see cref="LoadCase"/> entries, evaluates <see cref="LoadCombination"/> superpositions,
/// and recovers nodal displacements, support reactions, and multi-station member internal forces and deflections.
/// </summary>
public static class LinearStaticSolver
{
    private sealed class PreparedElement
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
        public required int[] GlobalFreeDofIndices { get; init; }
    }

    private sealed class PreparedShell
    {
        public required ShellElement Shell { get; init; }
        public required StructuralNode[] Nodes { get; init; }
        public required Material Material { get; init; }
        public required ShellLocalFrame Frame { get; init; }
        public required ShellConstitutiveMatrix Constitutive { get; init; }
        public required double[] KGlobal { get; init; }
        public required int[] GlobalFreeDofIndices { get; init; }
    }

    /// <summary>
    /// Executes a complete linear static analysis of <paramref name="model"/> for all defined
    /// <see cref="StructuralModel.LoadCases"/> and <see cref="StructuralModel.LoadCombinations"/>.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional solver configuration; defaults to <see cref="LinearStaticOptions.Default"/>.</param>
    /// <returns>A <see cref="LinearStaticAnalysisResult"/> containing diagnostics and all solved responses.</returns>
    public static LinearStaticAnalysisResult Solve(
        StructuralModel model,
        LinearStaticOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= LinearStaticOptions.Default;

        if (options.MemberStations < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.MemberStations,
                "MemberStations must be at least 2.");
        }

        ModelValidationResult validation = model.Validate();
        if (!validation.IsValid)
        {
            return new LinearStaticAnalysisResult(
                IsSuccess: false,
                ValidationResult: validation,
                FactorizationDiagnostics: [],
                OriginalBandwidth: 0,
                ReorderedBandwidth: 0,
                FactorNonZeroCount: 0,
                LoadCaseResults: new Dictionary<string, LoadCaseResult>(),
                LoadCombinationResults: new Dictionary<string, LoadCaseResult>());
        }

        // 1. Aggregate supports per node (multiple support records on the same node combine restraints and sum springs).
        Dictionary<string, AggregatedSupport> supportByNode = AggregateSupports(model);

        // 2. Determine which nodes participate in rotational DOFs (frame members or shell elements).
        var frameNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (FrameMember member in model.Members.Values)
        {
            if (member.MemberType == FrameMemberType.Frame)
            {
                frameNodes.Add(member.StartNodeId);
                frameNodes.Add(member.EndNodeId);
            }
        }

        foreach (ShellElement shell in model.Shells.Values)
        {
            for (int i = 0; i < shell.NodeIds.Count; i++)
            {
                frameNodes.Add(shell.NodeIds[i]);
            }
        }

        // Track nodes that have rotational nodal loads applied so they aren't silently ignored.
        var nodesWithRotLoad = new HashSet<(string NodeId, StructuralDof Dof)>();
        foreach (NodalLoad nl in model.NodalLoads.Values)
        {
            if (nl.Mx.NewtonMeters != 0.0) nodesWithRotLoad.Add((nl.NodeId, StructuralDof.Rx));
            if (nl.My.NewtonMeters != 0.0) nodesWithRotLoad.Add((nl.NodeId, StructuralDof.Ry));
            if (nl.Mz.NewtonMeters != 0.0) nodesWithRotLoad.Add((nl.NodeId, StructuralDof.Rz));
        }

        // 3. Build active free-DOF map in deterministic node order.
        List<StructuralNode> orderedNodes = [.. model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal)];
        var freeDescriptors = new List<DofDescriptor>();
        var dofToFreeIndex = new Dictionary<(string NodeId, StructuralDof Dof), int>();
        var nodeIndexLookup = new Dictionary<string, int>(orderedNodes.Count, StringComparer.Ordinal);

        for (int ni = 0; ni < orderedNodes.Count; ni++)
        {
            StructuralNode node = orderedNodes[ni];
            nodeIndexLookup[node.Id] = ni;
            supportByNode.TryGetValue(node.Id, out AggregatedSupport? sup);
            bool isFrameNode = frameNodes.Contains(node.Id);

            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                if (!IsDofActiveInDimension(dof, options.Dimension))
                {
                    continue;
                }

                bool isRotational = d >= 3;
                bool hasSpring = sup is not null && sup.GetSpring(dof) > 0.0;
                bool isRestrained = sup is not null && sup.IsRestrained(dof);

                if (isRestrained)
                {
                    continue;
                }

                // Omit unused rotational DOFs at pure-truss nodes unless supported by a spring or loaded by a moment.
                if (isRotational && !isFrameNode && !hasSpring && !nodesWithRotLoad.Contains((node.Id, dof)))
                {
                    continue;
                }

                int freeIdx = freeDescriptors.Count;
                freeDescriptors.Add(new DofDescriptor(node.Id, dof, freeIdx));
                dofToFreeIndex[(node.Id, dof)] = freeIdx;
            }
        }

        var dofMap = new DofMap(freeDescriptors);
        int freeDofCount = dofMap.Count;

        // 4. Prepare elements (transformations, local stiffness, condensation, rigid offsets, global stiffness)
        //    and assemble global free-DOF stiffness matrix K_ff.
        int initialTriplets = Math.Max((model.Members.Count * 144) + (model.Shells.Count * 576), 64);
        var coo = new CooMatrixBuilder(freeDofCount, freeDofCount, initialTriplets);
        var preparedElements = new List<PreparedElement>(model.Members.Count);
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
            if (options.PartialReleasesByMemberId is not null &&
                options.PartialReleasesByMemberId.TryGetValue(member.Id, out var partialPair))
            {
                startPartial = partialPair.Start;
                endPartial = partialPair.End;
            }

            StaticCondensationResult condensation = member.MemberType == FrameMemberType.Truss
                ? StaticCondensation.Condense(kClear, emptyF0, EndReleases.Fixed, EndReleases.Fixed)
                : StaticCondensation.Condense(
                    kClear, emptyF0, member.StartReleases, member.EndReleases, startPartial, endPartial);

            var kLocalNode = new double[144];
            RigidOffsetTransformation.TransformStiffness12x12(
                condensation.CondensedStiffness, startOff, endOff, kLocalNode);

            var kGlobal = new double[144];
            transform.TransformStiffnessToGlobal12x12(kLocalNode, kGlobal);

            var elemDofs = new int[12];
            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                elemDofs[d] = dofToFreeIndex.TryGetValue((member.StartNodeId, dof), out int idxI) ? idxI : -1;
                elemDofs[6 + d] = dofToFreeIndex.TryGetValue((member.EndNodeId, dof), out int idxJ) ? idxJ : -1;
            }

            coo.AddElementMatrix(elemDofs, kGlobal);

            preparedElements.Add(new PreparedElement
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
                GlobalFreeDofIndices = elemDofs,
            });
        }

        // Prepare and assemble 3-node DKT and 4-node Mindlin/DKQ flat shell elements.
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

            var elemDofs = new int[nDofs];
            for (int i = 0; i < nNodes; i++)
            {
                string nid = shell.NodeIds[i];
                for (int d = 0; d < 6; d++)
                {
                    var dof = (StructuralDof)d;
                    elemDofs[(i * 6) + d] = dofToFreeIndex.TryGetValue((nid, dof), out int idx) ? idx : -1;
                }
            }

            coo.AddElementMatrix(elemDofs, kGlobal);

            preparedShells.Add(new PreparedShell
            {
                Shell = shell,
                Nodes = nodes,
                Material = material,
                Frame = frame,
                Constitutive = constitutive,
                KGlobal = kGlobal,
                GlobalFreeDofIndices = elemDofs,
            });
        }

        // Add elastic support spring stiffnesses to global diagonal of free DOFs.
        foreach ((string nodeId, AggregatedSupport sup) in supportByNode)
        {
            for (int d = 0; d < 6; d++)
            {
                var dof = (StructuralDof)d;
                double ks = sup.GetSpring(dof);
                if (ks > 0.0 && dofToFreeIndex.TryGetValue((nodeId, dof), out int freeIdx))
                {
                    coo.Add(freeIdx, freeIdx, ks);
                }
            }
        }

        CsrMatrix kff = coo.ToCsr();

        // 5. Factorize K_ff once for all load cases.
        SparseFactorization factorization = SparseDirectSolver.Factorize(kff, dofMap, options.SparseSolverOptions);
        if (factorization.HasFatalFailure)
        {
            return new LinearStaticAnalysisResult(
                IsSuccess: false,
                ValidationResult: validation,
                FactorizationDiagnostics: factorization.Diagnostics,
                OriginalBandwidth: factorization.Ordering.OriginalBandwidth,
                ReorderedBandwidth: factorization.Ordering.ReorderedBandwidth,
                FactorNonZeroCount: factorization.NonZeroCountL,
                LoadCaseResults: new Dictionary<string, LoadCaseResult>(),
                LoadCombinationResults: new Dictionary<string, LoadCaseResult>());
        }

        // Group member loads by (LoadCaseId, MemberId) and nodal loads by LoadCaseId for O(1) lookup.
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
        var loadCaseResults = new Dictionary<string, LoadCaseResult>(model.LoadCases.Count, StringComparer.Ordinal);
        bool allSucceeded = true;

        var rhs = new double[freeDofCount];
        var freeSolution = new double[freeDofCount];
        var fullNodalDisp = new double[orderedNodes.Count * 6];
        var nodalAppliedGlobal = new double[orderedNodes.Count * 6];
        var nodalInternalGlobal = new double[orderedNodes.Count * 6];

        Span<double> f0Clear = stackalloc double[12];
        Span<double> f0Rigid = stackalloc double[12];
        Span<double> f0Cond = stackalloc double[12];
        Span<double> f0NodeLocal = stackalloc double[12];
        Span<double> f0Global = stackalloc double[12];
        Span<double> dElemGlobal = stackalloc double[12];
        Span<double> dElemNodeLocal = stackalloc double[12];
        Span<double> dElemClearNodal = stackalloc double[12];
        Span<double> dElemClearFull = stackalloc double[12];
        Span<double> fEndNodeLocal = stackalloc double[12];
        Span<double> fEndGlobal = stackalloc double[12];
        Span<double> rVec = stackalloc double[6];
        Span<double> dShellGlobal24 = stackalloc double[24];
        Span<double> dShellLocal24 = stackalloc double[24];

        foreach (LoadCase loadCase in model.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            Array.Clear(rhs);
            Array.Clear(freeSolution);
            Array.Clear(fullNodalDisp);
            Array.Clear(nodalAppliedGlobal);
            Array.Clear(nodalInternalGlobal);

            // 6a. Apply nodal loads
            if (nodalLoadsByCase.TryGetValue(loadCase.Id, out List<NodalLoad>? caseNodalLoads))
            {
                foreach (NodalLoad nl in caseNodalLoads)
                {
                    int nBase = nodeIndexLookup[nl.NodeId] * 6;
                    nodalAppliedGlobal[nBase + 0] += nl.Fx.Newtons;
                    nodalAppliedGlobal[nBase + 1] += nl.Fy.Newtons;
                    nodalAppliedGlobal[nBase + 2] += nl.Fz.Newtons;
                    nodalAppliedGlobal[nBase + 3] += nl.Mx.NewtonMeters;
                    nodalAppliedGlobal[nBase + 4] += nl.My.NewtonMeters;
                    nodalAppliedGlobal[nBase + 5] += nl.Mz.NewtonMeters;

                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Dx, nl.Fx.Newtons, dofToFreeIndex, rhs);
                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Dy, nl.Fy.Newtons, dofToFreeIndex, rhs);
                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Dz, nl.Fz.Newtons, dofToFreeIndex, rhs);
                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Rx, nl.Mx.NewtonMeters, dofToFreeIndex, rhs);
                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Ry, nl.My.NewtonMeters, dofToFreeIndex, rhs);
                    AccumulateNodalRhs(nl.NodeId, StructuralDof.Rz, nl.Mz.NewtonMeters, dofToFreeIndex, rhs);
                }
            }

            // 6b. Compute member fixed-end forces and assemble equivalent nodal loads (-T^T * f0_node) into RHS.
            var resolvedByElement = new ResolvedMemberLoads[preparedElements.Count];
            var f0ClearByElement = new double[preparedElements.Count][];
            var f0NodeLocalByElement = new double[preparedElements.Count][];

            for (int ei = 0; ei < preparedElements.Count; ei++)
            {
                PreparedElement pe = preparedElements[ei];
                var key = (loadCase.Id, pe.Member.Id);

                IEnumerable<MemberPointLoad> pLoads = pointLoadsByCaseMember.TryGetValue(key, out var pl) ? pl : [];
                IEnumerable<MemberDistributedLoad> dLoads = distLoadsByCaseMember.TryGetValue(key, out var dl) ? dl : [];
                IEnumerable<MemberThermalLoad> tLoads = thermalLoadsByCaseMember.TryGetValue(key, out var tl) ? tl : [];

                ResolvedMemberLoads resolved = FixedEndForces.ResolveLoads(
                    pe.Member,
                    pe.Material,
                    pe.Section,
                    pe.Transform,
                    loadCase,
                    model.Metadata.GravityMetersPerSecondSquared,
                    pLoads,
                    dLoads,
                    tLoads);

                resolvedByElement[ei] = resolved;

                FixedEndForces.ComputeClearSpanFixedEndForces(
                    resolved,
                    pe.Member.MemberType,
                    pe.Transform.LengthMeters,
                    pe.Member.RigidOffsets.StartOffset.Meters,
                    pe.Member.RigidOffsets.EndOffset.Meters,
                    pe.Material.LongitudinalElasticModulus.Pascals,
                    pe.Section.Area.SquareMeters,
                    pe.Section.InertiaY.MetersToFourth,
                    pe.Section.InertiaZ.MetersToFourth,
                    pe.Material.LongitudinalThermalExpansion,
                    pe.PhiY,
                    pe.PhiZ,
                    f0Clear,
                    f0Rigid);

                pe.Condensation.CondenseForceVector(f0Clear, f0Cond);
                RigidOffsetTransformation.TransformForceVector12(
                    f0Cond,
                    pe.Member.RigidOffsets.StartOffset.Meters,
                    pe.Member.RigidOffsets.EndOffset.Meters,
                    f0NodeLocal);

                for (int k = 0; k < 12; k++)
                {
                    f0NodeLocal[k] += f0Rigid[k];
                }

                f0ClearByElement[ei] = f0Clear.ToArray();
                f0NodeLocalByElement[ei] = f0NodeLocal.ToArray();

                pe.Transform.LocalToGlobalVector12(f0NodeLocal, f0Global);
                for (int k = 0; k < 12; k++)
                {
                    int freeIdx = pe.GlobalFreeDofIndices[k];
                    if (freeIdx >= 0)
                    {
                        rhs[freeIdx] -= f0Global[k];
                    }
                }
            }

            // 6b-shells. Compute shell consistent equivalent nodal loads (area pressures + self-weight) and assemble into RHS.
            var fEqGlobalByShell = new double[preparedShells.Count][];
            for (int si = 0; si < preparedShells.Count; si++)
            {
                PreparedShell ps = preparedShells[si];
                int nDofs = ps.Nodes.Length * 6;
                var fEqGlobal = new double[nDofs];

                var key = (loadCase.Id, ps.Shell.Id);
                IEnumerable<AreaPressureLoad> aLoads = areaLoadsByCaseShell.TryGetValue(key, out var al) ? al : [];

                ShellLoadVectors.ComputeEquivalentNodalLoadsGlobal(
                    ps.Shell,
                    ps.Nodes,
                    ps.Frame,
                    ps.Material,
                    loadCase,
                    model.Metadata.GravityMetersPerSecondSquared,
                    aLoads,
                    fEqGlobal);

                fEqGlobalByShell[si] = fEqGlobal;

                for (int k = 0; k < nDofs; k++)
                {
                    int freeIdx = ps.GlobalFreeDofIndices[k];
                    if (freeIdx >= 0)
                    {
                        rhs[freeIdx] += fEqGlobal[k];
                    }
                }
            }

            // 6c. Solve K_ff * D_f = rhs
            SparseSolveResult solveResult = factorization.Solve(rhs, freeSolution);
            if (!solveResult.IsSuccess)
            {
                allSucceeded = false;
                loadCaseResults[loadCase.Id] = new LoadCaseResult(
                    loadCase.Id,
                    IsSuccess: false,
                    RelativeResidualNorm: solveResult.RelativeResidualNorm,
                    Displacements: new Dictionary<string, NodalDisplacement>(),
                    Reactions: new Dictionary<string, SupportReaction>(),
                    MemberResults: new Dictionary<string, MemberResult>(),
                    Diagnostics: solveResult.Diagnostics);
                continue;
            }

            // 6d. Scatter free solution into full 6-DOF nodal displacement vector
            for (int f = 0; f < freeDofCount; f++)
            {
                DofDescriptor desc = dofMap[f];
                int nBase = nodeIndexLookup[desc.NodeId] * 6;
                fullNodalDisp[nBase + (int)desc.Dof] = freeSolution[f];
            }

            var displacements = new Dictionary<string, NodalDisplacement>(orderedNodes.Count, StringComparer.Ordinal);
            for (int ni = 0; ni < orderedNodes.Count; ni++)
            {
                string nodeId = orderedNodes[ni].Id;
                int b = ni * 6;
                displacements[nodeId] = new NodalDisplacement(
                    nodeId,
                    Length.FromMeters(fullNodalDisp[b + 0]),
                    Length.FromMeters(fullNodalDisp[b + 1]),
                    Length.FromMeters(fullNodalDisp[b + 2]),
                    Angle.FromRadians(fullNodalDisp[b + 3]),
                    Angle.FromRadians(fullNodalDisp[b + 4]),
                    Angle.FromRadians(fullNodalDisp[b + 5]));
            }

            // 6e. Member end-force recovery, internal station recovery, and accumulation of global internal forces for reactions
            var memberResults = new Dictionary<string, MemberResult>(preparedElements.Count, StringComparer.Ordinal);

            for (int ei = 0; ei < preparedElements.Count; ei++)
            {
                PreparedElement pe = preparedElements[ei];
                int startBase = nodeIndexLookup[pe.Member.StartNodeId] * 6;
                int endBase = nodeIndexLookup[pe.Member.EndNodeId] * 6;

                for (int d = 0; d < 6; d++)
                {
                    dElemGlobal[d] = fullNodalDisp[startBase + d];
                    dElemGlobal[6 + d] = fullNodalDisp[endBase + d];
                }

                pe.Transform.GlobalToLocalVector12(dElemGlobal, dElemNodeLocal);

                // Local nodal end forces: f_end = K_local_node * d_node_local + f0_node_local
                double[] f0Node = f0NodeLocalByElement[ei];
                for (int r = 0; r < 12; r++)
                {
                    double sum = f0Node[r];
                    int rowOffset = r * 12;
                    for (int c = 0; c < 12; c++)
                    {
                        sum += pe.KLocalNode12x12[rowOffset + c] * dElemNodeLocal[c];
                    }

                    fEndNodeLocal[r] = sum;
                }

                // Accumulate global element end forces for reaction recovery
                pe.Transform.LocalToGlobalVector12(fEndNodeLocal, fEndGlobal);
                for (int d = 0; d < 6; d++)
                {
                    nodalInternalGlobal[startBase + d] += fEndGlobal[d];
                    nodalInternalGlobal[endBase + d] += fEndGlobal[6 + d];
                }

                // Recover true clear-span element displacements (including released DOFs)
                RigidOffsetTransformation.TransformDisplacementVector12(
                    dElemNodeLocal,
                    pe.Member.RigidOffsets.StartOffset.Meters,
                    pe.Member.RigidOffsets.EndOffset.Meters,
                    dElemClearNodal);

                pe.Condensation.RecoverElementDisplacements(
                    dElemClearNodal,
                    f0ClearByElement[ei],
                    dElemClearFull);

                memberResults[pe.Member.Id] = MemberForceRecovery.Recover(
                    pe.Member.Id,
                    pe.Member.MemberType,
                    pe.Transform.LengthMeters,
                    pe.Member.RigidOffsets.StartOffset.Meters,
                    pe.Member.RigidOffsets.EndOffset.Meters,
                    pe.Material.LongitudinalElasticModulus.Pascals,
                    pe.Material.EffectiveShearModulus.Pascals,
                    pe.Section.Area.SquareMeters,
                    pe.Section.InertiaY.MetersToFourth,
                    pe.Section.InertiaZ.MetersToFourth,
                    pe.Section.ShearAreaY.SquareMeters,
                    pe.Section.ShearAreaZ.SquareMeters,
                    pe.Material.LongitudinalThermalExpansion,
                    pe.PhiY,
                    pe.PhiZ,
                    dElemNodeLocal,
                    dElemClearFull,
                    fEndNodeLocal,
                    f0ClearByElement[ei],
                    resolvedByElement[ei],
                    options.MemberStations);
            }

            // 6e-shells. Shell stress/moment recovery and accumulation of global internal forces for support reactions.
            var shellResults = new Dictionary<string, ShellElementResult>(preparedShells.Count, StringComparer.Ordinal);

            for (int si = 0; si < preparedShells.Count; si++)
            {
                PreparedShell ps = preparedShells[si];
                int nNodes = ps.Nodes.Length;
                int nDofs = nNodes * 6;
                Span<double> dGlobal = dShellGlobal24[..nDofs];
                Span<double> dLocal = dShellLocal24[..nDofs];

                for (int i = 0; i < nNodes; i++)
                {
                    int nBase = nodeIndexLookup[ps.Nodes[i].Id] * 6;
                    for (int d = 0; d < 6; d++)
                    {
                        dGlobal[(i * 6) + d] = fullNodalDisp[nBase + d];
                    }
                }

                // Accumulate K_global * d_global - fEqGlobal into nodalInternalGlobal for exact support reaction recovery
                double[] fEqGlobal = fEqGlobalByShell[si];
                for (int r = 0; r < nDofs; r++)
                {
                    double sum = -fEqGlobal[r];
                    int rowOffset = r * nDofs;
                    for (int c = 0; c < nDofs; c++)
                    {
                        sum += ps.KGlobal[rowOffset + c] * dGlobal[c];
                    }

                    int nodeIdx = r / 6;
                    int dofIdx = r % 6;
                    int nBase = nodeIndexLookup[ps.Nodes[nodeIdx].Id] * 6;
                    nodalInternalGlobal[nBase + dofIdx] += sum;
                }

                ps.Frame.GlobalToLocalDofs(dGlobal, dLocal);
                shellResults[ps.Shell.Id] = ShellStressRecovery.Recover(ps.Shell, ps.Frame, ps.Constitutive, dLocal);
            }

            // 6f. Recover support reactions at all supported nodes (both rigid restraints and elastic springs)
            var reactions = new Dictionary<string, SupportReaction>(supportByNode.Count, StringComparer.Ordinal);

            foreach ((string nodeId, AggregatedSupport sup) in supportByNode)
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
                        double ks = sup.GetSpring(dof);
                        if (ks > 0.0)
                        {
                            rVec[d] = -ks * fullNodalDisp[nBase + d];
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

            loadCaseResults[loadCase.Id] = new LoadCaseResult(
                loadCase.Id,
                IsSuccess: true,
                RelativeResidualNorm: solveResult.RelativeResidualNorm,
                Displacements: displacements,
                Reactions: reactions,
                MemberResults: memberResults,
                Diagnostics: solveResult.Diagnostics,
                ShellResults: shellResults);
        }

        // 7. Superpose linear load combinations
        var comboResults = new Dictionary<string, LoadCaseResult>(model.LoadCombinations.Count, StringComparer.Ordinal);
        foreach (LoadCombination combo in model.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            comboResults[combo.Id] = CombineResults(combo, loadCaseResults);
        }

        return new LinearStaticAnalysisResult(
            IsSuccess: allSucceeded,
            ValidationResult: validation,
            FactorizationDiagnostics: factorization.Diagnostics,
            OriginalBandwidth: factorization.Ordering.OriginalBandwidth,
            ReorderedBandwidth: factorization.Ordering.ReorderedBandwidth,
            FactorNonZeroCount: factorization.NonZeroCountL,
            LoadCaseResults: loadCaseResults,
            LoadCombinationResults: comboResults);
    }

    private static LoadCaseResult CombineResults(
        LoadCombination combo,
        Dictionary<string, LoadCaseResult> caseResults)
    {
        foreach (LoadCaseFactor factor in combo.Factors)
        {
            if (!caseResults.TryGetValue(factor.LoadCaseId, out LoadCaseResult? cr) || !cr.IsSuccess)
            {
                return new LoadCaseResult(
                    combo.Id,
                    IsSuccess: false,
                    RelativeResidualNorm: double.NaN,
                    Displacements: new Dictionary<string, NodalDisplacement>(),
                    Reactions: new Dictionary<string, SupportReaction>(),
                    MemberResults: new Dictionary<string, MemberResult>(),
                    Diagnostics: []);
            }
        }

        LoadCaseResult first = caseResults[combo.Factors[0].LoadCaseId];

        var displacements = new Dictionary<string, NodalDisplacement>(first.Displacements.Count, StringComparer.Ordinal);
        foreach (string nodeId in first.Displacements.Keys)
        {
            double dx = 0.0, dy = 0.0, dz = 0.0, rx = 0.0, ry = 0.0, rz = 0.0;
            foreach (LoadCaseFactor f in combo.Factors)
            {
                NodalDisplacement d = caseResults[f.LoadCaseId].Displacements[nodeId];
                double s = f.Factor;
                dx += s * d.Dx.Meters;
                dy += s * d.Dy.Meters;
                dz += s * d.Dz.Meters;
                rx += s * d.Rx.Radians;
                ry += s * d.Ry.Radians;
                rz += s * d.Rz.Radians;
            }

            displacements[nodeId] = new NodalDisplacement(
                nodeId,
                Length.FromMeters(dx), Length.FromMeters(dy), Length.FromMeters(dz),
                Angle.FromRadians(rx), Angle.FromRadians(ry), Angle.FromRadians(rz));
        }

        var reactions = new Dictionary<string, SupportReaction>(first.Reactions.Count, StringComparer.Ordinal);
        foreach (string nodeId in first.Reactions.Keys)
        {
            double fx = 0.0, fy = 0.0, fz = 0.0, mx = 0.0, my = 0.0, mz = 0.0;
            foreach (LoadCaseFactor f in combo.Factors)
            {
                SupportReaction r = caseResults[f.LoadCaseId].Reactions[nodeId];
                double s = f.Factor;
                fx += s * r.Fx.Newtons;
                fy += s * r.Fy.Newtons;
                fz += s * r.Fz.Newtons;
                mx += s * r.Mx.NewtonMeters;
                my += s * r.My.NewtonMeters;
                mz += s * r.Mz.NewtonMeters;
            }

            reactions[nodeId] = new SupportReaction(
                nodeId,
                Force.FromNewtons(fx), Force.FromNewtons(fy), Force.FromNewtons(fz),
                Moment.FromNewtonMeters(mx), Moment.FromNewtonMeters(my), Moment.FromNewtonMeters(mz));
        }

        var memberResults = new Dictionary<string, MemberResult>(first.MemberResults.Count, StringComparer.Ordinal);
        foreach ((string memberId, MemberResult template) in first.MemberResults)
        {
            double fxi = 0.0, fyi = 0.0, fzi = 0.0, mxi = 0.0, myi = 0.0, mzi = 0.0;
            double fxj = 0.0, fyj = 0.0, fzj = 0.0, mxj = 0.0, myj = 0.0, mzj = 0.0;

            int stCount = template.Stations.Count;
            var stN = new double[stCount];
            var stVy = new double[stCount];
            var stVz = new double[stCount];
            var stT = new double[stCount];
            var stMy = new double[stCount];
            var stMz = new double[stCount];
            var stU = new double[stCount];
            var stV = new double[stCount];
            var stW = new double[stCount];

            foreach (LoadCaseFactor f in combo.Factors)
            {
                MemberResult mr = caseResults[f.LoadCaseId].MemberResults[memberId];
                double s = f.Factor;
                MemberEndForces ef = mr.EndForces;

                fxi += s * ef.FxI.Newtons;
                fyi += s * ef.FyI.Newtons;
                fzi += s * ef.FzI.Newtons;
                mxi += s * ef.MxI.NewtonMeters;
                myi += s * ef.MyI.NewtonMeters;
                mzi += s * ef.MzI.NewtonMeters;
                fxj += s * ef.FxJ.Newtons;
                fyj += s * ef.FyJ.Newtons;
                fzj += s * ef.FzJ.Newtons;
                mxj += s * ef.MxJ.NewtonMeters;
                myj += s * ef.MyJ.NewtonMeters;
                mzj += s * ef.MzJ.NewtonMeters;

                for (int i = 0; i < stCount; i++)
                {
                    MemberStationResult st = mr.Stations[i];
                    stN[i] += s * st.AxialForce.Newtons;
                    stVy[i] += s * st.ShearY.Newtons;
                    stVz[i] += s * st.ShearZ.Newtons;
                    stT[i] += s * st.Torsion.NewtonMeters;
                    stMy[i] += s * st.MomentY.NewtonMeters;
                    stMz[i] += s * st.MomentZ.NewtonMeters;
                    stU[i] += s * st.LocalU.Meters;
                    stV[i] += s * st.LocalV.Meters;
                    stW[i] += s * st.LocalW.Meters;
                }
            }

            var combinedStations = new MemberStationResult[stCount];
            for (int i = 0; i < stCount; i++)
            {
                MemberStationResult refSt = template.Stations[i];
                combinedStations[i] = new MemberStationResult(
                    refSt.Position,
                    refSt.RelativePosition,
                    Force.FromNewtons(stN[i]),
                    Force.FromNewtons(stVy[i]),
                    Force.FromNewtons(stVz[i]),
                    Moment.FromNewtonMeters(stT[i]),
                    Moment.FromNewtonMeters(stMy[i]),
                    Moment.FromNewtonMeters(stMz[i]),
                    Length.FromMeters(stU[i]),
                    Length.FromMeters(stV[i]),
                    Length.FromMeters(stW[i]));
            }

            var endForces = new MemberEndForces(
                memberId,
                Force.FromNewtons(fxi), Force.FromNewtons(fyi), Force.FromNewtons(fzi),
                Moment.FromNewtonMeters(mxi), Moment.FromNewtonMeters(myi), Moment.FromNewtonMeters(mzi),
                Force.FromNewtons(fxj), Force.FromNewtons(fyj), Force.FromNewtons(fzj),
                Moment.FromNewtonMeters(mxj), Moment.FromNewtonMeters(myj), Moment.FromNewtonMeters(mzj));

            memberResults[memberId] = new MemberResult(memberId, template.Length, endForces, combinedStations);
        }

        var shellResults = new Dictionary<string, ShellElementResult>(first.ShellResults.Count, StringComparer.Ordinal);
        foreach ((string shellId, ShellElementResult template) in first.ShellResults)
        {
            double thicknessMeters = template.Thickness.Meters;
            ShellStressPoint combinedCentroid = CombineShellStressPoint(
                combo.Factors,
                f => caseResults[f.LoadCaseId].ShellResults[shellId].Centroid,
                thicknessMeters);

            var combinedNodes = new Dictionary<string, ShellStressPoint>(template.NodalPoints.Count, StringComparer.Ordinal);
            foreach (string nodeId in template.NodalPoints.Keys)
            {
                combinedNodes[nodeId] = CombineShellStressPoint(
                    combo.Factors,
                    f => caseResults[f.LoadCaseId].ShellResults[shellId].NodalPoints[nodeId],
                    thicknessMeters);
            }

            shellResults[shellId] = new ShellElementResult(
                shellId,
                template.ElementType,
                template.Thickness,
                template.SurfaceArea,
                combinedCentroid,
                combinedNodes);
        }

        double maxResidual = combo.Factors.Max(f => caseResults[f.LoadCaseId].RelativeResidualNorm);
        return new LoadCaseResult(
            combo.Id,
            IsSuccess: true,
            RelativeResidualNorm: maxResidual,
            Displacements: displacements,
            Reactions: reactions,
            MemberResults: memberResults,
            Diagnostics: [],
            ShellResults: shellResults);
    }

    private static ShellStressPoint CombineShellStressPoint(
        IReadOnlyList<LoadCaseFactor> factors,
        Func<LoadCaseFactor, ShellStressPoint> selector,
        double thicknessMeters)
    {
        double nxx = 0.0, nyy = 0.0, nxy = 0.0;
        double mxx = 0.0, myy = 0.0, mxy = 0.0;
        double vxz = 0.0, vyz = 0.0;

        foreach (LoadCaseFactor f in factors)
        {
            ShellStressPoint pt = selector(f);
            double s = f.Factor;
            nxx += s * pt.MembraneNxx;
            nyy += s * pt.MembraneNyy;
            nxy += s * pt.MembraneNxy;
            mxx += s * pt.MomentMx;
            myy += s * pt.MomentMy;
            mxy += s * pt.MomentMxy;
            vxz += s * pt.ShearVxz;
            vyz += s * pt.ShearVyz;
        }

        return ShellStressPoint.FromSectionResultants(
            nxx, nyy, nxy, mxx, myy, mxy, vxz, vyz, thicknessMeters);
    }

    private static bool IsDofActiveInDimension(StructuralDof dof, AnalysisDimension dimension) => dimension switch
    {
        AnalysisDimension.Space3D => true,
        AnalysisDimension.PlaneXY2D => dof is StructuralDof.Dx or StructuralDof.Dy or StructuralDof.Rz,
        _ => throw new ArgumentOutOfRangeException(nameof(dimension), dimension, "Unsupported analysis dimension."),
    };

    private static void AccumulateNodalRhs(
        string nodeId,
        StructuralDof dof,
        double value,
        Dictionary<(string, StructuralDof), int> dofToFreeIndex,
        double[] rhs)
    {
        if (value != 0.0 && dofToFreeIndex.TryGetValue((nodeId, dof), out int idx))
        {
            rhs[idx] += value;
        }
    }

    private static Dictionary<string, AggregatedSupport> AggregateSupports(StructuralModel model)
    {
        var map = new Dictionary<string, AggregatedSupport>(StringComparer.Ordinal);
        foreach (NodalSupport s in model.Supports.Values)
        {
            if (!map.TryGetValue(s.NodeId, out AggregatedSupport? agg))
            {
                agg = new AggregatedSupport();
                map[s.NodeId] = agg;
            }

            agg.Merge(s);
        }

        return map;
    }

    private sealed class AggregatedSupport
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
}
