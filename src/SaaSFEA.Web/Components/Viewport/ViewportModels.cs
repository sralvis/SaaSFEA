namespace SaaSFEA.Web.Components.Viewport;

/// <summary>
/// Camera projection presets available in the 2D/3D structural viewport.
/// </summary>
public enum ViewportCameraView
{
    /// <summary>Front X-Y elevation plane (locked in 2D XY mode).</summary>
    XY = 0,

    /// <summary>Top X-Z plan view.</summary>
    XZ = 1,

    /// <summary>Side Y-Z elevation view.</summary>
    YZ = 2,

    /// <summary>3D isometric perspective view.</summary>
    Iso = 3,
}

/// <summary>
/// Active pointer interaction tool inside the structural viewport.
/// </summary>
public enum ViewportToolMode
{
    /// <summary>Orbit/pan/zoom camera and pick nodes or members.</summary>
    Select = 0,

    /// <summary>Click on grid or snap plane to place new structural joints.</summary>
    DrawNode = 1,

    /// <summary>Click two snapped points or joints to draw new frame/truss members.</summary>
    DrawMember = 2,

    /// <summary>Drag canvas to pan camera without orbiting or picking.</summary>
    Pan = 3,
}

/// <summary>
/// Internal force or moment diagram rendered along members in the viewport.
/// </summary>
public enum ViewportDiagramKind
{
    /// <summary>No internal force diagram displayed.</summary>
    None = 0,

    /// <summary>Internal axial force diagram <c>N(x)</c> (+ tension, - compression).</summary>
    Axial = 1,

    /// <summary>Internal local Y shear force diagram <c>Vy(x)</c>.</summary>
    ShearY = 2,

    /// <summary>Internal local Z shear force diagram <c>Vz(x)</c>.</summary>
    ShearZ = 3,

    /// <summary>Internal major-axis bending moment diagram <c>Mz(x)</c>.</summary>
    MomentZ = 4,

    /// <summary>Internal minor-axis bending moment diagram <c>My(x)</c>.</summary>
    MomentY = 5,

    /// <summary>Internal torsional moment diagram <c>T(x)</c>.</summary>
    Torsion = 6,
}

/// <summary>
/// Stress, bending moment, membrane resultant, or deflection scalar contour mapped onto 3D plate/shell meshes.
/// </summary>
public enum ViewportShellContourKind
{
    /// <summary>No scalar stress contour; render structural slab color.</summary>
    None = 0,

    /// <summary>Total translational nodal displacement magnitude <c>||d||</c>.</summary>
    Displacement = 1,

    /// <summary>Maximum Von Mises equivalent stress across top, middle, and bottom surfaces.</summary>
    VonMisesMax = 2,

    /// <summary>Top surface (<c>z = +t/2</c>) Von Mises equivalent stress.</summary>
    VonMisesTop = 3,

    /// <summary>Bottom surface (<c>z = -t/2</c>) Von Mises equivalent stress.</summary>
    VonMisesBottom = 4,

    /// <summary>Local bending moment per unit width <c>M_xx</c>.</summary>
    MomentMx = 5,

    /// <summary>Local bending moment per unit width <c>M_yy</c>.</summary>
    MomentMy = 6,

    /// <summary>Local twisting moment per unit width <c>M_xy</c>.</summary>
    MomentMxy = 7,

    /// <summary>Major principal bending moment per unit width <c>M_1</c>.</summary>
    PrincipalMoment1 = 8,

    /// <summary>In-plane membrane axial force per unit width <c>N_xx</c>.</summary>
    MembraneNxx = 9,
}

/// <summary>
/// Selects which extracted eigensolver mode family drives interactive/animated mode-shape display.
/// </summary>
public enum ViewportModeSource
{
    /// <summary>Do not overlay an eigenmode shape (display static model or static deformed shape).</summary>
    None = 0,

    /// <summary>Display an undamped natural vibration mode from modal analysis.</summary>
    Modal = 1,

    /// <summary>Display an elastic buckling mode shape from linear buckling analysis.</summary>
    Buckling = 2,
}

/// <summary>
/// Rendering and overlay flags passed to <see cref="ViewportSceneBuilder"/>.
/// </summary>
public sealed record ViewportRenderOptions
{
    /// <summary>Gets whether the coordinate snap grid is visible.</summary>
    public bool ShowGrid { get; init; } = true;

    /// <summary>Gets whether interactive drawing snaps to grid intersections.</summary>
    public bool SnapToGrid { get; init; } = true;

    /// <summary>Gets the coordinate grid snap spacing in canonical SI meters.</summary>
    public double GridSpacingMeters { get; init; } = 0.6096;

    /// <summary>Gets whether extruded 3D cross-section geometry is rendered on members.</summary>
    public bool ShowExtrudedSections { get; init; } = true;

    /// <summary>Gets whether the scaled deformed shape overlay is rendered when results exist.</summary>
    public bool ShowDeformedShape { get; init; } = true;

    /// <summary>Gets the user multiplier applied atop the auto-computed deformed shape scale.</summary>
    public double DeformedScaleMultiplier { get; init; } = 1.0;

    /// <summary>Gets the active internal force/moment diagram type.</summary>
    public ViewportDiagramKind DiagramKind { get; init; } = ViewportDiagramKind.None;

    /// <summary>Gets the user multiplier applied atop the auto-computed diagram amplitude scale.</summary>
    public double DiagramScaleMultiplier { get; init; } = 1.0;

    /// <summary>Gets whether solved support reaction arrows and labels are rendered.</summary>
    public bool ShowReactionArrows { get; init; } = true;

    /// <summary>Gets whether applied nodal and member load preview arrows are rendered.</summary>
    public bool ShowAppliedLoads { get; init; }

    /// <summary>Gets whether joint/member identifier labels are rendered in the viewport.</summary>
    public bool ShowLabels { get; init; } = true;

    /// <summary>Gets whether shell element edge wireframes are outlined atop shell faces.</summary>
    public bool ShowShellWireframe { get; init; } = true;

    /// <summary>Gets the active stress or bending moment contour mapped onto plate/shell meshes.</summary>
    public ViewportShellContourKind ShellContourKind { get; init; } = ViewportShellContourKind.VonMisesMax;

    /// <summary>Gets whether an animated modal or buckling mode shape overrides static deformed shape.</summary>
    public ViewportModeSource ActiveModeSource { get; init; } = ViewportModeSource.None;

    /// <summary>Gets the 1-based modal or buckling mode number to visualize.</summary>
    public int SelectedModeNumber { get; init; } = 1;

    /// <summary>Gets the user scaling multiplier applied atop auto-computed mode-shape amplitude.</summary>
    public double ModeAmplitudeMultiplier { get; init; } = 1.0;

    /// <summary>Gets whether frame/truss members are color-coded by Step 10 Unity Check (DCR) ratios.</summary>
    public bool ShowDesignDcrOverlay { get; init; }
}

/// <summary>
/// Closed 2D polygon profile (in local <c>(z, y)</c> meters) used by Three.js to extrude 3D member sections.
/// </summary>
/// <param name="Id">Cross-section identifier.</param>
/// <param name="Name">Cross-section display designation.</param>
/// <param name="ShapeType">Shape family name.</param>
/// <param name="OuterLoopZyMeters">Flat <c>[z0, y0, z1, y1, ...]</c> outer contour coordinates in meters.</param>
/// <param name="InnerLoopZyMeters">Flat <c>[z0, y0, ...]</c> inner hollow contour coordinates in meters, or empty.</param>
/// <param name="ApproxDepthMeters">Nominal section depth in meters.</param>
/// <param name="ApproxWidthMeters">Nominal section width in meters.</param>
public sealed record CrossSectionProfileDto(
    string Id,
    string Name,
    string ShapeType,
    float[] OuterLoopZyMeters,
    float[] InnerLoopZyMeters,
    float ApproxDepthMeters,
    float ApproxWidthMeters);

/// <summary>
/// Summary metadata for the currently displayed force/moment diagram legend in active display units.
/// </summary>
/// <param name="Kind">Active diagram type.</param>
/// <param name="Title">Display label for the diagram (e.g., <c>Moment Mz</c>).</param>
/// <param name="UnitSymbol">Active display unit symbol (e.g., <c>kip·ft</c>).</param>
/// <param name="MinDisplayValue">Minimum algebraic diagram value across all stations in active units.</param>
/// <param name="MaxDisplayValue">Maximum algebraic diagram value across all stations in active units.</param>
/// <param name="MaxAbsDisplayValue">Maximum absolute diagram magnitude in active units.</param>
/// <param name="PeakMemberId">Member identifier where the peak absolute value occurs.</param>
public sealed record ViewportDiagramLegend(
    ViewportDiagramKind Kind,
    string Title,
    string UnitSymbol,
    double MinDisplayValue,
    double MaxDisplayValue,
    double MaxAbsDisplayValue,
    string PeakMemberId);

/// <summary>
/// Summary metadata for the currently displayed plate/shell stress or moment contour legend in active display units.
/// </summary>
public sealed record ViewportShellContourLegend(
    ViewportShellContourKind Kind,
    string Title,
    string UnitSymbol,
    double MinDisplayValue,
    double MaxDisplayValue,
    double MaxAbsDisplayValue,
    string PeakShellId);

/// <summary>
/// Metadata describing the currently visualized animated vibration or buckling mode shape.
/// </summary>
public sealed record ViewportModeLegend(
    ViewportModeSource Source,
    int ModeNumber,
    double? FrequencyHz,
    double? PeriodSeconds,
    double? BucklingLoadFactor,
    string Label);

/// <summary>
/// Summary metadata for the Step 10 member Unity Check (DCR) color overlay legend.
/// </summary>
public sealed record ViewportDcrLegend(
    double MaxDcr,
    int EvaluatedCount,
    int PassingCount,
    int FailingCount,
    string PeakMemberId,
    string PeakComboId);

/// <summary>
/// Compact scene payload containing lightweight metadata plus packed little-endian <c>Float32</c>
/// <see cref="byte"/> arrays for fast typed-array transfer to Three.js over Blazor JS interop.
/// </summary>
public sealed record ViewportScenePayload
{
    /// <summary>Gets whether the viewport camera is locked to the 2D XY orthographic plane.</summary>
    public required bool Is2DLocked { get; init; }

    /// <summary>Gets whether solved analysis results are attached to this scene snapshot.</summary>
    public required bool HasResults { get; init; }

    /// <summary>Gets whether the coordinate grid is visible.</summary>
    public required bool ShowGrid { get; init; }

    /// <summary>Gets whether pointer drawing snaps to the grid.</summary>
    public required bool SnapToGrid { get; init; }

    /// <summary>Gets the coordinate grid spacing in meters.</summary>
    public required double GridSpacingMeters { get; init; }

    /// <summary>Gets whether 3D extruded cross-sections should be rendered.</summary>
    public required bool ShowExtrudedSections { get; init; }

    /// <summary>Gets whether the deformed shape overlay should be rendered.</summary>
    public required bool ShowDeformedShape { get; init; }

    /// <summary>Gets whether support reaction arrows should be rendered.</summary>
    public required bool ShowReactionArrows { get; init; }

    /// <summary>Gets whether applied load arrows should be rendered.</summary>
    public required bool ShowAppliedLoads { get; init; }

    /// <summary>Gets whether node/member labels should be rendered.</summary>
    public required bool ShowLabels { get; init; }

    /// <summary>Gets the automatic base displacement magnification factor.</summary>
    public required double AutoDeformedScale { get; init; }

    /// <summary>Gets the effective displacement magnification factor (<c>Auto * Multiplier</c>).</summary>
    public required double EffectiveDeformedScale { get; init; }

    /// <summary>Gets the maximum resultant nodal/station displacement magnitude in meters.</summary>
    public required double MaxDisplacementMeters { get; init; }

    /// <summary>Gets the active length display unit symbol.</summary>
    public required string LengthUnitSymbol { get; init; }

    /// <summary>Gets the multiplicative factor converting meters to active display length units.</summary>
    public required double LengthUnitScaleFromMeters { get; init; }

    /// <summary>Gets the active force display unit symbol.</summary>
    public required string ForceUnitSymbol { get; init; }

    /// <summary>Gets the multiplicative factor converting Newtons to active display force units.</summary>
    public required double ForceUnitScaleFromNewtons { get; init; }

    /// <summary>Gets the active moment display unit symbol.</summary>
    public required string MomentUnitSymbol { get; init; }

    /// <summary>Gets the multiplicative factor converting Newton-meters to active display moment units.</summary>
    public required double MomentUnitScaleFromNewtonMeters { get; init; }

    /// <summary>Gets the model axis-aligned minimum corner <c>[x, y, z]</c> in meters.</summary>
    public required float[] BoundsMin { get; init; }

    /// <summary>Gets the model axis-aligned maximum corner <c>[x, y, z]</c> in meters.</summary>
    public required float[] BoundsMax { get; init; }

    /// <summary>Gets the model bounding center <c>[x, y, z]</c> in meters.</summary>
    public required float[] Center { get; init; }

    /// <summary>Gets the model bounding box diagonal in meters (minimum 1.0 m for empty/single-node models).</summary>
    public required double DiagonalMeters { get; init; }

    /// <summary>Gets ordered node identifiers matching <see cref="NodePositionsBytes"/>.</summary>
    public required string[] NodeIds { get; init; }

    /// <summary>Gets packed <c>Float32</c> coordinates <c>[x, y, z]</c> per node in meters.</summary>
    public required byte[] NodePositionsBytes { get; init; }

    /// <summary>Gets packed <c>Float32</c> deformed coordinates <c>[x, y, z]</c> per node in meters, or empty.</summary>
    public required byte[] DeformedNodePositionsBytes { get; init; }

    /// <summary>Gets support classification per node: 0=None, 1=Fixed, 2=Pinned, 3=Roller, 4=Spring.</summary>
    public required int[] SupportTypes { get; init; }

    /// <summary>Gets ordered member identifiers matching <see cref="MemberFramesBytes"/>.</summary>
    public required string[] MemberIds { get; init; }

    /// <summary>Gets member type per member: 0=Frame, 1=Truss.</summary>
    public required int[] MemberTypes { get; init; }

    /// <summary>Gets index into <see cref="SectionProfiles"/> per member, or <c>-1</c> if unresolved.</summary>
    public required int[] MemberSectionIndices { get; init; }

    /// <summary>
    /// Gets packed <c>Float32</c> local frame vectors (15 floats per member):
    /// <c>[ix,iy,iz, jx,jy,jz, exX,exY,exZ, eyX,eyY,eyZ, ezX,ezY,ezZ]</c>.
    /// </summary>
    public required byte[] MemberFramesBytes { get; init; }

    /// <summary>Gets unique cross-section extrusion profiles referenced by members.</summary>
    public required CrossSectionProfileDto[] SectionProfiles { get; init; }

    /// <summary>Gets packed <c>Float32</c> deformed curve segments <c>[x0,y0,z0, x1,y1,z1]</c>.</summary>
    public required byte[] DeformedSegmentsBytes { get; init; }

    /// <summary>Gets packed <c>Float32</c> diagram triangle vertex positions <c>[x,y,z]</c>.</summary>
    public required byte[] DiagramTriPositionsBytes { get; init; }

    /// <summary>Gets packed <c>Float32</c> signed normalized intensities in <c>[-1, +1]</c> per diagram vertex.</summary>
    public required byte[] DiagramTriSignsBytes { get; init; }

    /// <summary>Gets packed <c>Float32</c> diagram perimeter/tick segments <c>[x0,y0,z0, x1,y1,z1]</c>.</summary>
    public required byte[] DiagramOutlineBytes { get; init; }

    /// <summary>Gets packed <c>Float32</c> signed normalized intensities per diagram outline vertex.</summary>
    public required byte[] DiagramOutlineSignsBytes { get; init; }

    /// <summary>Gets the legend summary for the active diagram, if any.</summary>
    public ViewportDiagramLegend? DiagramLegend { get; init; }

    /// <summary>
    /// Gets packed <c>Float32</c> reaction arrows (9 floats per supported reaction):
    /// <c>[nx,ny,nz, fxN,fyN,fzN, mxNm,myNm,mzNm]</c>.
    /// </summary>
    public required byte[] ReactionArrowsBytes { get; init; }

    /// <summary>Gets formatted reaction summary labels corresponding to <see cref="ReactionArrowsBytes"/>.</summary>
    public required string[] ReactionLabels { get; init; }

    /// <summary>
    /// Gets packed <c>Float32</c> load preview arrows (6 floats per arrow):
    /// <c>[tipX,tipY,tipZ, dirX,dirY,dirZ]</c> where <c>dir</c> includes world arrow vector.
    /// </summary>
    public required byte[] LoadArrowsBytes { get; init; }

    /// <summary>Gets whether plate/shell edge outlines are rendered.</summary>
    public bool ShowShellWireframe { get; init; } = true;

    /// <summary>Gets active scalar contour type rendered on plate/shell meshes.</summary>
    public ViewportShellContourKind ShellContourKind { get; init; } = ViewportShellContourKind.None;

    /// <summary>Gets ordered plate/shell identifiers corresponding to <see cref="ShellTriCounts"/>.</summary>
    public string[] ShellIds { get; init; } = [];

    /// <summary>Gets triangle count (1 for T3, 2 for Q4) emitted for each shell in <see cref="ShellIds"/>.</summary>
    public int[] ShellTriCounts { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> triangle vertex coordinates <c>[x,y,z]</c> for all plate/shell elements.</summary>
    public byte[] ShellTriPositionsBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> normalized contour scalars in <c>[0, 1]</c> (or <c>-1</c> when uncontoured) per shell triangle vertex.</summary>
    public byte[] ShellTriValuesBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> shell perimeter edge segments <c>[x0,y0,z0, x1,y1,z1]</c>.</summary>
    public byte[] ShellEdgesBytes { get; init; } = [];

    /// <summary>Gets legend metadata for active shell stress/moment contours, if any.</summary>
    public ViewportShellContourLegend? ShellContourLegend { get; init; }

    /// <summary>Gets legend metadata for active modal or buckling mode-shape visualization, if any.</summary>
    public ViewportModeLegend? ModeLegend { get; init; }

    /// <summary>Gets packed <c>Float32</c> undeformed joint coordinates <c>[x,y,z]</c> for mode animation.</summary>
    public byte[] ModeNodeBaseBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> scaled modal displacement vectors <c>[dx,dy,dz]</c> per joint.</summary>
    public byte[] ModeNodeDeltaBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> undeformed Hermite beam segments <c>[x0,y0,z0, x1,y1,z1]</c> for mode animation.</summary>
    public byte[] ModeSegmentBaseBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> scaled modal displacement deltas matching <see cref="ModeSegmentBaseBytes"/>.</summary>
    public byte[] ModeSegmentDeltaBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> undeformed shell triangle coordinates for mode animation.</summary>
    public byte[] ModeShellBaseBytes { get; init; } = [];

    /// <summary>Gets packed <c>Float32</c> scaled modal displacement deltas matching <see cref="ModeShellBaseBytes"/>.</summary>
    public byte[] ModeShellDeltaBytes { get; init; } = [];

    /// <summary>Gets whether member Unity Check (DCR) color coding is active.</summary>
    public bool ShowDesignDcrOverlay { get; init; }

    /// <summary>Gets packed <c>Float32</c> governing DCR per member (<c>-1</c> if not evaluated).</summary>
    public byte[] MemberDcrBytes { get; init; } = [];

    /// <summary>Gets legend metadata for active Unity Check (DCR) coloring, if any.</summary>
    public ViewportDcrLegend? DcrLegend { get; init; }

    /// <summary>
    /// Combines all packed <c>Float32</c> geometry buffers into a single contiguous <see cref="byte"/> buffer
    /// for zero-JSON Blazor WASM <c>Uint8Array</c> interop transfer alongside lightweight JSON metadata.
    /// </summary>
    public ViewportTransferPacket CreateTransferPacket()
    {
        byte[][] segments =
        [
            NodePositionsBytes,
            DeformedNodePositionsBytes,
            MemberFramesBytes,
            DeformedSegmentsBytes,
            DiagramTriPositionsBytes,
            DiagramTriSignsBytes,
            DiagramOutlineBytes,
            DiagramOutlineSignsBytes,
            ReactionArrowsBytes,
            LoadArrowsBytes,
            ShellTriPositionsBytes,
            ShellTriValuesBytes,
            ShellEdgesBytes,
            ModeNodeBaseBytes,
            ModeNodeDeltaBytes,
            ModeSegmentBaseBytes,
            ModeSegmentDeltaBytes,
            ModeShellBaseBytes,
            ModeShellDeltaBytes,
            MemberDcrBytes,
        ];

        int totalBytes = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            totalBytes += segments[i].Length;
        }

        byte[] packed = new byte[totalBytes];
        var slices = new ViewportBufferSlice[segments.Length];
        int byteCursor = 0;

        for (int i = 0; i < segments.Length; i++)
        {
            byte[] seg = segments[i];
            slices[i] = new ViewportBufferSlice(byteCursor / sizeof(float), seg.Length / sizeof(float));
            if (seg.Length > 0)
            {
                Buffer.BlockCopy(seg, 0, packed, byteCursor, seg.Length);
                byteCursor += seg.Length;
            }
        }

        var layout = new ViewportBufferLayout(
            slices[0], slices[1], slices[2], slices[3], slices[4],
            slices[5], slices[6], slices[7], slices[8], slices[9],
            slices[10], slices[11], slices[12], slices[13], slices[14],
            slices[15], slices[16], slices[17], slices[18], slices[19]);

        var meta = new ViewportSceneMetadata
        {
            Is2DLocked = Is2DLocked,
            HasResults = HasResults,
            ShowGrid = ShowGrid,
            SnapToGrid = SnapToGrid,
            GridSpacingMeters = GridSpacingMeters,
            ShowExtrudedSections = ShowExtrudedSections,
            ShowDeformedShape = ShowDeformedShape,
            ShowShellWireframe = ShowShellWireframe,
            ShellContourKind = ShellContourKind,
            ShowReactionArrows = ShowReactionArrows,
            ShowAppliedLoads = ShowAppliedLoads,
            ShowLabels = ShowLabels,
            AutoDeformedScale = AutoDeformedScale,
            EffectiveDeformedScale = EffectiveDeformedScale,
            MaxDisplacementMeters = MaxDisplacementMeters,
            LengthUnitSymbol = LengthUnitSymbol,
            LengthUnitScaleFromMeters = LengthUnitScaleFromMeters,
            ForceUnitSymbol = ForceUnitSymbol,
            ForceUnitScaleFromNewtons = ForceUnitScaleFromNewtons,
            MomentUnitSymbol = MomentUnitSymbol,
            MomentUnitScaleFromNewtonMeters = MomentUnitScaleFromNewtonMeters,
            BoundsMin = BoundsMin,
            BoundsMax = BoundsMax,
            Center = Center,
            DiagonalMeters = DiagonalMeters,
            NodeIds = NodeIds,
            SupportTypes = SupportTypes,
            MemberIds = MemberIds,
            MemberTypes = MemberTypes,
            MemberSectionIndices = MemberSectionIndices,
            SectionProfiles = SectionProfiles,
            DiagramLegend = DiagramLegend,
            ReactionLabels = ReactionLabels,
            ShellIds = ShellIds,
            ShellTriCounts = ShellTriCounts,
            ShellContourLegend = ShellContourLegend,
            ModeLegend = ModeLegend,
            ShowDesignDcrOverlay = ShowDesignDcrOverlay,
            DcrLegend = DcrLegend,
            Buffers = layout,
        };

        return new ViewportTransferPacket(meta, packed);
    }
}

/// <summary>
/// Offset and length (in <c>Float32</c> elements) of a geometry sub-buffer inside the packed byte array.
/// </summary>
public sealed record ViewportBufferSlice(int FloatOffset, int FloatCount);

/// <summary>
/// Sub-buffer offset table inside the packed <c>Float32</c> byte array transferred to Three.js.
/// </summary>
public sealed record ViewportBufferLayout(
    ViewportBufferSlice NodePositions,
    ViewportBufferSlice DeformedNodePositions,
    ViewportBufferSlice MemberFrames,
    ViewportBufferSlice DeformedSegments,
    ViewportBufferSlice DiagramTriPositions,
    ViewportBufferSlice DiagramTriSigns,
    ViewportBufferSlice DiagramOutline,
    ViewportBufferSlice DiagramOutlineSigns,
    ViewportBufferSlice ReactionArrows,
    ViewportBufferSlice LoadArrows,
    ViewportBufferSlice ShellTriPositions,
    ViewportBufferSlice ShellTriValues,
    ViewportBufferSlice ShellEdges,
    ViewportBufferSlice ModeNodeBase,
    ViewportBufferSlice ModeNodeDelta,
    ViewportBufferSlice ModeSegmentBase,
    ViewportBufferSlice ModeSegmentDelta,
    ViewportBufferSlice ModeShellBase,
    ViewportBufferSlice ModeShellDelta,
    ViewportBufferSlice MemberDcr);

/// <summary>
/// Lightweight JSON-serializable metadata paired with a single contiguous <see cref="byte"/> typed-array buffer.
/// </summary>
public sealed record ViewportSceneMetadata
{
    /// <inheritdoc cref="ViewportScenePayload.Is2DLocked" />
    public required bool Is2DLocked { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.HasResults" />
    public required bool HasResults { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowGrid" />
    public required bool ShowGrid { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.SnapToGrid" />
    public required bool SnapToGrid { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.GridSpacingMeters" />
    public required double GridSpacingMeters { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowExtrudedSections" />
    public required bool ShowExtrudedSections { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowDeformedShape" />
    public required bool ShowDeformedShape { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowReactionArrows" />
    public required bool ShowReactionArrows { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowAppliedLoads" />
    public required bool ShowAppliedLoads { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowLabels" />
    public required bool ShowLabels { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.AutoDeformedScale" />
    public required double AutoDeformedScale { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.EffectiveDeformedScale" />
    public required double EffectiveDeformedScale { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MaxDisplacementMeters" />
    public required double MaxDisplacementMeters { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.LengthUnitSymbol" />
    public required string LengthUnitSymbol { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.LengthUnitScaleFromMeters" />
    public required double LengthUnitScaleFromMeters { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ForceUnitSymbol" />
    public required string ForceUnitSymbol { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ForceUnitScaleFromNewtons" />
    public required double ForceUnitScaleFromNewtons { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MomentUnitSymbol" />
    public required string MomentUnitSymbol { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MomentUnitScaleFromNewtonMeters" />
    public required double MomentUnitScaleFromNewtonMeters { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.BoundsMin" />
    public required float[] BoundsMin { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.BoundsMax" />
    public required float[] BoundsMax { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.Center" />
    public required float[] Center { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.DiagonalMeters" />
    public required double DiagonalMeters { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.NodeIds" />
    public required string[] NodeIds { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.SupportTypes" />
    public required int[] SupportTypes { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MemberIds" />
    public required string[] MemberIds { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MemberTypes" />
    public required int[] MemberTypes { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.MemberSectionIndices" />
    public required int[] MemberSectionIndices { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.SectionProfiles" />
    public required CrossSectionProfileDto[] SectionProfiles { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.DiagramLegend" />
    public ViewportDiagramLegend? DiagramLegend { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ReactionLabels" />
    public required string[] ReactionLabels { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowShellWireframe" />
    public bool ShowShellWireframe { get; init; } = true;

    /// <inheritdoc cref="ViewportScenePayload.ShellContourKind" />
    public ViewportShellContourKind ShellContourKind { get; init; } = ViewportShellContourKind.None;

    /// <inheritdoc cref="ViewportScenePayload.ShellIds" />
    public string[] ShellIds { get; init; } = [];

    /// <inheritdoc cref="ViewportScenePayload.ShellTriCounts" />
    public int[] ShellTriCounts { get; init; } = [];

    /// <inheritdoc cref="ViewportScenePayload.ShellContourLegend" />
    public ViewportShellContourLegend? ShellContourLegend { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ModeLegend" />
    public ViewportModeLegend? ModeLegend { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.ShowDesignDcrOverlay" />
    public bool ShowDesignDcrOverlay { get; init; }

    /// <inheritdoc cref="ViewportScenePayload.DcrLegend" />
    public ViewportDcrLegend? DcrLegend { get; init; }

    /// <summary>Gets the buffer offset table inside the packed <c>Float32</c> byte array.</summary>
    public required ViewportBufferLayout Buffers { get; init; }
}

/// <summary>
/// Pairs lightweight JSON metadata with a single contiguous <c>Float32</c> <see cref="byte"/> buffer.
/// </summary>
public sealed record ViewportTransferPacket(
    ViewportSceneMetadata Metadata,
    byte[] PackedFloatBytes);
