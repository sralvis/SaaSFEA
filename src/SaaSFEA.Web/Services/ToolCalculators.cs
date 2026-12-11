using System.Globalization;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Catalogs;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Support boundary configuration for the standalone <c>/tools/beam</c> 2D Beam Calculator.
/// </summary>
public enum BeamSupportCondition
{
    /// <summary>Single span with pinned left support and roller right support.</summary>
    SimplySupported = 0,

    /// <summary>Cantilever fixed at left end and free at right end.</summary>
    CantileverLeftFixed = 1,

    /// <summary>Single span fixed against translation and rotation at both ends.</summary>
    FixedFixed = 2,

    /// <summary>Single span fixed at left end and roller at right end.</summary>
    FixedRoller = 3,

    /// <summary>Continuous equal-span beam (2 or 3 spans).</summary>
    ContinuousMultiSpan = 4,
}

/// <summary>
/// Input parameters (in canonical SI units) for the standalone 2D Beam Calculator widget.
/// </summary>
public sealed record BeamCalculatorInput
{
    /// <summary>Gets the support boundary configuration.</summary>
    public BeamSupportCondition SupportCondition { get; init; } = BeamSupportCondition.SimplySupported;

    /// <summary>Gets the number of spans (only used for <see cref="BeamSupportCondition.ContinuousMultiSpan"/>).</summary>
    public int SpanCount { get; init; } = 2;

    /// <summary>Gets the length of each span.</summary>
    public Length SpanLength { get; init; } = Length.FromFeet(24.0);

    /// <summary>Gets the uniform downward distributed load intensity (magnitude &gt;= 0).</summary>
    public DistributedLoad UniformLoad { get; init; } = DistributedLoad.FromKipsPerFoot(2.0);

    /// <summary>Gets the concentrated downward point load magnitude on Span 1 (&gt;= 0).</summary>
    public Force PointLoad { get; init; } = Force.FromKips(10.0);

    /// <summary>Gets the normalized position <c>a / L</c> in <c>[0.05, 0.95]</c> of <see cref="PointLoad"/> on Span 1.</summary>
    public double PointLoadRelativePosition { get; init; } = 0.5;

    /// <summary>Gets whether member self-weight is included using material density and section area.</summary>
    public bool IncludeSelfWeight { get; init; } = true;

    /// <summary>Gets the selected cross-section designation from <see cref="ShapeCatalogService"/>.</summary>
    public string SectionName { get; init; } = "W18X50";

    /// <summary>Gets the structural steel grade (<c>ASTM A992</c> or <c>ASTM A36</c>).</summary>
    public string SteelGrade { get; init; } = "ASTM A992";

    /// <summary>Gets the AISC 360-22 design methodology (LRFD or ASD).</summary>
    public Aisc360DesignMethod DesignMethod { get; init; } = Aisc360DesignMethod.Lrfd;

    /// <summary>Gets whether the compression flange is continuously braced laterally (<c>L_b = 0</c>).</summary>
    public bool ContinuouslyBracedFlange { get; init; } = true;
}

/// <summary>
/// Sampled diagram point along the full beam length for SVG shear, moment, and deflection plotting.
/// </summary>
public sealed record BeamDiagramStation(
    double GlobalXFeetOrMeters,
    double ShearN,
    double MomentNm,
    double DeflectionM);

/// <summary>
/// Complete solved output from the standalone 2D Beam Calculator powered by <see cref="LinearStaticSolver"/>
/// and <see cref="Aisc360MemberChecker"/>.
/// </summary>
public sealed record BeamCalculatorOutput
{
    /// <summary>Gets the canonical <see cref="StructuralModel"/> built for this beam.</summary>
    public required StructuralModel Model { get; init; }

    /// <summary>Gets the solved <see cref="LoadCaseResult"/>.</summary>
    public required LoadCaseResult Result { get; init; }

    /// <summary>Gets the evaluated <see cref="Aisc360DesignResult"/> for the governing span.</summary>
    public required Aisc360DesignResult GoverningDesign { get; init; }

    /// <summary>Gets the total beam length across all spans.</summary>
    public required Length TotalLength { get; init; }

    /// <summary>Gets the maximum absolute shear force across all spans.</summary>
    public required Force MaxAbsShear { get; init; }

    /// <summary>Gets the maximum absolute bending moment across all spans.</summary>
    public required Moment MaxAbsMoment { get; init; }

    /// <summary>Gets the maximum absolute vertical deflection across all spans.</summary>
    public required Length MaxAbsDeflection { get; init; }

    /// <summary>Gets the span-to-deflection ratio (<c>L / delta_max</c>), or <c>double.PositiveInfinity</c> if zero deflection.</summary>
    public double DeflectionRatioLOverDelta { get; init; }

    /// <summary>Gets ordered support reaction rows.</summary>
    public required IReadOnlyList<SupportReaction> Reactions { get; init; }

    /// <summary>Gets sampled diagram stations ordered from <c>x = 0</c> to <c>x = TotalLength</c>.</summary>
    public required IReadOnlyList<BeamDiagramStation> Stations { get; init; }
}

/// <summary>
/// Standalone 2D Beam Calculator service backed by <see cref="LinearStaticSolver"/> and <see cref="Aisc360MemberChecker"/>.
/// </summary>
public static class BeamCalculatorService
{
    /// <summary>Builds the canonical <see cref="StructuralModel"/> corresponding to <paramref name="input"/>.</summary>
    public static StructuralModel BuildStructuralModel(BeamCalculatorInput input, UnitPreset displayUnits = UnitPreset.KipFt)
    {
        ArgumentNullException.ThrowIfNull(input);
        GeometryGuard.EnsurePositive(input.SpanLength, nameof(input.SpanLength));

        int spans = input.SupportCondition == BeamSupportCondition.ContinuousMultiSpan
            ? Math.Clamp(input.SpanCount, 2, 4)
            : 1;

        Material steel = string.Equals(input.SteelGrade, "ASTM A36", StringComparison.OrdinalIgnoreCase)
            ? MaterialPresets.SteelA36("MAT-STEEL")
            : MaterialPresets.SteelA992("MAT-STEEL");

        CrossSection section = ShapeCatalogService.Default.TryCreateCrossSection(input.SectionName, out CrossSection? resolved, "SEC-BEAM") && resolved is not null
            ? resolved
            : CrossSection.CreateIShape("SEC-BEAM", "W18X50",
                Length.FromInches(18.0), Length.FromInches(7.5), Length.FromInches(0.57), Length.FromInches(0.355));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(section)
            .WithLoadCase(new LoadCase("LC1", "Applied Beam Load", LoadCaseCategory.Dead,
                selfWeightFactor: input.IncludeSelfWeight ? 1.0 : 0.0));

        for (int i = 0; i <= spans; i++)
        {
            string nid = $"N{i + 1}";
            model = model.WithNode(new StructuralNode(nid, input.SpanLength * i, Length.Zero, Length.Zero));
        }

        model = input.SupportCondition switch
        {
            BeamSupportCondition.SimplySupported => model
                .WithSupport(NodalSupport.Pinned("SUP-1", "N1"))
                .WithSupport(NodalSupport.RollerY("SUP-2", "N2")),
            BeamSupportCondition.CantileverLeftFixed => model
                .WithSupport(NodalSupport.Fixed("SUP-1", "N1")),
            BeamSupportCondition.FixedFixed => model
                .WithSupport(NodalSupport.Fixed("SUP-1", "N1"))
                .WithSupport(NodalSupport.Fixed("SUP-2", "N2")),
            BeamSupportCondition.FixedRoller => model
                .WithSupport(NodalSupport.Fixed("SUP-1", "N1"))
                .WithSupport(NodalSupport.RollerY("SUP-2", "N2")),
            _ => AddContinuousSupports(model, spans),
        };

        double wNPerM = Math.Max(0.0, Math.Abs(input.UniformLoad.NewtonsPerMeter));
        double pN = Math.Max(0.0, Math.Abs(input.PointLoad.Newtons));
        double relA = Math.Clamp(input.PointLoadRelativePosition, 0.05, 0.95);

        for (int i = 0; i < spans; i++)
        {
            string mid = $"B{i + 1}";
            model = model.WithMember(new FrameMember(mid, $"N{i + 1}", $"N{i + 2}", steel.Id, section.Id)
            {
                Label = $"Span {i + 1}",
            });

            if (wNPerM > 0.0)
            {
                model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                    $"UDL-{mid}", "LC1", mid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wNPerM)));
            }
        }

        if (pN > 0.0)
        {
            model = model.WithMemberPointLoad(new MemberPointLoad(
                "PT-1", "LC1", "B1", LoadDirection.GlobalY, Force.FromNewtons(-pN), relA));
        }

        return model with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"2D Beam ({section.Name}, {spans} Span{(spans > 1 ? "s" : "")})",
                Description = "Created in SaaSFEA /tools/beam standalone 2D Beam Calculator.",
                DisplayUnitPreset = displayUnits,
            },
        };
    }

    /// <summary>Solves the 2D beam and computes AISC 360-22 governing unity checks.</summary>
    public static BeamCalculatorOutput Solve(BeamCalculatorInput input, UnitPreset displayUnits = UnitPreset.KipFt)
    {
        StructuralModel model = BuildStructuralModel(input, displayUnits);
        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            MemberStations = 33,
        });

        LoadCaseResult res = analysis.LoadCaseResults["LC1"];
        int spans = input.SupportCondition == BeamSupportCondition.ContinuousMultiSpan
            ? Math.Clamp(input.SpanCount, 2, 4)
            : 1;

        var stations = new List<BeamDiagramStation>(spans * 33);
        double maxV = 0.0;
        double maxM = 0.0;
        double maxDelta = 0.0;

        Aisc360DesignResult? govDesign = null;
        var aiscParams = new Aisc360MemberParameters
        {
            DesignMethod = input.DesignMethod,
            Lb = input.ContinuouslyBracedFlange ? Length.Zero : null,
        };

        for (int i = 0; i < spans; i++)
        {
            string mid = $"B{i + 1}";
            FrameMember member = model.Members[mid];
            MemberResult mr = res.MemberResults[mid];
            double xOffsetM = input.SpanLength.Meters * i;

            for (int s = 0; s < mr.Stations.Count; s++)
            {
                if (i > 0 && s == 0)
                {
                    continue;
                }

                MemberStationResult st = mr.Stations[s];
                maxV = Math.Max(maxV, Math.Abs(st.ShearY.Newtons));
                maxM = Math.Max(maxM, Math.Abs(st.MomentZ.NewtonMeters));
                maxDelta = Math.Max(maxDelta, Math.Abs(st.LocalV.Meters));

                stations.Add(new BeamDiagramStation(
                    GlobalXFeetOrMeters: xOffsetM + st.Position.Meters,
                    ShearN: st.ShearY.Newtons,
                    MomentNm: st.MomentZ.NewtonMeters,
                    DeflectionM: st.LocalV.Meters));
            }

            Aisc360DesignResult design = Aisc360MemberChecker.EvaluateMember(model, member, mr, aiscParams, "LC1");
            if (govDesign is null || design.GoverningDcr > govDesign.GoverningDcr)
            {
                govDesign = design;
            }
        }

        Length totalLen = input.SpanLength * spans;
        double ratio = maxDelta > 1e-12 ? input.SpanLength.Meters / maxDelta : double.PositiveInfinity;

        return new BeamCalculatorOutput
        {
            Model = model,
            Result = res,
            GoverningDesign = govDesign!,
            TotalLength = totalLen,
            MaxAbsShear = Force.FromNewtons(maxV),
            MaxAbsMoment = Moment.FromNewtonMeters(maxM),
            MaxAbsDeflection = Length.FromMeters(maxDelta),
            DeflectionRatioLOverDelta = ratio,
            Reactions = res.Reactions.Values.OrderBy(r => r.NodeId, StringComparer.Ordinal).ToList(),
            Stations = stations,
        };
    }

    private static StructuralModel AddContinuousSupports(StructuralModel model, int spans)
    {
        for (int i = 0; i <= spans; i++)
        {
            string nid = $"N{i + 1}";
            model = model.WithSupport(i == 0
                ? NodalSupport.Pinned($"SUP-{nid}", nid)
                : NodalSupport.RollerY($"SUP-{nid}", nid));
        }

        return model;
    }
}

/// <summary>
/// Preset topologies available in the standalone <c>/tools/truss</c> 2D Truss Solver.
/// </summary>
public enum TrussPresetKind
{
    /// <summary>Parallel-chord Pratt truss (diagonals in tension under gravity).</summary>
    Pratt = 0,

    /// <summary>Parallel-chord Howe truss (diagonals in compression under gravity).</summary>
    Howe = 1,

    /// <summary>Alternating-diagonal Warren truss.</summary>
    Warren = 2,
}

/// <summary>
/// Editable node row in the standalone 2D Truss Solver (stored in active display length units).
/// </summary>
public sealed class TrussNodeRow
{
    /// <summary>Node ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>X coordinate in active display units.</summary>
    public double X { get; set; }

    /// <summary>Y coordinate in active display units.</summary>
    public double Y { get; set; }

    /// <summary>Support restraint type (<c>None</c>, <c>Pinned</c>, <c>RollerY</c>, <c>RollerX</c>).</summary>
    public string Support { get; set; } = "None";

    /// <summary>Applied X nodal load in active force units.</summary>
    public double LoadFx { get; set; }

    /// <summary>Applied Y nodal load in active force units.</summary>
    public double LoadFy { get; set; }
}

/// <summary>
/// Editable member row in the standalone 2D Truss Solver.
/// </summary>
public sealed class TrussMemberRow
{
    /// <summary>Member ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Start node ID.</summary>
    public string StartNodeId { get; set; } = string.Empty;

    /// <summary>End node ID.</summary>
    public string EndNodeId { get; set; } = string.Empty;

    /// <summary>Catalog section designation.</summary>
    public string SectionName { get; set; } = "HSS4X4X1/4";
}

/// <summary>
/// Result row for a single solved member in the standalone 2D Truss Solver.
/// </summary>
public sealed record TrussMemberOutput(
    string MemberId,
    string StartNodeId,
    string EndNodeId,
    string SectionName,
    Length Length,
    Force AxialForce,
    Stress AxialStress,
    double AiscDcr,
    bool IsPassing)
{
    /// <summary>Gets whether the member is in axial tension (&gt; 1 N), compression (&lt; -1 N), or zero-force.</summary>
    public string ForceState => AxialForce.Newtons > 1.0 ? "Tension"
        : AxialForce.Newtons < -1.0 ? "Compression"
        : "Zero";
}

/// <summary>
/// Complete solved output for the standalone 2D Truss Solver.
/// </summary>
public sealed record TrussSolverOutput
{
    /// <summary>Gets whether the truss solved cleanly (false if unstable mechanism or missing references).</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Gets any validation or stability error message when <see cref="IsSuccess"/> is false.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Gets the canonical <see cref="StructuralModel"/>.</summary>
    public required StructuralModel Model { get; init; }

    /// <summary>Gets the solved <see cref="LoadCaseResult"/> if successful.</summary>
    public LoadCaseResult? Result { get; init; }

    /// <summary>Gets solved member axial forces and AISC 360-22 DCR rows.</summary>
    public IReadOnlyList<TrussMemberOutput> Members { get; init; } = [];

    /// <summary>Gets solved support reactions.</summary>
    public IReadOnlyList<SupportReaction> Reactions { get; init; } = [];

    /// <summary>Gets maximum nodal displacement magnitude.</summary>
    public Length MaxDisplacement { get; init; } = Length.Zero;
}

/// <summary>
/// Standalone 2D Truss Solver service backed by <see cref="LinearStaticSolver"/> and <see cref="Aisc360MemberChecker"/>.
/// </summary>
public static class TrussCalculatorService
{
    /// <summary>
    /// Generates an editable preset 2D truss node and member layout in <paramref name="units"/>.
    /// </summary>
    public static (List<TrussNodeRow> Nodes, List<TrussMemberRow> Members) CreatePreset(
        TrussPresetKind kind,
        int panels,
        double spanDisplay,
        double heightDisplay,
        double panelPointLoadDisplay,
        string chordSection = "HSS6X6X3/8",
        string webSection = "HSS4X4X1/4")
    {
        panels = Math.Clamp(panels, 2, 12);
        if (panels % 2 != 0 && kind != TrussPresetKind.Warren)
        {
            panels++;
        }

        double dx = Math.Max(0.1, spanDisplay) / panels;
        double h = Math.Max(0.1, heightDisplay);
        double pDown = -Math.Abs(panelPointLoadDisplay);

        var nodes = new List<TrussNodeRow>();
        var members = new List<TrussMemberRow>();

        if (kind == TrussPresetKind.Warren)
        {
            // Bottom nodes B1..B(panels+1), Top nodes T1..T(panels) at midpoints
            for (int i = 0; i <= panels; i++)
            {
                nodes.Add(new TrussNodeRow
                {
                    Id = $"B{i + 1}",
                    X = Math.Round(i * dx, 3),
                    Y = 0.0,
                    Support = i == 0 ? "Pinned" : (i == panels ? "RollerY" : "None"),
                });
            }

            for (int i = 0; i < panels; i++)
            {
                nodes.Add(new TrussNodeRow
                {
                    Id = $"T{i + 1}",
                    X = Math.Round((i + 0.5) * dx, 3),
                    Y = Math.Round(h, 3),
                    Support = "None",
                    LoadFy = pDown,
                });
            }

            int m = 1;
            for (int i = 0; i < panels; i++)
            {
                members.Add(new TrussMemberRow { Id = $"M{m++}", StartNodeId = $"B{i + 1}", EndNodeId = $"B{i + 2}", SectionName = chordSection });
            }

            for (int i = 0; i < panels - 1; i++)
            {
                members.Add(new TrussMemberRow { Id = $"M{m++}", StartNodeId = $"T{i + 1}", EndNodeId = $"T{i + 2}", SectionName = chordSection });
            }

            for (int i = 0; i < panels; i++)
            {
                members.Add(new TrussMemberRow { Id = $"M{m++}", StartNodeId = $"B{i + 1}", EndNodeId = $"T{i + 1}", SectionName = webSection });
                members.Add(new TrussMemberRow { Id = $"M{m++}", StartNodeId = $"T{i + 1}", EndNodeId = $"B{i + 2}", SectionName = webSection });
            }

            return (nodes, members);
        }

        // Pratt & Howe parallel-chord trusses
        for (int i = 0; i <= panels; i++)
        {
            double x = Math.Round(i * dx, 3);
            nodes.Add(new TrussNodeRow
            {
                Id = $"B{i + 1}",
                X = x,
                Y = 0.0,
                Support = i == 0 ? "Pinned" : (i == panels ? "RollerY" : "None"),
            });
            nodes.Add(new TrussNodeRow
            {
                Id = $"T{i + 1}",
                X = x,
                Y = Math.Round(h, 3),
                Support = "None",
                LoadFy = (i > 0 && i < panels) ? pDown : 0.0,
            });
        }

        int idx = 1;
        for (int i = 0; i < panels; i++)
        {
            members.Add(new TrussMemberRow { Id = $"M{idx++}", StartNodeId = $"B{i + 1}", EndNodeId = $"B{i + 2}", SectionName = chordSection });
            members.Add(new TrussMemberRow { Id = $"M{idx++}", StartNodeId = $"T{i + 1}", EndNodeId = $"T{i + 2}", SectionName = chordSection });
        }

        for (int i = 0; i <= panels; i++)
        {
            members.Add(new TrussMemberRow { Id = $"M{idx++}", StartNodeId = $"B{i + 1}", EndNodeId = $"T{i + 1}", SectionName = webSection });
        }

        int mid = panels / 2;
        for (int i = 0; i < panels; i++)
        {
            bool slopeDownTowardCenter = kind == TrussPresetKind.Pratt;
            bool leftHalf = i < mid;
            string nStart = (leftHalf == slopeDownTowardCenter) ? $"T{i + 1}" : $"B{i + 1}";
            string nEnd = (leftHalf == slopeDownTowardCenter) ? $"B{i + 2}" : $"T{i + 2}";
            members.Add(new TrussMemberRow { Id = $"M{idx++}", StartNodeId = nStart, EndNodeId = nEnd, SectionName = webSection });
        }

        return (nodes, members);
    }

    /// <summary>Builds a canonical <see cref="StructuralModel"/> from editable 2D truss rows.</summary>
    public static StructuralModel BuildStructuralModel(
        IReadOnlyList<TrussNodeRow> nodes,
        IReadOnlyList<TrussMemberRow> members,
        UnitSystem units,
        string steelGrade = "ASTM A992",
        bool includeSelfWeight = false)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(units);

        Material steel = string.Equals(steelGrade, "ASTM A36", StringComparison.OrdinalIgnoreCase)
            ? MaterialPresets.SteelA36("MAT-STEEL")
            : MaterialPresets.SteelA992("MAT-STEEL");

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithLoadCase(new LoadCase("LC1", "Truss Load", LoadCaseCategory.Live,
                selfWeightFactor: includeSelfWeight ? 1.0 : 0.0));

        var sectionIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string EnsureSection(string secName)
        {
            string key = string.IsNullOrWhiteSpace(secName) ? "HSS4X4X1/4" : secName.Trim();
            if (sectionIds.TryGetValue(key, out string? existing))
            {
                return existing;
            }

            string id = $"SEC-{sectionIds.Count + 1}";
            CrossSection sec = ShapeCatalogService.Default.TryCreateCrossSection(key, out CrossSection? resolved, id) && resolved is not null
                ? resolved
                : CrossSection.CreateTube(id, key, Length.FromInches(4.0), Length.FromInches(4.0), Length.FromInches(0.233));
            model = model.WithCrossSection(sec);
            sectionIds[key] = id;
            return id;
        }

        int nlIdx = 1;
        foreach (TrussNodeRow row in nodes)
        {
            if (string.IsNullOrWhiteSpace(row.Id))
            {
                continue;
            }

            string nid = row.Id.Trim();
            Length x = units.LengthFromDisplay(double.IsFinite(row.X) ? row.X : 0.0);
            Length y = units.LengthFromDisplay(double.IsFinite(row.Y) ? row.Y : 0.0);
            model = model.WithNode(new StructuralNode(nid, x, y, Length.Zero));

            NodalSupport? sup = row.Support switch
            {
                "Pinned" => NodalSupport.Pinned($"SUP-{nid}", nid),
                "RollerY" => NodalSupport.RollerY($"SUP-{nid}", nid),
                "RollerX" => new NodalSupport($"SUP-{nid}", nid, restrainDx: true),
                "Fixed" => NodalSupport.Fixed($"SUP-{nid}", nid),
                _ => null,
            };
            if (sup is not null)
            {
                model = model.WithSupport(sup);
            }

            double fx = double.IsFinite(row.LoadFx) ? row.LoadFx : 0.0;
            double fy = double.IsFinite(row.LoadFy) ? row.LoadFy : 0.0;
            if (Math.Abs(fx) > 1e-12 || Math.Abs(fy) > 1e-12)
            {
                model = model.WithNodalLoad(new NodalLoad(
                    $"NL-{nlIdx++}",
                    "LC1",
                    nid,
                    fx: units.ForceFromDisplay(fx),
                    fy: units.ForceFromDisplay(fy)));
            }
        }

        foreach (TrussMemberRow m in members)
        {
            if (string.IsNullOrWhiteSpace(m.Id) ||
                string.IsNullOrWhiteSpace(m.StartNodeId) ||
                string.IsNullOrWhiteSpace(m.EndNodeId))
            {
                continue;
            }

            string sid = EnsureSection(m.SectionName);
            model = model.WithMember(new FrameMember(
                m.Id.Trim(),
                m.StartNodeId.Trim(),
                m.EndNodeId.Trim(),
                steel.Id,
                sid)
            {
                MemberType = FrameMemberType.Truss,
            });
        }

        return model with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"2D Truss ({nodes.Count} Nodes, {members.Count} Members)",
                Description = "Created in SaaSFEA /tools/truss standalone 2D Truss Solver.",
                DisplayUnitPreset = units.Preset,
            },
        };
    }

    /// <summary>Solves the 2D truss and evaluates AISC 360-22 axial tension/compression unity checks.</summary>
    public static TrussSolverOutput Solve(
        IReadOnlyList<TrussNodeRow> nodes,
        IReadOnlyList<TrussMemberRow> members,
        UnitSystem units,
        string steelGrade = "ASTM A992",
        Aisc360DesignMethod designMethod = Aisc360DesignMethod.Lrfd,
        bool includeSelfWeight = false)
    {
        StructuralModel model;
        try
        {
            model = BuildStructuralModel(nodes, members, units, steelGrade, includeSelfWeight);
        }
        catch (Exception ex)
        {
            return new TrussSolverOutput
            {
                IsSuccess = false,
                ErrorMessage = ex.Message,
                Model = StructuralModel.Empty,
            };
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, new LinearStaticOptions
        {
            Dimension = AnalysisDimension.PlaneXY2D,
            MemberStations = 3,
        });

        if (!analysis.IsSuccess || !analysis.LoadCaseResults.TryGetValue("LC1", out LoadCaseResult? res) || !res.IsSuccess)
        {
            string msg = analysis.ValidationResult.Errors.FirstOrDefault()?.Message
                ?? analysis.FactorizationDiagnostics.FirstOrDefault()?.Message
                ?? "Truss analysis failed (check supports and member triangulation for stability).";
            return new TrussSolverOutput
            {
                IsSuccess = false,
                ErrorMessage = msg,
                Model = model,
            };
        }

        var memberOutputs = new List<TrussMemberOutput>(model.Members.Count);
        var aiscParams = new Aisc360MemberParameters { DesignMethod = designMethod };

        foreach (FrameMember m in model.Members.Values)
        {
            if (!res.MemberResults.TryGetValue(m.Id, out MemberResult? mr))
            {
                continue;
            }

            CrossSection sec = model.CrossSections[m.CrossSectionId];
            double axialN = mr.Stations.Count > 0 ? mr.Stations[0].AxialForce.Newtons : 0.0;
            double stressPa = axialN / Math.Max(1e-9, sec.Area.SquareMeters);
            Aisc360DesignResult d = Aisc360MemberChecker.EvaluateMember(model, m, mr, aiscParams, "LC1");

            memberOutputs.Add(new TrussMemberOutput(
                m.Id,
                m.StartNodeId,
                m.EndNodeId,
                sec.Name,
                mr.Length,
                Force.FromNewtons(axialN),
                Stress.FromPascals(stressPa),
                d.GoverningDcr,
                d.IsPassing));
        }

        double maxDispM = 0.0;
        foreach (NodalDisplacement nd in res.Displacements.Values)
        {
            double mag = Math.Sqrt((nd.Dx.Meters * nd.Dx.Meters) + (nd.Dy.Meters * nd.Dy.Meters));
            if (mag > maxDispM)
            {
                maxDispM = mag;
            }
        }

        return new TrussSolverOutput
        {
            IsSuccess = true,
            Model = model,
            Result = res,
            Members = memberOutputs,
            Reactions = res.Reactions.Values.OrderBy(r => r.NodeId, StringComparer.Ordinal).ToList(),
            MaxDisplacement = Length.FromMeters(maxDispM),
        };
    }
}
