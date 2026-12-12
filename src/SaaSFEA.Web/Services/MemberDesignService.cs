using System.Collections.Immutable;
using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Design.AisiS100;
using SaaSFEA.Core.Design.Nds;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Evaluates all solved <see cref="FrameMember"/> and concrete <see cref="ShellElement"/> entities in a
/// <see cref="StructuralModel"/> against ANSI/AISC 360-22, ACI 318-19 (Phase 7 auto-rebar sizing, biaxial
/// P-Mx-My &amp; §6.6.4 slenderness, §22.7 torsion, §24.2 cracked deflection, Wood-Armer two-way slabs, and
/// §22.6 punching shear), AWC NDS, and AISI S100.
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
    /// Evaluates every member and concrete shell/punching-shear joint in <paramref name="model"/> across all
    /// applicable load combinations (or primary load cases if no combinations exist) in <paramref name="analysisResult"/>.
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
            MemberDesignSummary summary = EvaluateSingleMember(model, member, allCandidates, analysisResult, cfg);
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

        List<SlabElementDesignSummary> slabResults = EvaluateConcreteSlabs(model, allCandidates, cfg);
        List<PunchingShearDesignSummary> punchingResults = EvaluatePunchingShearJoints(model, allCandidates, cfg);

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
            SlabResults = slabResults,
            PunchingShearResults = punchingResults,
        };
    }

    /// <summary>
    /// Evaluates ACI 318-19 §22.6 two-way punching shear interactively at a specific slab node
    /// with optional geometry and location overrides.
    /// </summary>
    public static PunchingShearDesignSummary? EvaluatePunchingShearAtNode(
        StructuralModel model,
        LinearStaticAnalysisResult analysisResult,
        string nodeId,
        Aci318ColumnLocation? locationOverride = null,
        Length? columnC1Override = null,
        Length? columnC2Override = null,
        bool? applySizeEffectOverride = null,
        DesignCheckSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(analysisResult);
        if (string.IsNullOrWhiteSpace(nodeId) || !model.Nodes.ContainsKey(nodeId))
        {
            return null;
        }

        DesignCheckSettings cfg = NormalizeSettings(settings ?? DesignCheckSettings.Default);
        List<LoadCandidate> allCandidates = CollectLoadCandidates(model, analysisResult, cfg);
        List<LoadCandidate> candidates = FilterForMethod(allCandidates, LoadCombinationType.Lrfd, cfg);
        if (candidates.Count == 0)
        {
            return null;
        }

        return EvaluatePunchingAtSingleNode(
            model,
            nodeId,
            candidates,
            cfg,
            locationOverride,
            columnC1Override,
            columnC2Override,
            applySizeEffectOverride);
    }

    private static MemberDesignSummary EvaluateSingleMember(
        StructuralModel model,
        FrameMember member,
        IReadOnlyList<LoadCandidate> allCandidates,
        LinearStaticAnalysisResult analysisResult,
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
            MaterialCategory.Concrete => EvaluateConcreteMember(model, member, section, material, memberLength, allCandidates, analysisResult, cfg),
            MaterialCategory.Wood => EvaluateWoodMember(model, member, section, material, memberLength, allCandidates, cfg),
            MaterialCategory.ColdFormed => EvaluateColdFormedMember(model, member, section, material, memberLength, allCandidates, cfg),
            _ => BuildUnsupported(
                member,
                section.Name,
                material.Name,
                memberLength,
                $"Material category '{material.Category}' has no automated code check (supported: Steel, Concrete, Wood, Cold-Formed Steel)."),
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
        LinearStaticAnalysisResult analysisResult,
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
        ConcreteMemberRebarOverride? ovr = cfg.ConcreteMemberOverrides.GetValueOrDefault(member.Id);
        bool hasOverride = ovr is { HasAnyOverride: true };
        bool isColumn = ClassifyConcreteAsColumn(model, member, section, material, candidates, cfg, ovr);

        if (isColumn)
        {
            return EvaluateConcreteColumnMember(
                member,
                section,
                material,
                memberLength,
                candidates,
                cfg,
                ovr,
                hasOverride);
        }

        return EvaluateConcreteBeamMember(
            model,
            member,
            section,
            material,
            memberLength,
            candidates,
            analysisResult,
            cfg,
            ovr,
            hasOverride);
    }

    private static MemberDesignSummary EvaluateConcreteColumnMember(
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> candidates,
        DesignCheckSettings cfg,
        ConcreteMemberRebarOverride? ovr,
        bool hasOverride)
    {
        (Length width, Length depth) = ResolveRectangularDimensions(section);
        Aci318ConfinementType confinement = ovr?.ConfinementOverride ?? cfg.ConcreteConfinement;
        Stress fy = Stress.FromPascals(cfg.RebarYieldStrengthPa);

        double minDim = Math.Min(width.Meters, depth.Meters);
        Length clearCover = Length.FromMeters(Math.Clamp(
            ovr?.ClearCoverMeters ?? cfg.ConcreteClearCoverMeters,
            0.005,
            minDim * 0.25));
        Aci318RebarSize tieBar = ResolveRebarSize(
            ovr?.StirrupBarNumber ?? cfg.DefaultBeamStirrupBarNumber,
            Aci318RebarCatalog.No3);
        Length tieSpacing = Length.FromMeters(Math.Max(
            0.05,
            ovr?.StirrupSpacingMeters ?? cfg.StirrupSpacingMeters));

        (int barsAlongX, int barsAlongY, Aci318RebarSize longBar) = ResolveColumnRebarSelection(
            width,
            depth,
            cfg,
            ovr);

        double rawCentroidCoverM = clearCover.Meters + tieBar.Diameter.Meters + (0.5 * longBar.Diameter.Meters);
        Length coverX = Length.FromMeters(Math.Min(rawCentroidCoverM, width.Meters * 0.38));
        Length coverY = Length.FromMeters(Math.Min(rawCentroidCoverM, depth.Meters * 0.38));

        Aci318BiaxialColumnParameters colParams = Aci318BiaxialColumnParameters.CreateSymmetricRectangular(
            widthX: width,
            depthY: depth,
            coverToBarCentroidX: coverX,
            coverToBarCentroidY: coverY,
            barsAlongX: barsAlongX,
            barsAlongY: barsAlongY,
            barArea: longBar.Area,
            confinement: confinement,
            steelYieldStrength: fy,
            breslerAlpha: 1.5,
            stiffnessMethod: Aci318EffectiveStiffnessMethod.ConcreteAndSteel);

        bool enableSlenderness = (ovr?.EnableSlenderness ?? cfg.EnableColumnSlenderness) && memberLength.Meters > 1e-6;
        double kx = ovr?.EffectiveLengthFactorKx is > 0.0 ? ovr.EffectiveLengthFactorKx.Value : cfg.Kx;
        double ky = ovr?.EffectiveLengthFactorKy is > 0.0 ? ovr.EffectiveLengthFactorKy.Value : cfg.Ky;
        double betaDns = Math.Clamp(ovr?.SustainedLoadRatioBetaDns ?? cfg.ColumnSustainedBetaDns, 0.0, 1.0);

        var checks = new List<MemberComboCheckResult>(candidates.Count);
        foreach (LoadCandidate cand in candidates)
        {
            if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            double minAxial = mr.MinAxialForce.Newtons;
            double maxAxial = mr.MaxAxialForce.Newtons;
            double governingAxialFea = Math.Abs(minAxial) >= Math.Abs(maxAxial) ? minAxial : maxAxial;
            Force pu = Force.FromNewtons(-governingAxialFea);

            Aci318SlendernessAxisInput? slenderX = enableSlenderness
                ? BuildSlendernessAxisInput(memberLength, kx, mr, isMajorZAxis: true, betaDns)
                : null;
            Aci318SlendernessAxisInput? slenderY = enableSlenderness
                ? BuildSlendernessAxisInput(memberLength, ky, mr, isMajorZAxis: false, betaDns)
                : null;

            var demands = new Aci318BiaxialColumnDemands
            {
                FactoredAxialForce = pu,
                FactoredMomentX = mr.MaxAbsMomentZ,
                FactoredMomentY = mr.MaxAbsMomentY,
                SlendernessX = slenderX,
                SlendernessY = slenderY,
                LoadCombinationId = cand.Id,
            };

            Aci318BiaxialColumnResult res = Aci318BiaxialColumn.Evaluate(material, colParams, demands);
            string limitState = (!res.SlendernessX.IsStable || !res.SlendernessY.IsStable)
                ? "ACI 318-19 §6.6.4.5.2 (Column Slenderness Instability)"
                : (res.SlendernessX.IsSlender || res.SlendernessY.IsSlender)
                    ? $"{res.GoverningMethod} [Slender §6.6.4]"
                    : res.GoverningMethod;

            var colDetail = new ConcreteColumnComboDetail(
                Parameters: colParams,
                BiaxialResult: res,
                ClearCover: clearCover,
                LongitudinalBar: longBar,
                BarsAlongX: barsAlongX,
                BarsAlongY: barsAlongY,
                TieBar: tieBar,
                TieSpacing: tieSpacing);

            checks.Add(new MemberComboCheckResult(
                CombinationId: cand.Id,
                CombinationName: cand.Name,
                IsCombination: cand.IsCombination,
                Dcr: res.GoverningDcr,
                GoverningLimitState: limitState,
                IsPassing: res.IsPassing,
                AxialForce: Force.FromNewtons(-res.Demands.FactoredAxialForce.Newtons),
                MajorMoment: res.DesignMomentDemandX,
                MinorMoment: res.DesignMomentDemandY,
                MajorShear: mr.MaxAbsShearY,
                MinorShear: mr.MaxAbsShearZ,
                Trace: res.Trace,
                ConcreteColumnDetail: colDetail));
        }

        return FinalizeSummary(
            member,
            section.Name,
            material.Name,
            DesignCodeFamily.Aci318Column,
            "ACI 318-19 (Biaxial Column P-M)",
            "Strength",
            memberLength,
            checks,
            hasConcreteOverride: hasOverride);
    }

    private static MemberDesignSummary EvaluateConcreteBeamMember(
        StructuralModel model,
        FrameMember member,
        CrossSection section,
        Material material,
        Length memberLength,
        IReadOnlyList<LoadCandidate> candidates,
        LinearStaticAnalysisResult analysisResult,
        DesignCheckSettings cfg,
        ConcreteMemberRebarOverride? ovr,
        bool hasOverride)
    {
        (Length webWidth, Length depth, Length? flangeWidth, Length? flangeThickness) = ResolveConcreteBeamDimensions(section);
        Stress fy = Stress.FromPascals(cfg.RebarYieldStrengthPa);

        Length clearCover = Length.FromMeters(Math.Clamp(
            ovr?.ClearCoverMeters ?? cfg.ConcreteClearCoverMeters,
            0.005,
            Math.Min(webWidth.Meters, depth.Meters) * 0.25));
        Aci318RebarSize stirrupBar = ResolveRebarSize(
            ovr?.StirrupBarNumber ?? cfg.DefaultBeamStirrupBarNumber,
            Aci318RebarCatalog.No3);
        Length stirrupSpacing = Length.FromMeters(Math.Max(
            0.05,
            ovr?.StirrupSpacingMeters ?? cfg.StirrupSpacingMeters));
        Area stirrupArea = ovr?.StirrupBarNumber is not null
            ? stirrupBar.Area * 2
            : Area.FromSquareMeters(cfg.StirrupAreaSquareMeters);
        Length maxAgg = Length.FromMeters(Math.Clamp(
            ovr?.MaxAggregateSizeMeters ?? Length.FromInches(0.75).Meters,
            0.005,
            0.05));

        double peakMuNm = 0.0;
        foreach (LoadCandidate cand in candidates)
        {
            if (cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                peakMuNm = Math.Max(peakMuNm, mr.MaxAbsMomentZ.NewtonMeters);
            }
        }

        bool hasManualTensionOverride = ovr?.TensionBarNumber is not null && ovr?.TensionBarCount is not null;
        bool useAutoSize = ovr?.AutoSizeRebar ?? (cfg.AutoSizeConcreteBeamRebar && !hasManualTensionOverride);

        Aci318BeamSizingResult? sizingResult = null;
        Aci318RebarLayout? tensionLayout = null;
        Aci318RebarLayout? compressionLayout = null;

        if (useAutoSize)
        {
            var sizingInput = new Aci318BeamSizingInput
            {
                WebWidth = webWidth,
                EffectiveFlangeWidth = flangeWidth,
                FlangeThickness = flangeThickness,
                OverallDepth = depth,
                ClearCover = clearCover,
                StirrupBar = stirrupBar,
                MaxAggregateSize = maxAgg,
                SteelYieldStrength = fy,
            };

            sizingResult = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
                material,
                sizingInput,
                Moment.FromNewtonMeters(peakMuNm));

            if (sizingResult.IsDesignValid && sizingResult.SelectedTensionLayout is not null)
            {
                tensionLayout = sizingResult.SelectedTensionLayout;
                compressionLayout = sizingResult.SelectedCompressionLayout;
            }
        }
        else
        {
            Aci318RebarSize tensionBar = ResolveRebarSize(ovr?.TensionBarNumber, Aci318RebarCatalog.No8);
            int defaultCount = Math.Max(2, (int)Math.Ceiling(
                (Math.Clamp(cfg.ConcreteBeamSteelRatio, 0.002, 0.04) * webWidth.Meters * Math.Max(depth.Meters * 0.5, depth.Meters - clearCover.Meters - stirrupBar.Diameter.Meters - 0.5 * tensionBar.Diameter.Meters))
                / tensionBar.Area.SquareMeters));
            int tensionCount = Math.Clamp(ovr?.TensionBarCount ?? defaultCount, 1, 24);

            tensionLayout = BuildManualBeamLayout(
                webWidth,
                depth,
                clearCover,
                stirrupBar,
                maxAgg,
                fy,
                tensionBar,
                tensionCount,
                isCompressionFace: false);

            if (ovr?.CompressionBarCount is > 0)
            {
                Aci318RebarSize compBar = ResolveRebarSize(ovr.CompressionBarNumber, Aci318RebarCatalog.No6);
                compressionLayout = BuildManualBeamLayout(
                    webWidth,
                    depth,
                    clearCover,
                    stirrupBar,
                    maxAgg,
                    fy,
                    compBar,
                    Math.Clamp(ovr.CompressionBarCount.Value, 1, 16),
                    isCompressionFace: true);
            }
        }

        double effDepthM;
        double extremeTensionDepthM;
        Area tensionArea;
        Area compressionArea = Area.Zero;
        Length compressionDepth = Length.Zero;

        if (tensionLayout is not null)
        {
            effDepthM = tensionLayout.EffectiveDepth.Meters;
            extremeTensionDepthM = tensionLayout.ExtremeLayerDepth.Meters;
            tensionArea = tensionLayout.TotalArea;
        }
        else
        {
            double fallbackCover = Math.Min(cfg.ConcreteCoverMeters, depth.Meters * 0.35);
            effDepthM = Math.Max(depth.Meters * 0.5, depth.Meters - fallbackCover);
            extremeTensionDepthM = effDepthM;
            tensionArea = Area.FromSquareMeters(Math.Clamp(cfg.ConcreteBeamSteelRatio, 0.002, 0.04) * webWidth.Meters * effDepthM);
        }

        if (compressionLayout is not null && compressionLayout.EffectiveDepth.Meters < effDepthM)
        {
            compressionArea = compressionLayout.TotalArea;
            compressionDepth = compressionLayout.EffectiveDepth;
        }

        var beamParams = new Aci318BeamParameters
        {
            WebWidth = webWidth,
            EffectiveFlangeWidth = flangeWidth,
            FlangeThickness = flangeThickness,
            OverallDepth = depth,
            EffectiveDepth = Length.FromMeters(effDepthM),
            ExtremeTensionDepth = Length.FromMeters(extremeTensionDepthM),
            TensionSteelArea = tensionArea,
            CompressionSteelArea = compressionArea,
            CompressionSteelDepth = compressionDepth,
            SteelYieldStrength = fy,
            StirrupArea = stirrupArea,
            StirrupSpacing = stirrupSpacing,
        };

        // Evaluate §24.2 serviceability cracked deflection from primary Dead + Live load cases
        Aci318DeflectionResult? deflectionResult = EvaluateBeamCrackedDeflection(
            model,
            member,
            material,
            memberLength,
            webWidth,
            flangeWidth,
            flangeThickness,
            depth,
            beamParams,
            analysisResult,
            ovr);

        // Determine if closed stirrup core x1, y1 is positive for §22.7 torsion evaluation
        double x1In = webWidth.ToInches() - (2.0 * clearCover.ToInches()) - stirrupBar.Diameter.ToInches();
        double y1In = depth.ToInches() - (2.0 * clearCover.ToInches()) - stirrupBar.Diameter.ToInches();
        bool canEvaluateTorsion = x1In > 0.25 && y1In > 0.25;

        Aci318TorsionParameters? torsionParams = canEvaluateTorsion
            ? new Aci318TorsionParameters
            {
                WebWidth = webWidth,
                OverallDepth = depth,
                EffectiveDepth = Length.FromMeters(effDepthM),
                ClearCover = clearCover,
                StirrupBarDiameter = stirrupBar.Diameter,
                OverhangingFlangeCount = flangeWidth.HasValue && flangeThickness.HasValue ? 2 : 0,
                OverhangingFlangeWidth = flangeWidth.HasValue
                    ? Length.FromMeters(Math.Max(0.0, 0.5 * (flangeWidth.Value.Meters - webWidth.Meters)))
                    : Length.Zero,
                FlangeThickness = flangeThickness ?? Length.Zero,
                LongitudinalYieldStrength = fy,
                TransverseYieldStrength = fy,
                TorsionType = ovr?.TorsionType ?? cfg.DefaultTorsionType,
                ProvidedSingleLegStirrupArea = stirrupArea * 0.5,
                ProvidedStirrupSpacing = stirrupSpacing,
            }
            : null;

        var checks = new List<MemberComboCheckResult>(candidates.Count);
        foreach (LoadCandidate cand in candidates)
        {
            if (!cand.Result.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            Aci318BeamDesignResult res = Aci318MemberChecker.EvaluateBeamMember(model, member, mr, beamParams, cand.Id);

            Aci318TorsionShearResult? torsionRes = torsionParams is not null
                ? Aci318TorsionAndDeflection.EvaluateTorsionAndShear(
                    material,
                    torsionParams,
                    mr.MaxAbsTorsion,
                    res.Demands.FactoredShear,
                    res.Demands.FactoredAxialForce)
                : null;

            double govDcr = res.GoverningDcr;
            string govLimit = res.GoverningLimitState;
            bool isPassing = res.IsPassing;

            if (torsionRes is not null && torsionRes.IsTorsionRequired)
            {
                if (torsionRes.GoverningDcr > govDcr)
                {
                    govDcr = torsionRes.GoverningDcr;
                    govLimit = "ACI 318-19 §22.7 (Combined Torsion + Shear)";
                }

                if (!torsionRes.IsPassing)
                {
                    isPassing = false;
                }
            }

            if (sizingResult is { IsDesignValid: false } && !isPassing)
            {
                govLimit = $"{govLimit} [Auto-Sizing Limit]";
            }

            var traceSteps = new List<CalculationTraceStep>();
            if (sizingResult is not null)
            {
                traceSteps.AddRange(sizingResult.Trace.Steps);
            }

            traceSteps.AddRange(res.FullTrace.Steps);

            if (torsionRes is not null)
            {
                traceSteps.AddRange(torsionRes.Trace.Steps);
            }

            if (deflectionResult is not null)
            {
                traceSteps.AddRange(deflectionResult.Trace.Steps);
            }

            var beamDetail = new ConcreteBeamComboDetail(
                Parameters: beamParams,
                BeamResult: res,
                SizingResult: sizingResult,
                EffectiveTensionLayout: tensionLayout,
                EffectiveCompressionLayout: compressionLayout,
                TorsionResult: torsionRes,
                DeflectionResult: deflectionResult,
                ClearCover: clearCover,
                StirrupBar: stirrupBar,
                StirrupSpacing: stirrupSpacing);

            checks.Add(new MemberComboCheckResult(
                CombinationId: cand.Id,
                CombinationName: cand.Name,
                IsCombination: cand.IsCombination,
                Dcr: govDcr,
                GoverningLimitState: govLimit,
                IsPassing: isPassing,
                AxialForce: Force.FromNewtons(-res.Demands.FactoredAxialForce.Newtons),
                MajorMoment: res.Demands.FactoredMoment,
                MinorMoment: mr.MaxAbsMomentY,
                MajorShear: res.Demands.FactoredShear,
                MinorShear: mr.MaxAbsShearZ,
                Trace: new CalculationTrace(traceSteps),
                ConcreteBeamDetail: beamDetail));
        }

        string codeLabel = tensionLayout is not null
            ? $"ACI 318-19 (Beam: {tensionLayout.ShortCallout})"
            : "ACI 318-19 (Beam)";

        return FinalizeSummary(
            member,
            section.Name,
            material.Name,
            DesignCodeFamily.Aci318Beam,
            codeLabel,
            "Strength",
            memberLength,
            checks,
            hasConcreteOverride: hasOverride);
    }

    private static List<SlabElementDesignSummary> EvaluateConcreteSlabs(
        StructuralModel model,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (model.Shells.Count == 0 || allCandidates.Count == 0)
        {
            return [];
        }

        List<LoadCandidate> candidates = FilterForMethod(allCandidates, LoadCombinationType.Lrfd, cfg);
        Aci318RebarSize barX = ResolveRebarSize(cfg.SlabBarNumberX, Aci318RebarCatalog.No5);
        Aci318RebarSize barY = ResolveRebarSize(cfg.SlabBarNumberY, Aci318RebarCatalog.No5);
        Stress fy = Stress.FromPascals(cfg.RebarYieldStrengthPa);

        var results = new List<SlabElementDesignSummary>();

        foreach (ShellElement shell in model.Shells.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            if (!model.Materials.TryGetValue(shell.MaterialId, out Material? material) ||
                material.Category != MaterialCategory.Concrete ||
                !material.CompressiveStrength.HasValue ||
                material.CompressiveStrength.Value.Pascals <= 0.0)
            {
                continue;
            }

            double maxAllowCoverM = Math.Max(0.002, (shell.Thickness.Meters - barX.Diameter.Meters - barY.Diameter.Meters) * 0.40);
            Length slabCover = Length.FromMeters(Math.Min(cfg.SlabClearCoverMeters, maxAllowCoverM));
            var slabParams = new Aci318TwoWaySlabParameters
            {
                SlabThickness = shell.Thickness,
                ClearCover = slabCover,
                BarSizeX = barX,
                BarSizeY = barY,
                SteelYieldStrength = fy,
            };

            if (slabParams.ResolveEffectiveDepthX().Meters <= 0.0 ||
                slabParams.ResolveEffectiveDepthY().Meters <= 0.0)
            {
                continue;
            }

            SlabElementDesignSummary? governing = null;
            double governingScore = double.NegativeInfinity;

            foreach (LoadCandidate cand in candidates)
            {
                if (!cand.Result.ShellResults.TryGetValue(shell.Id, out ShellElementResult? shellRes))
                {
                    continue;
                }

                Aci318SlabFlexureResult slabRes = Aci318TwoWaySlab.EvaluateShellElementFlexure(
                    material,
                    slabParams,
                    shellRes);

                double maxAs = Math.Max(
                    Math.Max(slabRes.BottomX.GoverningSteelAreaPerFootIn2, slabRes.BottomY.GoverningSteelAreaPerFootIn2),
                    Math.Max(slabRes.TopX.GoverningSteelAreaPerFootIn2, slabRes.TopY.GoverningSteelAreaPerFootIn2));
                double score = (!slabRes.IsPassing ? 1_000_000.0 : 0.0) + (double.IsFinite(maxAs) ? maxAs : 999_999.0);

                if (governing is null || score > governingScore)
                {
                    governingScore = score;
                    governing = new SlabElementDesignSummary(
                        ShellId: shell.Id,
                        Thickness: shell.Thickness,
                        MaterialName: material.Name,
                        GoverningComboId: cand.Id,
                        GoverningComboName: cand.Name,
                        Result: slabRes,
                        IsPassing: slabRes.IsPassing);
                }
            }

            if (governing is not null)
            {
                results.Add(governing);
            }
        }

        return results;
    }

    private static List<PunchingShearDesignSummary> EvaluatePunchingShearJoints(
        StructuralModel model,
        IReadOnlyList<LoadCandidate> allCandidates,
        DesignCheckSettings cfg)
    {
        if (model.Shells.Count == 0 || allCandidates.Count == 0)
        {
            return [];
        }

        List<LoadCandidate> candidates = FilterForMethod(allCandidates, LoadCombinationType.Lrfd, cfg);
        var shellsByNode = BuildConcreteShellConnectivity(model);
        if (shellsByNode.Count == 0)
        {
            return [];
        }

        var columnsByNode = BuildConcreteColumnConnectivity(model);
        var supportsByNode = model.Supports.Values
            .Where(s => s.RestrainDy)
            .GroupBy(s => s.NodeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var results = new List<PunchingShearDesignSummary>();
        foreach (string nodeId in shellsByNode.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            int shellCount = shellsByNode[nodeId].Count;
            bool hasColumn = columnsByNode.ContainsKey(nodeId);
            bool hasInteriorPointSupport = supportsByNode.ContainsKey(nodeId) && shellCount >= 3;

            if (!hasColumn && !hasInteriorPointSupport)
            {
                continue;
            }

            PunchingShearDesignSummary? summary = EvaluatePunchingAtSingleNode(
                model,
                nodeId,
                candidates,
                cfg,
                locationOverride: null,
                columnC1Override: null,
                columnC2Override: null,
                applySizeEffectOverride: null);

            if (summary is not null)
            {
                results.Add(summary);
            }
        }

        return results;
    }

    private static PunchingShearDesignSummary? EvaluatePunchingAtSingleNode(
        StructuralModel model,
        string nodeId,
        IReadOnlyList<LoadCandidate> candidates,
        DesignCheckSettings cfg,
        Aci318ColumnLocation? locationOverride,
        Length? columnC1Override,
        Length? columnC2Override,
        bool? applySizeEffectOverride)
    {
        var shellsByNode = BuildConcreteShellConnectivity(model);
        if (!shellsByNode.TryGetValue(nodeId, out List<ShellElement>? nodeShells) || nodeShells.Count == 0)
        {
            return null;
        }

        ShellElement refShell = nodeShells[0];
        if (!model.Materials.TryGetValue(refShell.MaterialId, out Material? material) ||
            material.Category != MaterialCategory.Concrete ||
            !material.CompressiveStrength.HasValue ||
            material.CompressiveStrength.Value.Pascals <= 0.0)
        {
            return null;
        }

        var columnsByNode = BuildConcreteColumnConnectivity(model);
        columnsByNode.TryGetValue(nodeId, out List<FrameMember>? nodeColumns);

        Aci318RebarSize barX = ResolveRebarSize(cfg.SlabBarNumberX, Aci318RebarCatalog.No5);
        Aci318RebarSize barY = ResolveRebarSize(cfg.SlabBarNumberY, Aci318RebarCatalog.No5);
        double avgThicknessM = nodeShells.Average(s => s.Thickness.Meters);
        double effDepthM = Math.Max(
            avgThicknessM * 0.5,
            avgThicknessM - cfg.SlabClearCoverMeters - (0.5 * (barX.Diameter.Meters + barY.Diameter.Meters)));

        Length c1 = columnC1Override ?? Length.FromMeters(cfg.PunchingColumnC1Meters);
        Length c2 = columnC2Override ?? Length.FromMeters(cfg.PunchingColumnC2Meters);
        string sourceLabel = "Point Support";

        if (nodeColumns is { Count: > 0 } &&
            model.CrossSections.TryGetValue(nodeColumns[0].CrossSectionId, out CrossSection? colSec))
        {
            (Length colW, Length colD) = ResolveRectangularDimensions(colSec);
            c1 = columnC1Override ?? colD;
            c2 = columnC2Override ?? colW;
            sourceLabel = $"Column {nodeColumns[0].Id}";
        }

        Aci318ColumnLocation location = locationOverride ?? nodeShells.Count switch
        {
            >= 4 => Aci318ColumnLocation.Interior,
            >= 2 => Aci318ColumnLocation.Edge,
            _ => Aci318ColumnLocation.Corner,
        };

        var punchingParams = new Aci318PunchingShearParameters
        {
            ColumnLocation = location,
            ColumnDimensionC1 = c1,
            ColumnDimensionC2 = c2,
            EffectiveDepth = Length.FromMeters(effDepthM),
            ApplySizeEffectFactor = applySizeEffectOverride ?? cfg.PunchingApplySizeEffectFactor,
        };

        PunchingShearDesignSummary? governing = null;
        double bestDcr = double.NegativeInfinity;

        foreach (LoadCandidate cand in candidates)
        {
            (Force vu, Moment mu1, Moment mu2) = ExtractPunchingDemandsAtNode(
                model,
                nodeId,
                nodeColumns,
                cand.Result);

            var demands = new Aci318PunchingShearDemands
            {
                FactoredShear = vu,
                UnbalancedMoment1 = mu1,
                UnbalancedMoment2 = mu2,
                LoadCombinationId = cand.Id,
            };

            Aci318PunchingShearResult res = Aci318TwoWaySlab.EvaluatePunchingShear(material, punchingParams, demands);
            double dcrScore = double.IsNaN(res.GoverningDcr) ? double.PositiveInfinity : res.GoverningDcr;

            if (governing is null || dcrScore > bestDcr)
            {
                bestDcr = dcrScore;
                string desc = $"{sourceLabel} @ {nodeId} ({c1.ToInches():F0}×{c2.ToInches():F0} in — {location})";
                governing = new PunchingShearDesignSummary(
                    JointNodeId: nodeId,
                    Description: desc,
                    GoverningComboId: cand.Id,
                    GoverningComboName: cand.Name,
                    Parameters: punchingParams,
                    Demands: demands,
                    Result: res,
                    IsPassing: res.IsPassing);
            }
        }

        return governing;
    }

    private static (Force Vu, Moment Mu1, Moment Mu2) ExtractPunchingDemandsAtNode(
        StructuralModel model,
        string nodeId,
        List<FrameMember>? nodeColumns,
        LoadCaseResult lcResult)
    {
        double vuN = 0.0;
        double mu1Nm = 0.0;
        double mu2Nm = 0.0;

        if (lcResult.Reactions.TryGetValue(nodeId, out SupportReaction? rxn))
        {
            vuN = Math.Abs(rxn.Fy.Newtons);
            mu1Nm = Math.Abs(rxn.Mz.NewtonMeters);
            mu2Nm = Math.Abs(rxn.Mx.NewtonMeters);
        }

        if (nodeColumns is { Count: > 0 })
        {
            double netColVerticalN = 0.0;
            double netColMxNm = 0.0;
            double netColMzNm = 0.0;

            foreach (FrameMember col in nodeColumns)
            {
                if (!lcResult.MemberResults.TryGetValue(col.Id, out MemberResult? mr))
                {
                    continue;
                }

                bool isStart = string.Equals(col.StartNodeId, nodeId, StringComparison.Ordinal);
                double pEndN = isStart
                    ? mr.Stations[0].AxialForce.Newtons
                    : mr.Stations[^1].AxialForce.Newtons;
                double mzEndNm = isStart
                    ? mr.EndForces.MzI.NewtonMeters
                    : mr.EndForces.MzJ.NewtonMeters;
                double myEndNm = isStart
                    ? mr.EndForces.MyI.NewtonMeters
                    : mr.EndForces.MyJ.NewtonMeters;

                bool nodeIsBottomOfCol = isStart &&
                    model.Nodes.TryGetValue(col.StartNodeId, out StructuralNode? nI) &&
                    model.Nodes.TryGetValue(col.EndNodeId, out StructuralNode? nJ) &&
                    nJ.Y.Meters >= nI.Y.Meters;

                double sign = nodeIsBottomOfCol ? 1.0 : -1.0;
                netColVerticalN += sign * (-pEndN);
                netColMzNm += mzEndNm;
                netColMxNm += myEndNm;
            }

            if (Math.Abs(netColVerticalN) > vuN)
            {
                vuN = Math.Abs(netColVerticalN);
                mu1Nm = Math.Abs(netColMzNm);
                mu2Nm = Math.Abs(netColMxNm);
            }
        }

        return (
            Force.FromNewtons(vuN),
            Moment.FromNewtonMeters(mu1Nm),
            Moment.FromNewtonMeters(mu2Nm));
    }

    private static Dictionary<string, List<ShellElement>> BuildConcreteShellConnectivity(StructuralModel model)
    {
        var map = new Dictionary<string, List<ShellElement>>(StringComparer.Ordinal);
        foreach (ShellElement shell in model.Shells.Values)
        {
            if (!model.Materials.TryGetValue(shell.MaterialId, out Material? mat) ||
                mat.Category != MaterialCategory.Concrete)
            {
                continue;
            }

            foreach (string nid in shell.NodeIds)
            {
                if (!map.TryGetValue(nid, out List<ShellElement>? list))
                {
                    list = [];
                    map[nid] = list;
                }

                list.Add(shell);
            }
        }

        return map;
    }

    private static Dictionary<string, List<FrameMember>> BuildConcreteColumnConnectivity(StructuralModel model)
    {
        var map = new Dictionary<string, List<FrameMember>>(StringComparer.Ordinal);
        foreach (FrameMember member in model.Members.Values)
        {
            if (!model.Materials.TryGetValue(member.MaterialId, out Material? mat) ||
                mat.Category != MaterialCategory.Concrete)
            {
                continue;
            }

            if (!IsMemberVertical(model, member))
            {
                continue;
            }

            foreach (string nid in new[] { member.StartNodeId, member.EndNodeId })
            {
                if (!map.TryGetValue(nid, out List<FrameMember>? list))
                {
                    list = [];
                    map[nid] = list;
                }

                list.Add(member);
            }
        }

        return map;
    }

    private static bool IsMemberVertical(StructuralModel model, FrameMember member)
    {
        if (!model.Nodes.TryGetValue(member.StartNodeId, out StructuralNode? nI) ||
            !model.Nodes.TryGetValue(member.EndNodeId, out StructuralNode? nJ))
        {
            return false;
        }

        double dx = Math.Abs(nJ.X.Meters - nI.X.Meters);
        double dy = Math.Abs(nJ.Y.Meters - nI.Y.Meters);
        double dz = Math.Abs(nJ.Z.Meters - nI.Z.Meters);
        double len = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        return len > 1e-6 && (dy / len) > 0.707;
    }

    private static Aci318SlendernessAxisInput BuildSlendernessAxisInput(
        Length memberLength,
        double effectiveLengthFactor,
        MemberResult mr,
        bool isMajorZAxis,
        double betaDns)
    {
        double mI = 0.0;
        double mJ = 0.0;
        double mMax = isMajorZAxis ? mr.MaxAbsMomentZ.NewtonMeters : mr.MaxAbsMomentY.NewtonMeters;

        if (mr.Stations.Count >= 2)
        {
            mI = isMajorZAxis ? mr.Stations[0].MomentZ.NewtonMeters : mr.Stations[0].MomentY.NewtonMeters;
            mJ = isMajorZAxis ? mr.Stations[^1].MomentZ.NewtonMeters : mr.Stations[^1].MomentY.NewtonMeters;
        }

        double absI = Math.Abs(mI);
        double absJ = Math.Abs(mJ);
        double m1 = Math.Min(absI, absJ);
        double m2 = Math.Max(Math.Max(absI, absJ), mMax);
        bool hasMidspanPeak = mMax > Math.Max(absI, absJ) + 1e-3;
        Aci318CurvatureMode curvature = (mI * mJ) < -1e-6
            ? Aci318CurvatureMode.DoubleCurvature
            : Aci318CurvatureMode.SingleCurvature;

        return new Aci318SlendernessAxisInput
        {
            UnsupportedLength = memberLength,
            EffectiveLengthFactor = effectiveLengthFactor,
            SmallerEndMomentM1 = Moment.FromNewtonMeters(m1),
            LargerEndMomentM2 = Moment.FromNewtonMeters(m2),
            Curvature = curvature,
            HasTransverseLoadsBetweenSupports = hasMidspanPeak,
            SustainedLoadRatioBetaDns = betaDns,
        };
    }

    private static Aci318DeflectionResult? EvaluateBeamCrackedDeflection(
        StructuralModel model,
        FrameMember member,
        Material material,
        Length memberLength,
        Length webWidth,
        Length? flangeWidth,
        Length? flangeThickness,
        Length overallDepth,
        Aci318BeamParameters beamParams,
        LinearStaticAnalysisResult analysisResult,
        ConcreteMemberRebarOverride? ovr)
    {
        if (memberLength.Meters <= 1e-6 || beamParams.TensionSteelArea.SquareMeters <= 0.0)
        {
            return null;
        }

        double mDeadNm = 0.0;
        double mLiveNm = 0.0;

        foreach ((string lcId, LoadCaseResult lcRes) in analysisResult.LoadCaseResults)
        {
            if (!lcRes.IsSuccess || !lcRes.MemberResults.TryGetValue(member.Id, out MemberResult? mr))
            {
                continue;
            }

            if (!model.LoadCases.TryGetValue(lcId, out LoadCase? lc))
            {
                continue;
            }

            if (lc.Category == LoadCaseCategory.Dead)
            {
                mDeadNm += mr.MaxAbsMomentZ.NewtonMeters;
            }
            else if (lc.Category is LoadCaseCategory.Live or LoadCaseCategory.RoofLive)
            {
                mLiveNm += mr.MaxAbsMomentZ.NewtonMeters;
            }
        }

        if (mDeadNm + mLiveNm <= 1e-6)
        {
            return null;
        }

        Aci318DeflectionSupportCondition supportCondition = ovr?.DeflectionSupportCondition
            ?? InferDeflectionSupportCondition(member);
        double liveRatio = ovr?.LiveDeflectionLimitRatio is > 0.0 ? ovr.LiveDeflectionLimitRatio.Value : 360.0;
        double totalRatio = ovr?.TotalDeflectionLimitRatio is > 0.0 ? ovr.TotalDeflectionLimitRatio.Value : 240.0;

        var deflInput = new Aci318DeflectionInput
        {
            SpanLength = memberLength,
            WebWidth = webWidth,
            EffectiveFlangeWidth = flangeWidth,
            FlangeThickness = flangeThickness,
            OverallDepth = overallDepth,
            EffectiveDepth = beamParams.EffectiveDepth,
            TensionSteelArea = beamParams.TensionSteelArea,
            CompressionSteelArea = beamParams.CompressionSteelArea,
            CompressionSteelDepth = beamParams.CompressionSteelDepth,
            SteelElasticModulus = beamParams.SteelElasticModulus,
            ServiceDeadMoment = Moment.FromNewtonMeters(mDeadNm),
            ServiceLiveMoment = Moment.FromNewtonMeters(mLiveNm),
            SupportCondition = supportCondition,
            LiveLoadDeflectionLimitRatio = liveRatio,
            TotalDeflectionLimitRatio = totalRatio,
        };

        return Aci318TorsionAndDeflection.EvaluateCrackedDeflection(material, deflInput);
    }

    private static Aci318DeflectionSupportCondition InferDeflectionSupportCondition(FrameMember member)
    {
        bool startPinned = member.StartReleases.ReleaseMz;
        bool endPinned = member.EndReleases.ReleaseMz;
        return (!startPinned && !endPinned)
            ? Aci318DeflectionSupportCondition.FixedFixedUniform
            : Aci318DeflectionSupportCondition.SimplySupportedUniform;
    }

    private static (int BarsAlongX, int BarsAlongY, Aci318RebarSize BarSize) ResolveColumnRebarSelection(
        Length width,
        Length depth,
        DesignCheckSettings cfg,
        ConcreteMemberRebarOverride? ovr)
    {
        if (ovr?.ColumnBarNumber is not null || ovr?.ColumnBarsAlongX is not null || ovr?.ColumnBarsAlongY is not null)
        {
            int bx = Math.Clamp(ovr?.ColumnBarsAlongX ?? 3, 2, 10);
            int by = Math.Clamp(ovr?.ColumnBarsAlongY ?? 3, 2, 10);
            Aci318RebarSize bar = ResolveRebarSize(ovr?.ColumnBarNumber ?? cfg.DefaultColumnBarNumber, Aci318RebarCatalog.No8);
            return (bx, by, bar);
        }

        double targetAstIn2 = Math.Clamp(cfg.ConcreteColumnSteelRatio, 0.005, 0.08) * width.ToInches() * depth.ToInches();
        int barsX = width.ToInches() >= 12.0 ? 3 : 2;
        int barsY = depth.ToInches() >= 12.0 ? 3 : 2;
        int totalBars = (2 * barsX) + (2 * (barsY - 2));

        Aci318RebarSize selected = Aci318RebarCatalog.No11;
        foreach (Aci318RebarSize candidate in Aci318RebarCatalog.All)
        {
            if (candidate.BarNumber < 5)
            {
                continue;
            }

            if (candidate.Area.ToSquareInches() * totalBars >= targetAstIn2 - 1e-6)
            {
                selected = candidate;
                break;
            }
        }

        return (barsX, barsY, selected);
    }

    private static Aci318RebarLayout BuildManualBeamLayout(
        Length webWidth,
        Length overallDepth,
        Length clearCover,
        Aci318RebarSize stirrupBar,
        Length maxAggregateSize,
        Stress fy,
        Aci318RebarSize bar,
        int barCount,
        bool isCompressionFace)
    {
        double bwIn = webWidth.ToInches();
        double hIn = overallDepth.ToInches();
        double ccIn = clearCover.ToInches();
        double dStirrupIn = stirrupBar.Diameter.ToInches();
        double dbIn = bar.Diameter.ToInches();
        double clearMinIn = Aci318BeamDesignSizer.ComputeMinimumClearBarSpacing(bar.Diameter, maxAggregateSize).ToInches();

        double coreWidthIn = Math.Max(0.5, bwIn - (2.0 * (ccIn + dStirrupIn)));
        int maxPerLayer = Math.Max(1, (int)Math.Floor((coreWidthIn + clearMinIn) / (dbIn + clearMinIn)));

        int layers = barCount > maxPerLayer ? 2 : 1;
        int[] barsPerLayer;
        if (layers == 1)
        {
            barsPerLayer = [barCount];
        }
        else
        {
            int bottomCount = (int)Math.Ceiling(barCount / 2.0);
            int secondCount = barCount - bottomCount;
            barsPerLayer = [bottomCount, secondCount];
        }

        double layer1DistFromFaceIn = ccIn + dStirrupIn + (0.5 * dbIn);
        double layer2DistFromFaceIn = layer1DistFromFaceIn + dbIn + 1.0;

        double weightedDistIn = layers == 1
            ? layer1DistFromFaceIn
            : ((barsPerLayer[0] * layer1DistFromFaceIn) + (barsPerLayer[1] * layer2DistFromFaceIn)) / barCount;

        double effDepthIn = isCompressionFace
            ? Math.Min(weightedDistIn, hIn * 0.45)
            : Math.Max(hIn * 0.4, hIn - weightedDistIn);
        double extremeDepthIn = isCompressionFace
            ? layer1DistFromFaceIn
            : Math.Max(hIn * 0.4, hIn - layer1DistFromFaceIn);

        int maxLayerCount = barsPerLayer.Max();
        double actualClearIn = maxLayerCount > 1
            ? (coreWidthIn - (maxLayerCount * dbIn)) / (maxLayerCount - 1)
            : coreWidthIn - dbIn;
        double actualCcIn = maxLayerCount > 1
            ? (coreWidthIn - dbIn) / (maxLayerCount - 1)
            : coreWidthIn;

        Length sMaxCrack = Aci318BeamDesignSizer.ComputeMaxCrackControlSpacing(
            fy * (2.0 / 3.0),
            Length.FromInches(ccIn + dStirrupIn));

        return new Aci318RebarLayout(
            BarSize: bar,
            BarCount: barCount,
            LayerCount: layers,
            BarsPerLayer: barsPerLayer,
            TotalArea: bar.TotalArea(barCount),
            EffectiveDepth: Length.FromInches(effDepthIn),
            ExtremeLayerDepth: Length.FromInches(extremeDepthIn),
            ActualClearSpacing: Length.FromInches(actualClearIn),
            MinClearSpacingRequired: Length.FromInches(clearMinIn),
            ActualCenterToCenterSpacing: Length.FromInches(actualCcIn),
            MaxCrackControlSpacingAllowed: sMaxCrack,
            MeetsClearSpacing: actualClearIn >= clearMinIn - 1e-6,
            MeetsCrackControlSpacing: actualCcIn <= sMaxCrack.ToInches() + 1e-6,
            TotalWeightPerFootLb: bar.TotalWeightPerFootLb(barCount));
    }

    private static Aci318RebarSize ResolveRebarSize(int? barNumber, Aci318RebarSize fallback)
    {
        if (barNumber.HasValue && Aci318RebarCatalog.TryGetByNumber(barNumber.Value, out Aci318RebarSize? size) && size is not null)
        {
            return size;
        }

        return fallback;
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
        List<MemberComboCheckResult> checks,
        bool hasConcreteOverride = false)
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
            GoverningConcreteBeamDetail = gov.ConcreteBeamDetail,
            GoverningConcreteColumnDetail = gov.ConcreteColumnDetail,
            HasConcreteOverride = hasConcreteOverride,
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
        DesignCheckSettings cfg,
        ConcreteMemberRebarOverride? ovr)
    {
        ConcreteMemberRole effectiveRole = ovr?.RoleOverride ?? cfg.ConcreteRole;

        if (effectiveRole == ConcreteMemberRole.Column)
        {
            return true;
        }

        if (effectiveRole == ConcreteMemberRole.Beam)
        {
            return false;
        }

        if (IsMemberVertical(model, member))
        {
            return true;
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

    private static (Length WebWidth, Length Depth, Length? FlangeWidth, Length? FlangeThickness) ResolveConcreteBeamDimensions(CrossSection section)
    {
        if (section.ShapeType == CrossSectionShapeType.Tee &&
            section.Dimensions is { Width: not null, Depth: not null, FlangeThickness: not null, WebThickness: not null } tDims)
        {
            return (tDims.WebThickness.Value, tDims.Depth.Value, tDims.Width.Value, tDims.FlangeThickness.Value);
        }

        (Length width, Length depth) = ResolveRectangularDimensions(section);
        return (width, depth, null, null);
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
        ConcreteClearCoverMeters = double.IsFinite(s.ConcreteClearCoverMeters) && s.ConcreteClearCoverMeters > 0.0 ? s.ConcreteClearCoverMeters : 0.0381,
        DefaultBeamStirrupBarNumber = Aci318RebarCatalog.TryGetByNumber(s.DefaultBeamStirrupBarNumber, out _) ? s.DefaultBeamStirrupBarNumber : 3,
        DefaultColumnBarNumber = Aci318RebarCatalog.TryGetByNumber(s.DefaultColumnBarNumber, out _) ? s.DefaultColumnBarNumber : 8,
        StirrupAreaSquareMeters = double.IsFinite(s.StirrupAreaSquareMeters) && s.StirrupAreaSquareMeters >= 0.0 ? s.StirrupAreaSquareMeters : 0.0001419352,
        StirrupSpacingMeters = double.IsFinite(s.StirrupSpacingMeters) && s.StirrupSpacingMeters >= 0.0 ? s.StirrupSpacingMeters : 0.2032,
        RebarYieldStrengthPa = double.IsFinite(s.RebarYieldStrengthPa) && s.RebarYieldStrengthPa > 0.0 ? s.RebarYieldStrengthPa : 413_685_437.59,
        ColumnSustainedBetaDns = double.IsFinite(s.ColumnSustainedBetaDns) ? Math.Clamp(s.ColumnSustainedBetaDns, 0.0, 1.0) : 0.60,
        SlabClearCoverMeters = double.IsFinite(s.SlabClearCoverMeters) && s.SlabClearCoverMeters > 0.0 ? s.SlabClearCoverMeters : 0.01905,
        SlabBarNumberX = Aci318RebarCatalog.TryGetByNumber(s.SlabBarNumberX, out _) ? s.SlabBarNumberX : 5,
        SlabBarNumberY = Aci318RebarCatalog.TryGetByNumber(s.SlabBarNumberY, out _) ? s.SlabBarNumberY : 5,
        PunchingColumnC1Meters = double.IsFinite(s.PunchingColumnC1Meters) && s.PunchingColumnC1Meters > 0.0 ? s.PunchingColumnC1Meters : 0.4064,
        PunchingColumnC2Meters = double.IsFinite(s.PunchingColumnC2Meters) && s.PunchingColumnC2Meters > 0.0 ? s.PunchingColumnC2Meters : 0.4064,
        ConcreteMemberOverrides = s.ConcreteMemberOverrides ?? ImmutableDictionary<string, ConcreteMemberRebarOverride>.Empty,
        WoodLoadDurationCd = double.IsFinite(s.WoodLoadDurationCd) && s.WoodLoadDurationCd > 0.0 ? s.WoodLoadDurationCd : 1.0,
        WoodRepetitiveFactorCr = double.IsFinite(s.WoodRepetitiveFactorCr) && s.WoodRepetitiveFactorCr > 0.0 ? s.WoodRepetitiveFactorCr : 1.0,
        WoodReferenceFbPa = double.IsFinite(s.WoodReferenceFbPa) && s.WoodReferenceFbPa > 0.0 ? s.WoodReferenceFbPa : 6_205_281.56,
        WoodReferenceFtPa = double.IsFinite(s.WoodReferenceFtPa) && s.WoodReferenceFtPa > 0.0 ? s.WoodReferenceFtPa : 3_964_485.44,
        WoodReferenceFvPa = double.IsFinite(s.WoodReferenceFvPa) && s.WoodReferenceFvPa > 0.0 ? s.WoodReferenceFvPa : 1_241_056.31,
        WoodReferenceFcPa = double.IsFinite(s.WoodReferenceFcPa) && s.WoodReferenceFcPa > 0.0 ? s.WoodReferenceFcPa : 9_307_922.34,
        WoodReferenceEMinPa = double.IsFinite(s.WoodReferenceEMinPa) && s.WoodReferenceEMinPa > 0.0 ? s.WoodReferenceEMinPa : 3_998_959_230.0,
    };
}
