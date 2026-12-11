using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Solvers.Nonlinear;

namespace SaaSFEA.Core.Solvers.Dynamics;

/// <summary>
/// Configuration options for <see cref="LinearBucklingSolver"/>.
/// </summary>
public sealed record LinearBucklingOptions
{
    /// <summary>Gets the default linear buckling options (4 modes, consistent geometric stiffness, Subspace Iteration, 3D).</summary>
    public static LinearBucklingOptions Default { get; } = new();

    /// <summary>Gets the number of lowest buckling modes to extract (must be &gt;= 1; defaults to 4).</summary>
    public int ModeCount { get; init; } = 4;

    /// <summary>Gets the geometric stiffness formulation (consistent cubic-Hermite or string stiffness).</summary>
    public PDeltaFormulation GeometricStiffnessFormulation { get; init; } = PDeltaFormulation.Consistent;

    /// <summary>Gets the sparse generalized eigenvalue algorithm (Subspace Iteration or Lanczos).</summary>
    public EigenSolverMethod SolverMethod { get; init; } = EigenSolverMethod.SubspaceIteration;

    /// <summary>Gets the active dimensional space for the analysis.</summary>
    public AnalysisDimension Dimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>Gets whether to enforce <see cref="StructuralModel.RigidDiaphragms"/> kinematic constraints.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>
    /// Gets whether to include negative buckling load factors (buckling under reversed reference load).
    /// When <see langword="false"/> (default), only positive critical load factors (<c>λ &gt; 0</c>) are returned.
    /// </summary>
    public bool IncludeNegativeModes { get; init; }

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
/// Represents a single linear elastic buckling mode from <see cref="LinearBucklingSolver"/>.
/// </summary>
public sealed record BucklingModeResult
{
    /// <summary>Gets the 1-based buckling mode index ordered by ascending critical load factor.</summary>
    public int ModeNumber { get; init; }

    /// <summary>
    /// Gets the critical buckling load factor <c>λ_cr</c> such that <c>(K_E + λ_cr * K_G) * φ = 0</c>.
    /// The critical buckling load is <c>P_cr = λ_cr * P_ref</c>.
    /// </summary>
    public double LoadFactor { get; init; }

    /// <summary>Gets the relative eigenpair residual norm <c>||K_E φ + λ K_G φ|| / (||K_E φ|| + |λ| ||K_G φ||)</c>.</summary>
    public double ResidualNorm { get; init; }

    /// <summary>Gets the unit-infinity-normalized buckling mode shape expanded to all structural nodes.</summary>
    public required IReadOnlyDictionary<string, NodalDisplacement> ModeShape { get; init; }
}

/// <summary>
/// Complete result returned by <see cref="LinearBucklingSolver.Solve"/>.
/// </summary>
public sealed record LinearBucklingResult
{
    /// <summary>Gets whether linear buckling analysis completed successfully.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Gets whether the eigensolver met the requested convergence tolerance.</summary>
    public bool Converged { get; init; }

    /// <summary>Gets the number of eigensolver iterations or Lanczos steps executed.</summary>
    public int Iterations { get; init; }

    /// <summary>Gets the identifier of the reference load case or load combination used to form <c>K_G</c>.</summary>
    public required string ReferenceLoadId { get; init; }

    /// <summary>Gets the model validation result.</summary>
    public required ModelValidationResult ValidationResult { get; init; }

    /// <summary>Gets any sparse factorization or eigensolver diagnostics.</summary>
    public required IReadOnlyList<SolverDiagnostic> Diagnostics { get; init; }

    /// <summary>Gets the extracted buckling modes ordered by ascending critical load factor.</summary>
    public required IReadOnlyList<BucklingModeResult> Modes { get; init; }
}

/// <summary>
/// Global 2D/3D Linear Elastic Buckling eigenvalue solver solving <c>(K_E + λ * K_G) * φ = 0</c>
/// for a specified reference <see cref="LoadCase"/> or <see cref="LoadCombination"/>.
/// </summary>
public static class LinearBucklingSolver
{
    /// <summary>
    /// Performs linear elastic buckling analysis of <paramref name="model"/> under the reference loading
    /// identified by <paramref name="referenceLoadCaseOrComboId"/>.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="referenceLoadCaseOrComboId">
    /// Identifier of a <see cref="LoadCase"/> in <see cref="StructuralModel.LoadCases"/> or a
    /// <see cref="LoadCombination"/> in <see cref="StructuralModel.LoadCombinations"/>.
    /// </param>
    /// <param name="options">Optional buckling solver configuration; defaults to <see cref="LinearBucklingOptions.Default"/>.</param>
    /// <returns>A <see cref="LinearBucklingResult"/> containing critical buckling load factors and mode shapes.</returns>
    public static LinearBucklingResult Solve(
        StructuralModel model,
        string referenceLoadCaseOrComboId,
        LinearBucklingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (string.IsNullOrWhiteSpace(referenceLoadCaseOrComboId))
        {
            throw new ArgumentException("Reference load case or combination ID cannot be null or whitespace.", nameof(referenceLoadCaseOrComboId));
        }

        options ??= LinearBucklingOptions.Default;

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
            return new LinearBucklingResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = 0,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
            };
        }

        bool isLoadCase = model.LoadCases.ContainsKey(referenceLoadCaseOrComboId);
        bool isCombo = !isLoadCase && model.LoadCombinations.ContainsKey(referenceLoadCaseOrComboId);
        if (!isLoadCase && !isCombo)
        {
            throw new ArgumentException(
                $"Reference load '{referenceLoadCaseOrComboId}' was not found in model LoadCases or LoadCombinations.",
                nameof(referenceLoadCaseOrComboId));
        }

        // 1. Solve reference linear static state (respecting rigid diaphragms if enabled) to obtain member axial forces.
        var staticOpts = new NonlinearSolverOptions
        {
            Dimension = options.Dimension,
            EnablePDelta = false,
            EnableTensionCompressionOnly = false,
            EnableRigidDiaphragms = options.EnableRigidDiaphragms,
            MemberStations = 3,
            SparseSolverOptions = options.SparseSolverOptions,
            PartialReleasesByMemberId = options.PartialReleasesByMemberId,
        };

        NonlinearAnalysisResult staticAnalysis = NonlinearStaticSolver.Solve(model, staticOpts);
        if (!staticAnalysis.IsSuccess)
        {
            return new LinearBucklingResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = 0,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
            };
        }

        NonlinearLoadCaseResult refStatic = isLoadCase
            ? staticAnalysis.LoadCaseResults[referenceLoadCaseOrComboId]
            : staticAnalysis.LoadCombinationResults[referenceLoadCaseOrComboId];

        if (!refStatic.IsSuccess)
        {
            return new LinearBucklingResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = 0,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = refStatic.Result.Diagnostics,
                Modes = [],
            };
        }

        // 2. Assemble elastic stiffness K_E and negative geometric stiffness B = -K_G.
        DynamicAssemblyContext context = DynamicAssemblyContext.Build(
            model,
            options.Dimension,
            options.EnableRigidDiaphragms,
            options.PartialReleasesByMemberId);

        int redCount = context.ConstraintMap.ReducedDofCount;
        if (redCount == 0)
        {
            return new LinearBucklingResult
            {
                IsSuccess = true,
                Converged = true,
                Iterations = 0,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
            };
        }

        var cooNegKg = new CooMatrixBuilder(redCount, redCount, Math.Max(context.PreparedMembers.Count * 64, 32));
        Span<double> kGeomClear = stackalloc double[144];
        Span<double> kGeomNodeLocal = stackalloc double[144];
        Span<double> kGeomGlobal = stackalloc double[144];

        foreach (DynamicAssemblyContext.PreparedMember pm in context.PreparedMembers)
        {
            if (!refStatic.Result.MemberResults.TryGetValue(pm.Member.Id, out MemberResult? mr) || mr.Stations.Count == 0)
            {
                continue;
            }

            // Average end axial forces (+ tension, - compression).
            // Pass -N so that compressive forces (N < 0) yield positive entries in B = -K_G.
            double axialForceN = 0.5 * (mr.Stations[0].AxialForce.Newtons + mr.Stations[^1].AxialForce.Newtons);
            if (Math.Abs(axialForceN) <= 1e-12)
            {
                continue;
            }

            double negAxialN = -axialForceN;
            if (pm.Member.MemberType == FrameMemberType.Truss)
            {
                GeometricStiffnessMatrix.BuildLocalStringStiffness3D(negAxialN, pm.ClearLengthMeters, kGeomClear);
            }
            else
            {
                GeometricStiffnessMatrix.BuildLocalFrameGeometricStiffness3D(
                    negAxialN,
                    pm.ClearLengthMeters,
                    kGeomClear,
                    options.GeometricStiffnessFormulation);
            }

            RigidOffsetTransformation.TransformStiffness12x12(
                kGeomClear,
                pm.Member.RigidOffsets.StartOffset.Meters,
                pm.Member.RigidOffsets.EndOffset.Meters,
                kGeomNodeLocal);

            pm.Transform.TransformStiffnessToGlobal12x12(kGeomNodeLocal, kGeomGlobal);
            context.ConstraintMap.AssembleElementStiffness(cooNegKg, pm.FullDofIndices12, kGeomGlobal);
        }

        CsrMatrix negKg = cooNegKg.ToCsr();
        if (negKg.NonZeroCount == 0)
        {
            return new LinearBucklingResult
            {
                IsSuccess = true,
                Converged = true,
                Iterations = 0,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = [],
                Modes = [],
            };
        }

        // 3. Solve K_E * φ = λ * (-K_G) * φ
        EigenSelectionMode selectionMode = options.IncludeNegativeModes
            ? EigenSelectionMode.SmallestMagnitude
            : EigenSelectionMode.SmallestPositive;

        GeneralizedEigenResult eigen = GeneralizedEigenSolver.Solve(
            context.ElasticStiffness,
            negKg,
            options.ModeCount,
            options.SolverMethod,
            selectionMode,
            context.ConstraintMap.ReducedDofMap,
            explicitShift: 0.0,
            maxIterations: options.MaxIterations,
            convergenceTolerance: options.ConvergenceTolerance,
            sparseOptions: options.SparseSolverOptions);

        if (!eigen.IsSuccess)
        {
            return new LinearBucklingResult
            {
                IsSuccess = false,
                Converged = false,
                Iterations = eigen.Iterations,
                ReferenceLoadId = referenceLoadCaseOrComboId,
                ValidationResult = validation,
                Diagnostics = eigen.Diagnostics,
                Modes = [],
            };
        }

        // 4. Normalize buckling mode shapes to unit infinity norm and expand to all nodes.
        var modes = new List<BucklingModeResult>(eigen.Pairs.Count);
        var fullMode = new double[context.OrderedNodes.Count * 6];

        for (int idx = 0; idx < eigen.Pairs.Count; idx++)
        {
            GeneralizedEigenPair pair = eigen.Pairs[idx];
            context.ConstraintMap.ExpandDisplacements(pair.Eigenvector, fullMode);

            int maxIdx = 0;
            double maxAbs = 0.0;
            for (int i = 0; i < fullMode.Length; i++)
            {
                double abs = Math.Abs(fullMode[i]);
                if (abs > maxAbs)
                {
                    maxAbs = abs;
                    maxIdx = i;
                }
            }

            if (maxAbs > 1e-30)
            {
                double scale = fullMode[maxIdx] < 0.0 ? -1.0 / maxAbs : 1.0 / maxAbs;
                for (int i = 0; i < fullMode.Length; i++)
                {
                    fullMode[i] *= scale;
                }
            }

            modes.Add(new BucklingModeResult
            {
                ModeNumber = idx + 1,
                LoadFactor = pair.Eigenvalue,
                ResidualNorm = pair.ResidualNorm,
                ModeShape = context.BuildNodalDisplacements(fullMode),
            });
        }

        return new LinearBucklingResult
        {
            IsSuccess = true,
            Converged = eigen.Converged,
            Iterations = eigen.Iterations,
            ReferenceLoadId = referenceLoadCaseOrComboId,
            ValidationResult = validation,
            Diagnostics = eigen.Diagnostics,
            Modes = modes,
        };
    }
}
