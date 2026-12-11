using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Design.AisiS100;
using SaaSFEA.Core.Design.Nds;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Evaluates all solved <see cref="FrameMember"/> entities in a <see cref="StructuralModel"/> against
/// ANSI/AISC 360-22, ACI 318-19, AWC NDS, and AISI S100, selecting governing load combinations and
/// assembling structured calculation traces for Step 10 UI, Three.js DCR coloring, and print reports.
/// </summary>
public static class MemberDesignService
{
    private readonly record struct LoadCandidate(
        string Id,
        string Name,
        bool IsCombination,
        LoadCombinationType? CombinationType,
        LoadCaseResult Result);

    /// <summary>
    /// Evaluates every member in <paramref name="model"/> across all applicable load combinations
    /// (or primary load cases if no combinations exist) in <paramref name="analysisResult"/>.
    /// </summary>
    public static ModelDesignReport EvaluateModel(
        StructuralModel model,
        LinearStaticAnalysisResult analysisResult,
        DesignCheckSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(analysisResult);

        DesignCheckSettings cfg = NormalizeSettings(settings ?? DesignCheckSettings.Default);
        List<LoadCandidate> allCandidates = CollectLoadCandidates(model, analysisResult, cfg);

        var byId = new Dictionary<string, MemberDesignSummary>(model.Members.Count, StringComparer.Ordinal);
        var ordered = new List<MemberDesignSummary>(model.Members.Count);

        int evaluatedCount = 0;
        int passingCount = 0;
        int failingCount = 0;
        double maxDcr = 0.0;
        string? peakMemberId = null;

        foreach (FrameMember member in model.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            MemberDesignSummary summary = EvaluateSingleMember(model, member, allCandidates, cfg);
            byId[member.Id] = summary;
            ordered.Add(summary);

            if (summary.IsEvaluated)
            {
                evaluatedCount++;
                if (summary.IsPassing)
                {
                    passingCount++;
                }
                else
                {
                    failingCount++;
                }

                double score = double.IsNaN(summary.GoverningDcr) ? 0.0 : summary.GoverningDcr;
                if (peakMemberId is null || score > maxDcr)
                {
                    maxDcr = score;
                    peakMemberId = member.Id;
                }
            }
        }

        return new ModelDesignReport
        {
            EvaluatedAtUtc = DateTimeOffset.UtcNow,
            Settings = cfg,
            MemberResults = byId,
            OrderedSummaries = ordered,
            EvaluatedCount = evaluatedCount,
            PassingCount = passingCount,
            FailingCount = failingCount,
            MaxDcr = maxDcr,
            PeakMemberId = peakMemberId,
        };
    }

    private static MemberDesignSummary EvaluateSingleMember(
        StructuralModel model,
        FrameMember member,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (!model.Materials.TryGetValue(member.MaterialId, out Material? material))
        {
            return BuildUnsupported(member, "Missing", member.MaterialId, Length.Zero, "Assigned material was not found in model.");
        }

        if (!model.CrossSections.TryGetValue(member.CrossSectionId, out CrossSection? section))
        {
            return BuildUnsupported(member, member.CrossSectionId, material.Name, Length.Zero, "Assigned cross-section was not found in model.");
        }

        Length memberLength = ComputeMemberLength(model, member);

        if (allCandidates.Count == 0)
        {
            return BuildUnsupported(member, section.Name, material.Name, memberLength, "No solved load cases or combinations are available.");
        }

        return material.Category switch
        {
            MaterialCategory.Steel => EvaluateSteelMember(model, member, section, material, memberLength, allCandidates, cfg),
            MaterialCategory.Concrete => EvaluateConcreteMember(model, member, section, material, memberLength, allCandidates, cfg),
            MaterialCategory.Wood => EvaluateWoodMember(model, member, section, material, memberLength, allCandidates, cfg),
            MaterialCategory.ColdFormed => EvaluateColdFormedMember(model, member, section, material, memberLength, allCandidates, cfg),
            _ => BuildUnsupported(
                member,
                section.Name,
                material.Name,
                memberLength,
                $"Material category '{material.Category}' has no automated code check in Phase 6 (supported: Steel, Concrete, Wood, Cold-Formed Steel)."),
        };
    }

    private static MemberDesignSummary EvaluateSteelMember(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (!material.YieldStrength.HasValue || material.YieldStrength.Value.Pascals <= 0.0)
        {
            return BuildUnsupported(
                member,
                section.Name,
                material.Name,
                memberLength,
                $"Steel material '{material.Name}' requires a positive YieldStrength (Fy) for ANSI/AISC 360-22 checks.");
        }

        LoadCombinationType preferred = cfg.SteelMethod == Aisc360DesignMethod.Lrfd
            ? LoadCombinationType.Lrfd
            : LoadCombinationType.Asd;
        List<LoadCandidate> candidates = FilterForMethod(allCandidates, preferred, cfg);

        var aiscParams = new Aisc360MemberParameters
        {
            DesignMethod = cfg.SteelMethod,
            Kx = cfg.Kx,
            Ky = cfg.Ky,
            Kz = cfg.Kz,
            Lb = cfg.ContinuouslyBracedCompressionFlange ? Length.Zero : null,
        };

        var checks = new List<MemberComboCheckResult>(candidates.Count);
        foreach (LoadCandidate cand in candidates)
        {
            if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            Aisc360DesignResult res = Aisc360MemberChecker.EvaluateMember(model, member, mr, aiscParams, cand.Id);
            checks.Add(new MemberComboCheckResult(
                CombinationId: cand.Id,
                CombinationName: cand.Name,
                IsCombination: cand.IsCombination,
                Dcr: res.GoverningDcr,
                GoverningLimitState: res.GoverningLimitState,
                IsPassing: res.IsPassing,
                AxialForce: res.Demands.AxialForce,
                MajorMoment: res.Demands.MajorAxisMoment,
                MinorMoment: res.Demands.MinorAxisMoment,
                MajorShear: res.Demands.MajorAxisShear,
                MinorShear: res.Demands.MinorAxisShear,
                Trace: res.FullTrace));
        }

        string methodLabel = cfg.SteelMethod == Aisc360DesignMethod.Lrfd ? "LRFD" : "ASD";
        return FinalizeSummary(
            member,
            section.Name,
            material.Name,
            DesignCodeFamily.Aisc360,
            $"ANSI/AISC 360-22 ({methodLabel})",
            methodLabel,
            memberLength,
            checks);
    }

    private static MemberDesignSummary EvaluateConcreteMember(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (!material.CompressiveStrength.HasValue || material.CompressiveStrength.Value.Pascals <= 0.0)
        {
            return BuildUnsupported(
                member,
                section.Name,
                material.Name,
                memberLength,
                $"Concrete material '{material.Name}' requires a positive CompressiveStrength (f'c) for ACI 318-19 checks.");
        }

        List<LoadCandidate> candidates = FilterForMethod(allCandidates, LoadCombinationType.Lrfd, cfg);
        (Length width, Length depth) = ResolveRectangularDimensions(section);

        bool isColumn = ClassifyConcreteAsColumn(model, member, section, material, candidates, cfg);

        var checks = new List<MemberComboCheckResult>(candidates.Count);

        if (isColumn)
        {
            double coverM = Math.Min(cfg.ConcreteCoverMeters, depth.Meters * 0.40);
            double astM2 = Math.Clamp(cfg.ConcreteColumnSteelRatio, 0.005, 0.08) * width.Meters * depth.Meters;
            var colParams = Aci318ColumnParameters.CreateSymmetricRectangular(
                width: width,
                depth: depth,
                coverToBarCentroid: Length.FromMeters(coverM),
                totalSteelArea: Area.FromSquareMeters(astM2),
                numberOfLayers: 2,
                confinement: cfg.ConcreteConfinement,
                steelYieldStrength: Stress.FromPascals(cfg.RebarYieldStrengthPa));

            foreach (LoadCandidate cand in candidates)
            {
                if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
                {
                    continue;
                }

                Aci318ColumnResult res = Aci318MemberChecker.EvaluateColumnMember(model, member, mr, colParams, cand.Id);
                checks.Add(new MemberComboCheckResult(
                    CombinationId: cand.Id,
                    CombinationName: cand.Name,
                    IsCombination: cand.IsCombination,
                    Dcr: res.DemandCapacityRatio,
                    GoverningLimitState: "ACI 318-19 §22.4 (Column P-M Interaction)",
                    IsPassing: res.IsPassing,
                    AxialForce: Force.FromNewtons(-res.Demands.FactoredAxialForce.Newtons),
                    MajorMoment: res.Demands.FactoredMoment,
                    MinorMoment: mr.MaxAbsMomentY,
                    MajorShear: mr.MaxAbsShearY,
                    MinorShear: mr.MaxAbsShearZ,
                    Trace: res.Trace));
            }

            return FinalizeSummary(
                member,
                section.Name,
                material.Name,
                DesignCodeFamily.Aci318Column,
                "ACI 318-19 (Column P-M)",
                "Strength",
                memberLength,
                checks);
        }
        else
        {
            double coverM = Math.Min(cfg.ConcreteCoverMeters, depth.Meters * 0.35);
            double effDepthM = Math.Max(depth.Meters * 0.5, depth.Meters - coverM);
            double asM2 = Math.Clamp(cfg.ConcreteBeamSteelRatio, 0.002, 0.04) * width.Meters * effDepthM;

            var beamParams = new Aci318BeamParameters
            {
                WebWidth = width,
                OverallDepth = depth,
                EffectiveDepth = Length.FromMeters(effDepthM),
                TensionSteelArea = Area.FromSquareMeters(asM2),
                SteelYieldStrength = Stress.FromPascals(cfg.RebarYieldStrengthPa),
                StirrupArea = Area.FromSquareMeters(cfg.StirrupAreaSquareMeters),
                StirrupSpacing = Length.FromMeters(cfg.StirrupSpacingMeters),
            };

            foreach (LoadCandidate cand in candidates)
            {
                if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
                {
                    continue;
                }

                Aci318BeamDesignResult res = Aci318MemberChecker.EvaluateBeamMember(model, member, mr, beamParams, cand.Id);
                checks.Add(new MemberComboCheckResult(
                    CombinationId: cand.Id,
                    CombinationName: cand.Name,
                    IsCombination: cand.IsCombination,
                    Dcr: res.GoverningDcr,
                    GoverningLimitState: res.GoverningLimitState,
                    IsPassing: res.IsPassing,
                    AxialForce: Force.FromNewtons(-res.Demands.FactoredAxialForce.Newtons),
                    MajorMoment: res.Demands.FactoredMoment,
                    MinorMoment: mr.MaxAbsMomentY,
                    MajorShear: res.Demands.FactoredShear,
                    MinorShear: mr.MaxAbsShearZ,
                    Trace: res.FullTrace));
            }

            return FinalizeSummary(
                member,
                section.Name,
                material.Name,
                DesignCodeFamily.Aci318Beam,
                "ACI 318-19 (Beam)",
                "Strength",
                memberLength,
                checks);
        }
    }

    private static MemberDesignSummary EvaluateWoodMember(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        LoadCombinationType preferred = cfg.WoodMethod == NdsDesignMethod.Lrfd
            ? LoadCombinationType.Lrfd
            : LoadCombinationType.Asd;
        List<LoadCandidate> candidates = FilterForMethod(allCandidates, preferred, cfg);

        (Length width, Length depth) = ResolveRectangularDimensions(section);

        var refVals = new NdsReferenceValues
        {
            Fb = Stress.FromPascals(cfg.WoodReferenceFbPa),
            Ft = Stress.FromPascals(cfg.WoodReferenceFtPa),
            Fv = Stress.FromPascals(cfg.WoodReferenceFvPa),
            Fc = Stress.FromPascals(cfg.WoodReferenceFcPa),
            E = material.LongitudinalElasticModulus,
            EMin = Stress.FromPascals(Math.Min(cfg.WoodReferenceEMinPa, material.LongitudinalElasticModulus.Pascals)),
        };

        var ndsParams = new NdsMemberParameters
        {
            DesignMethod = cfg.WoodMethod,
            ProductType = cfg.WoodProductType,
            LoadDurationFactorCd = cfg.WoodLoadDurationCd,
            WetService = cfg.WoodWetService ? NdsWetServiceFactors.WetDimensionLumber : NdsWetServiceFactors.Dry,
            Size = cfg.WoodProductType == NdsWoodProductType.SawnLumber && depth.ToInches() > 12.0
                ? new NdsSizeFactors(Fb: NdsSizeFactors.ForDeepSawnTimberBending(depth))
                : NdsSizeFactors.Unity,
            RepetitiveMemberFactorCr = cfg.WoodRepetitiveFactorCr,
            EffectiveLengthFactorMajor = cfg.Kx,
            EffectiveLengthFactorMinor = cfg.Ky,
            CompressionEdgeUnbracedLength = cfg.ContinuouslyBracedCompressionFlange ? Length.Zero : null,
        };

        var checks = new List<MemberComboCheckResult>(candidates.Count);
        foreach (LoadCandidate cand in candidates)
        {
            if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            NdsMemberDemands demands = NdsMemberDemands.FromMemberResult(mr, cand.Id);
            NdsDesignResult res = NdsMemberChecker.Evaluate(
                width,
                depth,
                mr.Length,
                refVals,
                demands,
                ndsParams,
                section.Name);

            checks.Add(new MemberComboCheckResult(
                CombinationId: cand.Id,
                CombinationName: cand.Name,
                IsCombination: cand.IsCombination,
                Dcr: res.GoverningDcr,
                GoverningLimitState: res.GoverningLimitState,
                IsPassing: res.IsPassing,
                AxialForce: res.Demands.AxialForce,
                MajorMoment: res.Demands.MajorAxisMoment,
                MinorMoment: res.Demands.MinorAxisMoment,
                MajorShear: res.Demands.MajorAxisShear,
                MinorShear: res.Demands.MinorAxisShear,
                Trace: res.FullTrace));
        }

        string methodLabel = cfg.WoodMethod == NdsDesignMethod.Lrfd ? "LRFD" : "ASD";
        return FinalizeSummary(
            member,
            section.Name,
            material.Name,
            DesignCodeFamily.AwcNds,
            $"AWC NDS ({methodLabel})",
            methodLabel,
            memberLength,
            checks);
    }

    private static MemberDesignSummary EvaluateColdFormedMember(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (!material.YieldStrength.HasValue || material.YieldStrength.Value.Pascals <= 0.0)
        {
            return BuildUnsupported(
                member,
                section.Name,
                material.Name,
                memberLength,
                $"Cold-formed steel '{material.Name}' requires a positive YieldStrength (Fy) for AISI S100 checks.");
        }

        LoadCombinationType preferred = cfg.ColdFormedMethod == AisiS100DesignMethod.Lrfd
            ? LoadCombinationType.Lrfd
            : LoadCombinationType.Asd;
        List<LoadCandidate> candidates = FilterForMethod(allCandidates, preferred, cfg);

        var cfsParams = new AisiS100MemberParameters
        {
            DesignMethod = cfg.ColdFormedMethod,
            EffectiveLengthFactorX = cfg.Kx,
            EffectiveLengthFactorY = cfg.Ky,
            UnbracedLengthLb = cfg.ContinuouslyBracedCompressionFlange ? Length.Zero : null,
        };

        var checks = new List<MemberComboCheckResult>(candidates.Count);
        foreach (LoadCandidate cand in candidates)
        {
            if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            AisiS100DesignResult res = AisiS100MemberChecker.EvaluateMember(model, member, mr, cfsParams, cand.Id);
            checks.Add(new MemberComboCheckResult(
                CombinationId: cand.Id,
                CombinationName: cand.Name,
                IsCombination: cand.IsCombination,
                Dcr: res.GoverningDcr,
                GoverningLimitState: res.GoverningLimitState,
                IsPassing: res.IsPassing,
                AxialForce: res.Demands.AxialForce,
                MajorMoment: res.Demands.MajorAxisMoment,
                MinorMoment: res.Demands.MinorAxisMoment,
                MajorShear: res.Demands.MajorAxisShear,
                MinorShear: mr.MaxAbsShearZ,
                Trace: res.FullTrace));
        }

        string methodLabel = cfg.ColdFormedMethod == AisiS100DesignMethod.Lrfd ? "LRFD" : "ASD";
        return FinalizeSummary(
            member,
            section.Name,
            material.Name,
            DesignCodeFamily.AisiS100,
            $"AISI S100 ({methodLabel})",
            methodLabel,
            memberLength,
            checks);
    }

    private static MemberDesignSummary FinalizeSummary(
        FrameMember member,
        string sectionName,
        string materialName,
        DesignCodeFamily codeFamily,
        string codeLabel,
        string methodLabel,
        Length memberLength,
        List<MemberComboCheckResult> checks)
    {
        if (checks.Count == 0)
        {
            return BuildUnsupported(
                member,
                sectionName,
                materialName,
                memberLength,
                "No member force results were recovered for this member.");
        }

        List<MemberComboCheckResult> orderedChecks = checks
            .OrderByDescending(c => double.IsNaN(c.Dcr) ? double.PositiveInfinity : c.Dcr)
            .ThenBy(c => c.CombinationId, StringComparer.Ordinal)
            .ToList();

        MemberComboCheckResult gov = orderedChecks[0];
        bool allPassing = orderedChecks.All(c => c.IsPassing);

        return new MemberDesignSummary
        {
            MemberId = member.Id,
            MemberLabel = member.Label,
            SectionName = sectionName,
            MaterialName = materialName,
            CodeFamily = codeFamily,
            CodeLabel = codeLabel,
            MethodLabel = methodLabel,
            MemberLength = memberLength,
            IsEvaluated = true,
            GoverningComboId = gov.CombinationId,
            GoverningComboName = gov.CombinationName,
            GoverningDcr = gov.Dcr,
            GoverningLimitState = gov.GoverningLimitState,
            IsPassing = allPassing && gov.IsPassing,
            GoverningAxial = gov.AxialForce,
            GoverningMajorMoment = gov.MajorMoment,
            GoverningMinorMoment = gov.MinorMoment,
            GoverningMajorShear = gov.MajorShear,
            GoverningMinorShear = gov.MinorShear,
            GoverningTrace = gov.Trace,
            AllComboChecks = orderedChecks,
        };
    }

    private static MemberDesignSummary BuildUnsupported(
        FrameMember member,
        string sectionName,
        string materialName,
        Length memberLength,
        string diagnosticNote) => new()
    {
        MemberId = member.Id,
        MemberLabel = member.Label,
        SectionName = sectionName,
        MaterialName = materialName,
        CodeFamily = DesignCodeFamily.Unsupported,
        CodeLabel = "Not Evaluated",
        MethodLabel = "—",
        MemberLength = memberLength,
        IsEvaluated = false,
        DiagnosticNote = diagnosticNote,
    };

    private static List<LoadCandidate> CollectLoadCandidates(
        StructuralModel model,
        LinearStaticAnalysisResult analysisResult,
        DesignCheckSettings cfg)
    {
        var list = new List<LoadCandidate>();

        foreach ((string id, LoadCaseResult res) in analysisResult.LoadCombinationResults)
        {
            if (!res.IsSuccess)
            {
                continue;
            }

            LoadCombination? combo = model.LoadCombinations.GetValueOrDefault(id);
            LoadCombinationType? comboType = combo?.CombinationType;
            if (!cfg.IncludeServiceCombinations && comboType == LoadCombinationType.Service)
            {
                continue;
            }

            list.Add(new LoadCandidate(id, combo?.Name ?? id, IsCombination: true, comboType, res));
        }

        if (list.Count > 0)
        {
            return list;
        }

        foreach ((string id, LoadCaseResult res) in analysisResult.LoadCaseResults)
        {
            if (!res.IsSuccess)
            {
                continue;
            }

            LoadCase? lc = model.LoadCases.GetValueOrDefault(id);
            list.Add(new LoadCandidate(id, lc?.Name ?? id, IsCombination: false, null, res));
        }

        return list;
    }

    private static List<LoadCandidate> FilterForMethod(
        IReadOnlyList<LoadCandidate> allCandidates,
        LoadCombinationType preferredType,
        DesignCheckSettings cfg)
    {
        if (!cfg.FilterCombinationsByMethod)
        {
            return [.. allCandidates];
        }

        List<LoadCandidate> matched = allCandidates
            .Where(c => c.IsCombination && c.CombinationType == preferredType)
            .ToList();

        return matched.Count > 0 ? matched : [.. allCandidates];
    }

    private static bool ClassifyConcreteAsColumn(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        IReadOnlyList<LoadCandidate> candidates,
        DesignCheckSettings cfg)
    {
        if (cfg.ConcreteRole == ConcreteMemberRole.Column)
        {
            return true;
        }

        if (cfg.ConcreteRole == ConcreteMemberRole.Beam)
        {
            return false;
        }

        if (model.Nodes.TryGetValue(member.StartNodeId, out StructuralNode? nI) &&
            model.Nodes.TryGetValue(member.EndNodeId, out StructuralNode? nJ))
        {
            double dx = Math.Abs(nJ.X.Meters - nI.X.Meters);
            double dy = Math.Abs(nJ.Y.Meters - nI.Y.Meters);
            double dz = Math.Abs(nJ.Z.Meters - nI.Z.Meters);
            double len = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (len > 1e-6 && (dy / len) > 0.707)
            {
                return true;
            }
        }

        double fcPa = material.CompressiveStrength?.Pascals ?? 0.0;
        double thresholdN = 0.10 * fcPa * section.Area.SquareMeters;
        foreach (LoadCandidate cand in candidates)
        {
            if (cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                double maxAbsAxial = Math.Max(Math.Abs(mr.MaxAxialForce.Newtons), Math.Abs(mr.MinAxialForce.Newtons));
                if (maxAbsAxial > thresholdN)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (Length Width, Length Depth) ResolveRectangularDimensions(CrossSection section)
    {
        if (section.Dimensions is { Width: not null, Depth: not null } dims)
        {
            return (dims.Width.Value, dims.Depth.Value);
        }

        double area = Math.Max(section.Area.SquareMeters, 1e-4);
        double iz = Math.Max(section.InertiaZ.MetersToFourth, 1e-8);
        double depthM = Math.Clamp(Math.Sqrt(12.0 * iz / area), 0.05, 5.0);
        double widthM = Math.Clamp(area / depthM, 0.05, 5.0);
        return (Length.FromMeters(widthM), Length.FromMeters(depthM));
    }

    private static Length ComputeMemberLength(StructuralModel model, FrameMember member)
    {
        if (model.Nodes.TryGetValue(member.StartNodeId, out StructuralNode? nI) &&
            model.Nodes.TryGetValue(member.EndNodeId, out StructuralNode? nJ))
        {
            double dx = nJ.X.Meters - nI.X.Meters;
            double dy = nJ.Y.Meters - nI.Y.Meters;
            double dz = nJ.Z.Meters - nI.Z.Meters;
            return Length.FromMeters(Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)));
        }

        return Length.Zero;
    }

    private static DesignCheckSettings NormalizeSettings(DesignCheckSettings s) => s with
    {
        Kx = double.IsFinite(s.Kx) && s.Kx > 0.0 ? s.Kx : 1.0,
        Ky = double.IsFinite(s.Ky) && s.Ky > 0.0 ? s.Ky : 1.0,
        Kz = double.IsFinite(s.Kz) && s.Kz > 0.0 ? s.Kz : 1.0,
        ConcreteBeamSteelRatio = double.IsFinite(s.ConcreteBeamSteelRatio) ? Math.Clamp(s.ConcreteBeamSteelRatio, 0.002, 0.04) : 0.010,
        ConcreteColumnSteelRatio = double.IsFinite(s.ConcreteColumnSteelRatio) ? Math.Clamp(s.ConcreteColumnSteelRatio, 0.005, 0.08) : 0.020,
        ConcreteCoverMeters = double.IsFinite(s.ConcreteCoverMeters) && s.ConcreteCoverMeters > 0.0 ? s.ConcreteCoverMeters : 0.0635,
        StirrupAreaSquareMeters = double.IsFinite(s.StirrupAreaSquareMeters) && s.StirrupAreaSquareMeters >= 0.0 ? s.StirrupAreaSquareMeters : 0.0001419352,
        StirrupSpacingMeters = double.IsFinite(s.StirrupSpacingMeters) && s.StirrupSpacingMeters >= 0.0 ? s.StirrupSpacingMeters : 0.2032,
        RebarYieldStrengthPa = double.IsFinite(s.RebarYieldStrengthPa) && s.RebarYieldStrengthPa > 0.0 ? s.RebarYieldStrengthPa : 413_685_437.59,
        WoodLoadDurationCd = double.IsFinite(s.WoodLoadDurationCd) && s.WoodLoadDurationCd > 0.0 ? s.WoodLoadDurationCd : 1.0,
        WoodRepetitiveFactorCr = double.IsFinite(s.WoodRepetitiveFactorCr) && s.WoodRepetitiveFactorCr > 0.0 ? s.WoodRepetitiveFactorCr : 1.0,
        WoodReferenceFbPa = double.IsFinite(s.WoodReferenceFbPa) && s.WoodReferenceFbPa > 0.0 ? s.WoodReferenceFbPa : 6_205_281.56,
        WoodReferenceFtPa = double.IsFinite(s.WoodReferenceFtPa) && s.WoodReferenceFtPa > 0.0 ? s.WoodReferenceFtPa : 3_964_485.44,
        WoodReferenceFvPa = double.IsFinite(s.WoodReferenceFvPa) && s.WoodReferenceFvPa > 0.0 ? s.WoodReferenceFvPa : 1_241_056.31,
        WoodReferenceFcPa = double.IsFinite(s.WoodReferenceFcPa) && s.WoodReferenceFcPa > 0.0 ? s.WoodReferenceFcPa : 9_307_922.34,
        WoodReferenceEMinPa = double.IsFinite(s.WoodReferenceEMinPa) && s.WoodReferenceEMinPa > 0.0 ? s.WoodReferenceEMinPa : 3_998_959_230.0,
    };
}
