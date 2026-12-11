using System.Buffers.Binary;
using System.Globalization;
using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Viewport;

/// <summary>
/// Builds compact, typed-array-backed <see cref="ViewportScenePayload"/> snapshots from canonical SI
/// <see cref="StructuralModel"/> and <see cref="LoadCaseResult"/> data for 60fps Three.js WebGL rendering.
/// </summary>
public static class ViewportSceneBuilder
{
    private const double MinDimensionMeters = 0.025;
    private const double MaxExtrudeDimensionMeters = 3.0;
    private const double MinSignalTolerance = 1e-12;

    private readonly record struct ResolvedMemberGeometry(
        FrameMember Member,
        StructuralNode StartNode,
        StructuralNode EndNode,
        ElementTransformation Transform);

    /// <summary>
    /// Builds a complete <see cref="ViewportScenePayload"/> for <paramref name="model"/> and optional
    /// <paramref name="activeResult"/>.
    /// </summary>
    public static ViewportScenePayload Build(
        StructuralModel model,
        AnalysisDimension dimension,
        UnitSystem units,
        LoadCaseResult? activeResult,
        ViewportRenderOptions? options = null,
        string? activeLoadCaseId = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(units);
        options ??= new ViewportRenderOptions();

        List<StructuralNode> nodes = [.. model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal)];
        var nodeIndex = new Dictionary<string, int>(nodes.Count, StringComparer.Ordinal);
        for (int i = 0; i < nodes.Count; i++)
        {
            nodeIndex[nodes[i].Id] = i;
        }

        // Compute bounding box in SI meters.
        (float[] bMin, float[] bMax, float[] center, double diagMeters) = ComputeBounds(nodes);

        // Pack node positions & support classifications.
        string[] nodeIds = new string[nodes.Count];
        float[] nodePosFloats = new float[nodes.Count * 3];
        int[] supportTypes = ClassifySupports(model, nodes, nodeIndex);

        for (int i = 0; i < nodes.Count; i++)
        {
            StructuralNode n = nodes[i];
            nodeIds[i] = n.Id;
            int o = i * 3;
            nodePosFloats[o] = (float)n.X.Meters;
            nodePosFloats[o + 1] = (float)n.Y.Meters;
            nodePosFloats[o + 2] = (float)n.Z.Meters;
        }

        // Build unique cross-section extrusion profiles.
        List<CrossSection> sections = [.. model.CrossSections.Values.OrderBy(s => s.Id, StringComparer.Ordinal)];
        var sectionIndexMap = new Dictionary<string, int>(sections.Count, StringComparer.Ordinal);
        var sectionProfiles = new CrossSectionProfileDto[sections.Count];
        for (int i = 0; i < sections.Count; i++)
        {
            sectionIndexMap[sections[i].Id] = i;
            sectionProfiles[i] = BuildSectionProfile(sections[i]);
        }

        // Resolve valid member geometry and pack local frame vectors.
        List<ResolvedMemberGeometry> resolvedMembers = ResolveMembers(model);
        string[] memberIds = new string[resolvedMembers.Count];
        int[] memberTypes = new int[resolvedMembers.Count];
        int[] memberSectionIndices = new int[resolvedMembers.Count];
        float[] memberFrames = new float[resolvedMembers.Count * 15];

        for (int i = 0; i < resolvedMembers.Count; i++)
        {
            ResolvedMemberGeometry rm = resolvedMembers[i];
            memberIds[i] = rm.Member.Id;
            memberTypes[i] = rm.Member.MemberType == FrameMemberType.Truss ? 1 : 0;
            memberSectionIndices[i] = sectionIndexMap.TryGetValue(rm.Member.CrossSectionId, out int sIdx) ? sIdx : -1;

            int o = i * 15;
            memberFrames[o] = (float)rm.StartNode.X.Meters;
            memberFrames[o + 1] = (float)rm.StartNode.Y.Meters;
            memberFrames[o + 2] = (float)rm.StartNode.Z.Meters;
            memberFrames[o + 3] = (float)rm.EndNode.X.Meters;
            memberFrames[o + 4] = (float)rm.EndNode.Y.Meters;
            memberFrames[o + 5] = (float)rm.EndNode.Z.Meters;
            memberFrames[o + 6] = (float)rm.Transform.ExX;
            memberFrames[o + 7] = (float)rm.Transform.ExY;
            memberFrames[o + 8] = (float)rm.Transform.ExZ;
            memberFrames[o + 9] = (float)rm.Transform.EyX;
            memberFrames[o + 10] = (float)rm.Transform.EyY;
            memberFrames[o + 11] = (float)rm.Transform.EyZ;
            memberFrames[o + 12] = (float)rm.Transform.EzX;
            memberFrames[o + 13] = (float)rm.Transform.EzY;
            memberFrames[o + 14] = (float)rm.Transform.EzZ;
        }

        bool hasResults = activeResult is { IsSuccess: true };

        // Build deformed geometry buffers when solved results exist.
        double maxDispMeters = 0.0;
        double autoDeformedScale = 0.0;
        double effectiveDeformedScale = 0.0;
        float[] deformedNodePos = [];
        float[] deformedSegments = [];

        if (hasResults && activeResult is not null)
        {
            (maxDispMeters, autoDeformedScale, effectiveDeformedScale, deformedNodePos, deformedSegments) =
                BuildDeformedGeometry(nodes, resolvedMembers, activeResult, diagMeters, options.DeformedScaleMultiplier);
        }

        // Build active diagram triangles and perimeter lines.
        float[] diagTriPos = [];
        float[] diagTriSigns = [];
        float[] diagOutPos = [];
        float[] diagOutSigns = [];
        ViewportDiagramLegend? diagLegend = null;

        if (hasResults && activeResult is not null && options.DiagramKind != ViewportDiagramKind.None)
        {
            (diagTriPos, diagTriSigns, diagOutPos, diagOutSigns, diagLegend) = BuildDiagramGeometry(
                resolvedMembers,
                activeResult,
                options.DiagramKind,
                diagMeters,
                options.DiagramScaleMultiplier,
                units);
        }

        // Build support reaction arrows and labels.
        float[] reactionArrows = [];
        string[] reactionLabels = [];
        if (hasResults && activeResult is not null && options.ShowReactionArrows)
        {
            (reactionArrows, reactionLabels) = BuildReactionArrows(model, activeResult, units);
        }

        // Build applied load preview arrows if toggled.
        float[] loadArrows = options.ShowAppliedLoads
            ? BuildLoadArrows(model, resolvedMembers, diagMeters, activeLoadCaseId)
            : [];

        return new ViewportScenePayload
        {
            Is2DLocked = dimension == AnalysisDimension.PlaneXY2D,
            HasResults = hasResults,
            ShowGrid = options.ShowGrid,
            SnapToGrid = options.SnapToGrid,
            GridSpacingMeters = Math.Max(1e-4, options.GridSpacingMeters),
            ShowExtrudedSections = options.ShowExtrudedSections,
            ShowDeformedShape = hasResults && options.ShowDeformedShape,
            ShowReactionArrows = hasResults && options.ShowReactionArrows,
            ShowAppliedLoads = options.ShowAppliedLoads,
            ShowLabels = options.ShowLabels,
            AutoDeformedScale = autoDeformedScale,
            EffectiveDeformedScale = effectiveDeformedScale,
            MaxDisplacementMeters = maxDispMeters,
            LengthUnitSymbol = units.LengthSymbol,
            LengthUnitScaleFromMeters = units.ToDisplay(Length.FromMeters(1.0)),
            ForceUnitSymbol = units.ForceSymbol,
            ForceUnitScaleFromNewtons = units.ToDisplay(Force.FromNewtons(1.0)),
            MomentUnitSymbol = units.MomentSymbol,
            MomentUnitScaleFromNewtonMeters = units.ToDisplay(Moment.FromNewtonMeters(1.0)),
            BoundsMin = bMin,
            BoundsMax = bMax,
            Center = center,
            DiagonalMeters = diagMeters,
            NodeIds = nodeIds,
            NodePositionsBytes = PackFloats(nodePosFloats),
            DeformedNodePositionsBytes = PackFloats(deformedNodePos),
            SupportTypes = supportTypes,
            MemberIds = memberIds,
            MemberTypes = memberTypes,
            MemberSectionIndices = memberSectionIndices,
            MemberFramesBytes = PackFloats(memberFrames),
            SectionProfiles = sectionProfiles,
            DeformedSegmentsBytes = PackFloats(deformedSegments),
            DiagramTriPositionsBytes = PackFloats(diagTriPos),
            DiagramTriSignsBytes = PackFloats(diagTriSigns),
            DiagramOutlineBytes = PackFloats(diagOutPos),
            DiagramOutlineSignsBytes = PackFloats(diagOutSigns),
            DiagramLegend = diagLegend,
            ReactionArrowsBytes = PackFloats(reactionArrows),
            ReactionLabels = reactionLabels,
            LoadArrowsBytes = PackFloats(loadArrows),
        };
    }

    /// <summary>
    /// Computes the closed 2D polygon profile in local <c>(z, y)</c> meters for <paramref name="section"/>.
    /// </summary>
    public static CrossSectionProfileDto BuildSectionProfile(CrossSection section)
    {
        ArgumentNullException.ThrowIfNull(section);

        double area = Math.Max(section.Area.SquareMeters, 1e-6);
        double estDepth = Math.Clamp(Math.Sqrt(12.0 * section.InertiaZ.MetersToFourth / area), MinDimensionMeters, MaxExtrudeDimensionMeters);
        double estWidth = Math.Clamp(Math.Sqrt(12.0 * section.InertiaY.MetersToFourth / area), MinDimensionMeters, MaxExtrudeDimensionMeters);

        double d = Math.Clamp(section.Dimensions?.Depth?.Meters ?? estDepth, MinDimensionMeters, MaxExtrudeDimensionMeters);
        double b = Math.Clamp(section.Dimensions?.Width?.Meters ?? estWidth, MinDimensionMeters, MaxExtrudeDimensionMeters);

        float[] outer;
        float[] inner = [];

        switch (section.ShapeType)
        {
            case CrossSectionShapeType.IShape:
            {
                double tf = Math.Clamp(section.Dimensions?.FlangeThickness?.Meters ?? (d * 0.07), 0.004, d * 0.40);
                double tw = Math.Clamp(section.Dimensions?.WebThickness?.Meters ?? (b * 0.06), 0.004, b * 0.45);
                double hz = b * 0.5;
                double hy = d * 0.5;
                double htw = tw * 0.5;
                double wy = hy - tf;
                outer = ToFloatArray(
                    (-hz, -hy), (hz, -hy), (hz, -wy), (htw, -wy),
                    (htw, wy), (hz, wy), (hz, hy), (-hz, hy),
                    (-hz, wy), (-htw, wy), (-htw, -wy), (-hz, -wy));
                break;
            }

            case CrossSectionShapeType.Tube:
            {
                double maxWall = 0.42 * Math.Min(b, d);
                double t = Math.Clamp(section.Dimensions?.WallThickness?.Meters ?? (Math.Min(b, d) * 0.08), 0.003, maxWall);
                double hz = b * 0.5;
                double hy = d * 0.5;
                double iz = hz - t;
                double iy = hy - t;
                outer = ToFloatArray((-hz, -hy), (hz, -hy), (hz, hy), (-hz, hy));
                inner = ToFloatArray((-iz, -iy), (-iz, iy), (iz, iy), (iz, -iy));
                break;
            }

            case CrossSectionShapeType.Pipe:
            {
                double od = Math.Max(b, d);
                double ro = od * 0.5;
                double t = Math.Clamp(section.Dimensions?.WallThickness?.Meters ?? (od * 0.08), 0.003, ro * 0.85);
                double ri = Math.Max(0.002, ro - t);
                const int segments = 24;
                outer = BuildCircleLoop(ro, segments, clockwise: false);
                inner = BuildCircleLoop(ri, segments, clockwise: true);
                d = od;
                b = od;
                break;
            }

            case CrossSectionShapeType.Channel:
            {
                double tf = Math.Clamp(section.Dimensions?.FlangeThickness?.Meters ?? (d * 0.08), 0.004, d * 0.40);
                double tw = Math.Clamp(section.Dimensions?.WebThickness?.Meters ?? (b * 0.08), 0.004, b * 0.45);
                double aFlange = (b - tw) * tf;
                double aWeb = d * tw;
                double zBar = ((aWeb * (tw * 0.5)) + (2.0 * aFlange * (tw + ((b - tw) * 0.5)))) / (aWeb + (2.0 * aFlange));
                double hy = d * 0.5;
                double wy = hy - tf;
                outer = ToFloatArray(
                    (-zBar, -hy), (b - zBar, -hy), (b - zBar, -wy), (tw - zBar, -wy),
                    (tw - zBar, wy), (b - zBar, wy), (b - zBar, hy), (-zBar, hy));
                break;
            }

            case CrossSectionShapeType.Angle:
            {
                double t = Math.Clamp(
                    section.Dimensions?.WallThickness?.Meters
                    ?? section.Dimensions?.WebThickness?.Meters
                    ?? (Math.Min(b, d) * 0.12),
                    0.004,
                    Math.Min(b, d) * 0.45);
                double a1 = d * t;
                double a2 = (b - t) * t;
                double zBar = ((a1 * (t * 0.5)) + (a2 * (t + ((b - t) * 0.5)))) / (a1 + a2);
                double yBar = ((a1 * (d * 0.5)) + (a2 * (t * 0.5))) / (a1 + a2);
                outer = ToFloatArray(
                    (-zBar, -yBar),
                    (b - zBar, -yBar),
                    (b - zBar, t - yBar),
                    (t - zBar, t - yBar),
                    (t - zBar, d - yBar),
                    (-zBar, d - yBar));
                break;
            }

            case CrossSectionShapeType.Tee:
            {
                double tf = Math.Clamp(section.Dimensions?.FlangeThickness?.Meters ?? (d * 0.09), 0.004, d * 0.45);
                double tw = Math.Clamp(section.Dimensions?.WebThickness?.Meters ?? (b * 0.08), 0.004, b * 0.45);
                double hStem = d - tf;
                double aFlange = b * tf;
                double aStem = hStem * tw;
                double yBarFromTop = ((aFlange * (tf * 0.5)) + (aStem * (tf + (hStem * 0.5)))) / (aFlange + aStem);
                double yTop = yBarFromTop;
                double yFlangeBot = yBarFromTop - tf;
                double yStemBot = yBarFromTop - d;
                double hz = b * 0.5;
                double htw = tw * 0.5;
                outer = ToFloatArray(
                    (-htw, yStemBot), (htw, yStemBot), (htw, yFlangeBot), (hz, yFlangeBot),
                    (hz, yTop), (-hz, yTop), (-hz, yFlangeBot), (-htw, yFlangeBot));
                break;
            }

            default:
            {
                double hz = b * 0.5;
                double hy = d * 0.5;
                outer = ToFloatArray((-hz, -hy), (hz, -hy), (hz, hy), (-hz, hy));
                break;
            }
        }

        return new CrossSectionProfileDto(
            section.Id,
            section.Name,
            section.ShapeType.ToString(),
            outer,
            inner,
            (float)d,
            (float)b);
    }

    /// <summary>Packs a span of <see cref="float"/> values into little-endian IEEE 754 bytes.</summary>
    public static byte[] PackFloats(ReadOnlySpan<float> values)
    {
        if (values.Length == 0)
        {
            return [];
        }

        byte[] bytes = new byte[values.Length * sizeof(float)];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float)), values[i]);
        }

        return bytes;
    }

    private static (float[] Min, float[] Max, float[] Center, double Diagonal) ComputeBounds(
        IReadOnlyList<StructuralNode> nodes)
    {
        if (nodes.Count == 0)
        {
            return ([-5f, -5f, -5f], [5f, 5f, 5f], [0f, 0f, 0f], 14.0);
        }

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;

        for (int i = 0; i < nodes.Count; i++)
        {
            StructuralNode n = nodes[i];
            minX = Math.Min(minX, n.X.Meters);
            maxX = Math.Max(maxX, n.X.Meters);
            minY = Math.Min(minY, n.Y.Meters);
            maxY = Math.Max(maxY, n.Y.Meters);
            minZ = Math.Min(minZ, n.Z.Meters);
            maxZ = Math.Max(maxZ, n.Z.Meters);
        }

        double dx = maxX - minX;
        double dy = maxY - minY;
        double dz = maxZ - minZ;
        double diag = Math.Max(1.0, Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)));

        return (
            [(float)minX, (float)minY, (float)minZ],
            [(float)maxX, (float)maxY, (float)maxZ],
            [(float)((minX + maxX) * 0.5), (float)((minY + maxY) * 0.5), (float)((minZ + maxZ) * 0.5)],
            diag);
    }

    private static int[] ClassifySupports(
        StructuralModel model,
        IReadOnlyList<StructuralNode> nodes,
        IReadOnlyDictionary<string, int> nodeIndex)
    {
        int[] types = new int[nodes.Count];
        foreach (NodalSupport sup in model.Supports.Values)
        {
            if (!nodeIndex.TryGetValue(sup.NodeId, out int idx))
            {
                continue;
            }

            int cls;
            if (sup.RestrainDx && sup.RestrainDy && sup.RestrainRz)
            {
                cls = 1; // Fixed
            }
            else if (sup.RestrainDx && sup.RestrainDy)
            {
                cls = 2; // Pinned
            }
            else if (sup.RestrainDx || sup.RestrainDy || sup.RestrainDz || sup.RestrainRx || sup.RestrainRy || sup.RestrainRz)
            {
                cls = 3; // Roller / partial restraint
            }
            else if (sup.SpringKxNewtonsPerMeter > 0.0 || sup.SpringKyNewtonsPerMeter > 0.0 || sup.SpringKzNewtonsPerMeter > 0.0 ||
                     sup.SpringKrxNewtonMetersPerRad > 0.0 || sup.SpringKryNewtonMetersPerRad > 0.0 || sup.SpringKrzNewtonMetersPerRad > 0.0)
            {
                cls = 4; // Elastic spring
            }
            else
            {
                cls = 0;
            }

            // Keep strongest restraint precedence if multiple support records target one node.
            if (cls > 0 && (types[idx] == 0 || cls < types[idx]))
            {
                types[idx] = cls;
            }
        }

        return types;
    }

    private static List<ResolvedMemberGeometry> ResolveMembers(StructuralModel model)
    {
        var list = new List<ResolvedMemberGeometry>(model.Members.Count);
        foreach (FrameMember m in model.Members.Values.OrderBy(mem => mem.Id, StringComparer.Ordinal))
        {
            if (!model.Nodes.TryGetValue(m.StartNodeId, out StructuralNode? ni) ||
                !model.Nodes.TryGetValue(m.EndNodeId, out StructuralNode? nj))
            {
                continue;
            }

            if (ni.DistanceTo(nj).Meters <= GeometryGuard.DefaultLengthToleranceMeters)
            {
                continue;
            }

            StructuralNode? kNode = m.OrientationNodeId is not null && model.Nodes.TryGetValue(m.OrientationNodeId, out StructuralNode? kn)
                ? kn
                : null;

            ElementTransformation transform;
            try
            {
                transform = ElementTransformation.Create(ni, nj, m.RollAngle, kNode);
            }
            catch (ArgumentException)
            {
                // Fallback without K-node if user is mid-edit with a collinear K-node.
                transform = ElementTransformation.Create(ni, nj, m.RollAngle, null);
            }

            list.Add(new ResolvedMemberGeometry(m, ni, nj, transform));
        }

        return list;
    }

    private static (
        double MaxDispMeters,
        double AutoScale,
        double EffectiveScale,
        float[] DeformedNodePos,
        float[] DeformedSegments) BuildDeformedGeometry(
            IReadOnlyList<StructuralNode> nodes,
            IReadOnlyList<ResolvedMemberGeometry> members,
            LoadCaseResult result,
            double diagMeters,
            double scaleMultiplier)
    {
        double maxDisp = 0.0;
        foreach (NodalDisplacement d in result.Displacements.Values)
        {
            double mag = Math.Sqrt((d.Dx.Meters * d.Dx.Meters) + (d.Dy.Meters * d.Dy.Meters) + (d.Dz.Meters * d.Dz.Meters));
            if (mag > maxDisp)
            {
                maxDisp = mag;
            }
        }

        foreach (MemberResult mr in result.MemberResults.Values)
        {
            foreach (MemberStationResult st in mr.Stations)
            {
                double mag = Math.Sqrt(
                    (st.LocalU.Meters * st.LocalU.Meters) +
                    (st.LocalV.Meters * st.LocalV.Meters) +
                    (st.LocalW.Meters * st.LocalW.Meters));
                if (mag > maxDisp)
                {
                    maxDisp = mag;
                }
            }
        }

        double clampedMult = Math.Clamp(double.IsFinite(scaleMultiplier) ? scaleMultiplier : 1.0, 0.0, 100.0);
        double autoScale = maxDisp > MinSignalTolerance
            ? Math.Clamp(diagMeters * 0.10, 0.20, 2.5) / maxDisp
            : 0.0;
        double effectiveScale = autoScale * clampedMult;

        float[] defNodes = new float[nodes.Count * 3];
        for (int i = 0; i < nodes.Count; i++)
        {
            StructuralNode n = nodes[i];
            double dx = 0.0, dy = 0.0, dz = 0.0;
            if (result.Displacements.TryGetValue(n.Id, out NodalDisplacement? disp))
            {
                dx = disp.Dx.Meters * effectiveScale;
                dy = disp.Dy.Meters * effectiveScale;
                dz = disp.Dz.Meters * effectiveScale;
            }

            int o = i * 3;
            defNodes[o] = (float)(n.X.Meters + dx);
            defNodes[o + 1] = (float)(n.Y.Meters + dy);
            defNodes[o + 2] = (float)(n.Z.Meters + dz);
        }

        var segList = new List<float>(members.Count * 60);
        for (int i = 0; i < members.Count; i++)
        {
            ResolvedMemberGeometry rm = members[i];
            if (result.MemberResults.TryGetValue(rm.Member.Id, out MemberResult? mr) && mr.Stations.Count >= 2)
            {
                double prevX = 0, prevY = 0, prevZ = 0;
                for (int s = 0; s < mr.Stations.Count; s++)
                {
                    MemberStationResult st = mr.Stations[s];
                    double x = st.Position.Meters;
                    (double gx, double gy, double gz) = rm.Transform.LocalToGlobalVector(
                        st.LocalU.Meters * effectiveScale,
                        st.LocalV.Meters * effectiveScale,
                        st.LocalW.Meters * effectiveScale);

                    double px = rm.StartNode.X.Meters + (x * rm.Transform.ExX) + gx;
                    double py = rm.StartNode.Y.Meters + (x * rm.Transform.ExY) + gy;
                    double pz = rm.StartNode.Z.Meters + (x * rm.Transform.ExZ) + gz;

                    if (s > 0)
                    {
                        segList.Add((float)prevX);
                        segList.Add((float)prevY);
                        segList.Add((float)prevZ);
                        segList.Add((float)px);
                        segList.Add((float)py);
                        segList.Add((float)pz);
                    }

                    prevX = px;
                    prevY = py;
                    prevZ = pz;
                }
            }
            else
            {
                // Fallback straight deformed chord from nodal displacements.
                double dx1 = 0, dy1 = 0, dz1 = 0, dx2 = 0, dy2 = 0, dz2 = 0;
                if (result.Displacements.TryGetValue(rm.StartNode.Id, out NodalDisplacement? d1))
                {
                    dx1 = d1.Dx.Meters * effectiveScale;
                    dy1 = d1.Dy.Meters * effectiveScale;
                    dz1 = d1.Dz.Meters * effectiveScale;
                }

                if (result.Displacements.TryGetValue(rm.EndNode.Id, out NodalDisplacement? d2))
                {
                    dx2 = d2.Dx.Meters * effectiveScale;
                    dy2 = d2.Dy.Meters * effectiveScale;
                    dz2 = d2.Dz.Meters * effectiveScale;
                }

                segList.Add((float)(rm.StartNode.X.Meters + dx1));
                segList.Add((float)(rm.StartNode.Y.Meters + dy1));
                segList.Add((float)(rm.StartNode.Z.Meters + dz1));
                segList.Add((float)(rm.EndNode.X.Meters + dx2));
                segList.Add((float)(rm.EndNode.Y.Meters + dy2));
                segList.Add((float)(rm.EndNode.Z.Meters + dz2));
            }
        }

        return (maxDisp, autoScale, effectiveScale, defNodes, [.. segList]);
    }

    private static (
        float[] TriPos,
        float[] TriSigns,
        float[] OutPos,
        float[] OutSigns,
        ViewportDiagramLegend Legend) BuildDiagramGeometry(
            IReadOnlyList<ResolvedMemberGeometry> members,
            LoadCaseResult result,
            ViewportDiagramKind kind,
            double diagMeters,
            double scaleMultiplier,
            UnitSystem units)
    {
        bool isMoment = kind is ViewportDiagramKind.MomentZ or ViewportDiagramKind.MomentY or ViewportDiagramKind.Torsion;
        double unitScale = isMoment
            ? units.ToDisplay(Moment.FromNewtonMeters(1.0))
            : units.ToDisplay(Force.FromNewtons(1.0));
        string unitSymbol = isMoment ? units.MomentSymbol : units.ForceSymbol;
        string title = kind switch
        {
            ViewportDiagramKind.Axial => "Axial Force N",
            ViewportDiagramKind.ShearY => "Shear Force Vy",
            ViewportDiagramKind.ShearZ => "Shear Force Vz",
            ViewportDiagramKind.MomentZ => "Bending Moment Mz",
            ViewportDiagramKind.MomentY => "Bending Moment My",
            ViewportDiagramKind.Torsion => "Torsion T",
            _ => "Diagram",
        };

        double minSi = 0.0;
        double maxSi = 0.0;
        double maxAbsSi = 0.0;
        string peakMember = string.Empty;
        bool hasAnyStation = false;

        foreach (ResolvedMemberGeometry rm in members)
        {
            if (!result.MemberResults.TryGetValue(rm.Member.Id, out MemberResult? mr))
            {
                continue;
            }

            foreach (MemberStationResult st in mr.Stations)
            {
                double val = ExtractDiagramValueSi(st, kind);
                if (!hasAnyStation)
                {
                    minSi = val;
                    maxSi = val;
                    hasAnyStation = true;
                }
                else
                {
                    if (val < minSi) minSi = val;
                    if (val > maxSi) maxSi = val;
                }

                double absVal = Math.Abs(val);
                if (absVal > maxAbsSi)
                {
                    maxAbsSi = absVal;
                    peakMember = rm.Member.Id;
                }
            }
        }

        var legend = new ViewportDiagramLegend(
            kind,
            title,
            unitSymbol,
            minSi * unitScale,
            maxSi * unitScale,
            maxAbsSi * unitScale,
            peakMember);

        if (maxAbsSi <= MinSignalTolerance)
        {
            return ([], [], [], [], legend);
        }

        double clampedMult = Math.Clamp(double.IsFinite(scaleMultiplier) ? scaleMultiplier : 1.0, 0.1, 10.0);
        double targetPeakMeters = Math.Clamp(diagMeters * 0.10, 0.25, 3.0) * clampedMult;
        double geomScale = targetPeakMeters / maxAbsSi;

        bool useLocalZAxis = kind is ViewportDiagramKind.ShearZ or ViewportDiagramKind.MomentY;

        var triPos = new List<float>(members.Count * 180);
        var triSigns = new List<float>(members.Count * 60);
        var outPos = new List<float>(members.Count * 80);
        var outSigns = new List<float>(members.Count * 30);

        foreach (ResolvedMemberGeometry rm in members)
        {
            if (!result.MemberResults.TryGetValue(rm.Member.Id, out MemberResult? mr) || mr.Stations.Count < 2)
            {
                continue;
            }

            double axX = useLocalZAxis ? rm.Transform.EzX : rm.Transform.EyX;
            double axY = useLocalZAxis ? rm.Transform.EzY : rm.Transform.EyY;
            double axZ = useLocalZAxis ? rm.Transform.EzZ : rm.Transform.EyZ;

            for (int s = 0; s < mr.Stations.Count - 1; s++)
            {
                MemberStationResult st0 = mr.Stations[s];
                MemberStationResult st1 = mr.Stations[s + 1];

                double v0 = ExtractDiagramValueSi(st0, kind);
                double v1 = ExtractDiagramValueSi(st1, kind);

                double x0 = st0.Position.Meters;
                double x1 = st1.Position.Meters;

                double bx0 = rm.StartNode.X.Meters + (x0 * rm.Transform.ExX);
                double by0 = rm.StartNode.Y.Meters + (x0 * rm.Transform.ExY);
                double bz0 = rm.StartNode.Z.Meters + (x0 * rm.Transform.ExZ);

                double bx1 = rm.StartNode.X.Meters + (x1 * rm.Transform.ExX);
                double by1 = rm.StartNode.Y.Meters + (x1 * rm.Transform.ExY);
                double bz1 = rm.StartNode.Z.Meters + (x1 * rm.Transform.ExZ);

                double dx0 = bx0 + (v0 * geomScale * axX);
                double dy0 = by0 + (v0 * geomScale * axY);
                double dz0 = bz0 + (v0 * geomScale * axZ);

                double dx1 = bx1 + (v1 * geomScale * axX);
                double dy1 = by1 + (v1 * geomScale * axY);
                double dz1 = bz1 + (v1 * geomScale * axZ);

                float n0 = (float)(v0 / maxAbsSi);
                float n1 = (float)(v1 / maxAbsSi);

                // Start tick at station 0
                if (s == 0 && Math.Abs(v0) > maxAbsSi * 1e-4)
                {
                    AddSegment(outPos, outSigns, bx0, by0, bz0, dx0, dy0, dz0, n0, n0);
                }

                // End tick at final station
                if (s == mr.Stations.Count - 2 && Math.Abs(v1) > maxAbsSi * 1e-4)
                {
                    AddSegment(outPos, outSigns, bx1, by1, bz1, dx1, dy1, dz1, n1, n1);
                }

                if (Math.Abs(v0) <= maxAbsSi * 1e-5 && Math.Abs(v1) <= maxAbsSi * 1e-5)
                {
                    continue;
                }

                if ((v0 > 0 && v1 < 0) || (v0 < 0 && v1 > 0))
                {
                    // Split cleanly at zero crossing to avoid bowtie self-intersection triangles.
                    double t = -v0 / (v1 - v0);
                    double mx = bx0 + (t * (bx1 - bx0));
                    double my = by0 + (t * (by1 - by0));
                    double mz = bz0 + (t * (bz1 - bz0));

                    float s0Zero = Math.Sign(v0) * 1e-4f;
                    float s1Zero = Math.Sign(v1) * 1e-4f;

                    AddTriangle(triPos, triSigns, bx0, by0, bz0, mx, my, mz, dx0, dy0, dz0, n0, s0Zero, n0);
                    AddTriangle(triPos, triSigns, mx, my, mz, bx1, by1, bz1, dx1, dy1, dz1, s1Zero, n1, n1);

                    AddSegment(outPos, outSigns, dx0, dy0, dz0, mx, my, mz, n0, s0Zero);
                    AddSegment(outPos, outSigns, mx, my, mz, dx1, dy1, dz1, s1Zero, n1);
                }
                else
                {
                    float baseSign0 = Math.Abs(n0) > 1e-5f ? n0 : (float)(Math.Sign(v1) * 1e-4);
                    float baseSign1 = Math.Abs(n1) > 1e-5f ? n1 : (float)(Math.Sign(v0) * 1e-4);

                    AddTriangle(triPos, triSigns, bx0, by0, bz0, bx1, by1, bz1, dx1, dy1, dz1, baseSign0, baseSign1, baseSign1);
                    AddTriangle(triPos, triSigns, bx0, by0, bz0, dx1, dy1, dz1, dx0, dy0, dz0, baseSign0, baseSign1, baseSign0);

                    AddSegment(outPos, outSigns, dx0, dy0, dz0, dx1, dy1, dz1, baseSign0, baseSign1);
                }
            }
        }

        return ([.. triPos], [.. triSigns], [.. outPos], [.. outSigns], legend);
    }

    private static double ExtractDiagramValueSi(MemberStationResult st, ViewportDiagramKind kind) => kind switch
    {
        ViewportDiagramKind.Axial => st.AxialForce.Newtons,
        ViewportDiagramKind.ShearY => st.ShearY.Newtons,
        ViewportDiagramKind.ShearZ => st.ShearZ.Newtons,
        ViewportDiagramKind.MomentZ => st.MomentZ.NewtonMeters,
        ViewportDiagramKind.MomentY => st.MomentY.NewtonMeters,
        ViewportDiagramKind.Torsion => st.Torsion.NewtonMeters,
        _ => 0.0,
    };

    private static (float[] Arrows, string[] Labels) BuildReactionArrows(
        StructuralModel model,
        LoadCaseResult result,
        UnitSystem units)
    {
        var arrows = new List<float>(result.Reactions.Count * 9);
        var labels = new List<string>(result.Reactions.Count);

        foreach (SupportReaction r in result.Reactions.Values.OrderBy(x => x.NodeId, StringComparer.Ordinal))
        {
            if (!model.Nodes.TryGetValue(r.NodeId, out StructuralNode? node))
            {
                continue;
            }

            double fx = r.Fx.Newtons;
            double fy = r.Fy.Newtons;
            double fz = r.Fz.Newtons;
            double mx = r.Mx.NewtonMeters;
            double my = r.My.NewtonMeters;
            double mz = r.Mz.NewtonMeters;

            double fMag = Math.Sqrt((fx * fx) + (fy * fy) + (fz * fz));
            double mMag = Math.Sqrt((mx * mx) + (my * my) + (mz * mz));
            if (fMag <= 1e-6 && mMag <= 1e-6)
            {
                continue;
            }

            arrows.Add((float)node.X.Meters);
            arrows.Add((float)node.Y.Meters);
            arrows.Add((float)node.Z.Meters);
            arrows.Add((float)fx);
            arrows.Add((float)fy);
            arrows.Add((float)fz);
            arrows.Add((float)mx);
            arrows.Add((float)my);
            arrows.Add((float)mz);

            labels.Add(FormatReactionLabel(r, units));
        }

        return ([.. arrows], [.. labels]);
    }

    private static string FormatReactionLabel(SupportReaction r, UnitSystem units)
    {
        var parts = new List<string>(4);
        AddForcePart(parts, "Fx", r.Fx, units);
        AddForcePart(parts, "Fy", r.Fy, units);
        AddForcePart(parts, "Fz", r.Fz, units);
        AddMomentPart(parts, "Mx", r.Mx, units);
        AddMomentPart(parts, "My", r.My, units);
        AddMomentPart(parts, "Mz", r.Mz, units);
        return parts.Count == 0 ? r.NodeId : $"{r.NodeId}: {string.Join(", ", parts)}";
    }

    private static void AddForcePart(List<string> parts, string label, Force f, UnitSystem units)
    {
        if (Math.Abs(f.Newtons) > 1e-3)
        {
            double d = units.ToDisplay(f);
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{label}={d:F1}{units.ForceSymbol}"));
        }
    }

    private static void AddMomentPart(List<string> parts, string label, Moment m, UnitSystem units)
    {
        if (Math.Abs(m.NewtonMeters) > 1e-3)
        {
            double d = units.ToDisplay(m);
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{label}={d:F1}{units.MomentSymbol}"));
        }
    }

    private static float[] BuildLoadArrows(
        StructuralModel model,
        IReadOnlyList<ResolvedMemberGeometry> members,
        double diagMeters,
        string? activeLoadCaseId)
    {
        var memberLookup = members.ToDictionary(m => m.Member.Id, StringComparer.Ordinal);
        double arrowLen = Math.Clamp(diagMeters * 0.08, 0.3, 1.5);
        var list = new List<float>();

        foreach (NodalLoad nl in model.NodalLoads.Values)
        {
            if (!string.IsNullOrEmpty(activeLoadCaseId) && !string.Equals(nl.LoadCaseId, activeLoadCaseId, StringComparison.Ordinal))
            {
                continue;
            }

            if (!model.Nodes.TryGetValue(nl.NodeId, out StructuralNode? n))
            {
                continue;
            }

            double fx = nl.Fx.Newtons;
            double fy = nl.Fy.Newtons;
            double fz = nl.Fz.Newtons;
            double mag = Math.Sqrt((fx * fx) + (fy * fy) + (fz * fz));
            if (mag <= 1e-6)
            {
                continue;
            }

            double s = arrowLen / mag;
            list.Add((float)n.X.Meters);
            list.Add((float)n.Y.Meters);
            list.Add((float)n.Z.Meters);
            list.Add((float)(fx * s));
            list.Add((float)(fy * s));
            list.Add((float)(fz * s));
        }

        foreach (MemberDistributedLoad dl in model.MemberDistributedLoads.Values)
        {
            if (!string.IsNullOrEmpty(activeLoadCaseId) && !string.Equals(dl.LoadCaseId, activeLoadCaseId, StringComparison.Ordinal))
            {
                continue;
            }

            if (!memberLookup.TryGetValue(dl.MemberId, out ResolvedMemberGeometry rm))
            {
                continue;
            }

            (double dx, double dy, double dz) = ResolveLoadDirectionVector(dl.Direction, rm.Transform);
            const int samples = 5;
            for (int k = 0; k < samples; k++)
            {
                double t = k / (double)(samples - 1);
                double rel = dl.StartRelativePosition + (t * (dl.EndRelativePosition - dl.StartRelativePosition));
                double w = dl.StartIntensity.NewtonsPerMeter + (t * (dl.EndIntensity.NewtonsPerMeter - dl.StartIntensity.NewtonsPerMeter));
                if (Math.Abs(w) <= 1e-6)
                {
                    continue;
                }

                double sign = Math.Sign(w);
                double dist = rel * rm.Transform.LengthMeters;
                double px = rm.StartNode.X.Meters + (dist * rm.Transform.ExX);
                double py = rm.StartNode.Y.Meters + (dist * rm.Transform.ExY);
                double pz = rm.StartNode.Z.Meters + (dist * rm.Transform.ExZ);

                list.Add((float)px);
                list.Add((float)py);
                list.Add((float)pz);
                list.Add((float)(dx * sign * arrowLen * 0.75));
                list.Add((float)(dy * sign * arrowLen * 0.75));
                list.Add((float)(dz * sign * arrowLen * 0.75));
            }
        }

        foreach (MemberPointLoad pl in model.MemberPointLoads.Values)
        {
            if (!string.IsNullOrEmpty(activeLoadCaseId) && !string.Equals(pl.LoadCaseId, activeLoadCaseId, StringComparison.Ordinal))
            {
                continue;
            }

            if (!memberLookup.TryGetValue(pl.MemberId, out ResolvedMemberGeometry rm))
            {
                continue;
            }

            if (Math.Abs(pl.ForceMagnitude.Newtons) <= 1e-6)
            {
                continue;
            }

            (double dx, double dy, double dz) = ResolveLoadDirectionVector(pl.Direction, rm.Transform);
            double sign = Math.Sign(pl.ForceMagnitude.Newtons);
            double dist = pl.RelativePosition * rm.Transform.LengthMeters;
            double px = rm.StartNode.X.Meters + (dist * rm.Transform.ExX);
            double py = rm.StartNode.Y.Meters + (dist * rm.Transform.ExY);
            double pz = rm.StartNode.Z.Meters + (dist * rm.Transform.ExZ);

            list.Add((float)px);
            list.Add((float)py);
            list.Add((float)pz);
            list.Add((float)(dx * sign * arrowLen));
            list.Add((float)(dy * sign * arrowLen));
            list.Add((float)(dz * sign * arrowLen));
        }

        return [.. list];
    }

    private static (double X, double Y, double Z) ResolveLoadDirectionVector(LoadDirection dir, ElementTransformation t) => dir switch
    {
        LoadDirection.GlobalX => (1.0, 0.0, 0.0),
        LoadDirection.GlobalY => (0.0, 1.0, 0.0),
        LoadDirection.GlobalZ => (0.0, 0.0, 1.0),
        LoadDirection.LocalX => (t.ExX, t.ExY, t.ExZ),
        LoadDirection.LocalY => (t.EyX, t.EyY, t.EyZ),
        LoadDirection.LocalZ => (t.EzX, t.EzY, t.EzZ),
        _ => (0.0, -1.0, 0.0),
    };

    private static float[] ToFloatArray(params (double Z, double Y)[] pts)
    {
        var arr = new float[pts.Length * 2];
        for (int i = 0; i < pts.Length; i++)
        {
            arr[i * 2] = (float)pts[i].Z;
            arr[(i * 2) + 1] = (float)pts[i].Y;
        }

        return arr;
    }

    private static float[] BuildCircleLoop(double radius, int segments, bool clockwise)
    {
        var arr = new float[segments * 2];
        for (int i = 0; i < segments; i++)
        {
            double angle = (clockwise ? -1.0 : 1.0) * (2.0 * Math.PI * i / segments);
            arr[i * 2] = (float)(radius * Math.Cos(angle));
            arr[(i * 2) + 1] = (float)(radius * Math.Sin(angle));
        }

        return arr;
    }

    private static void AddTriangle(
        List<float> pos,
        List<float> signs,
        double x0, double y0, double z0,
        double x1, double y1, double z1,
        double x2, double y2, double z2,
        float s0, float s1, float s2)
    {
        pos.Add((float)x0); pos.Add((float)y0); pos.Add((float)z0);
        pos.Add((float)x1); pos.Add((float)y1); pos.Add((float)z1);
        pos.Add((float)x2); pos.Add((float)y2); pos.Add((float)z2);
        signs.Add(s0);
        signs.Add(s1);
        signs.Add(s2);
    }

    private static void AddSegment(
        List<float> pos,
        List<float> signs,
        double x0, double y0, double z0,
        double x1, double y1, double z1,
        float s0, float s1)
    {
        pos.Add((float)x0); pos.Add((float)y0); pos.Add((float)z0);
        pos.Add((float)x1); pos.Add((float)y1); pos.Add((float)z1);
        signs.Add(s0);
        signs.Add(s1);
    }
}
