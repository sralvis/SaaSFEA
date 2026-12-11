using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Specifies how rectangular cells are split into 3-node triangles when auto-meshing with
/// <see cref="ShellElementType.DktTriangle3"/>.
/// </summary>
public enum TriangleSplitPattern
{
    /// <summary>Alternates diagonal orientation in a checkerboard pattern to eliminate directional bias.</summary>
    Alternating = 0,

    /// <summary>Splits each cell along the bottom-left to top-right diagonal (0-2).</summary>
    PositiveDiagonal = 1,

    /// <summary>Splits each cell along the bottom-right to top-left diagonal (1-3).</summary>
    NegativeDiagonal = 2,

    /// <summary>Inserts a cell-center node and creates 4 symmetric triangles per rectangular cell.</summary>
    UnionJack = 3,
}

/// <summary>
/// Contains the resulting <see cref="StructuralModel"/> and topological IDs produced by
/// <see cref="RectangularShellMesher"/>.
/// </summary>
public sealed class RectangularMeshResult
{
    /// <summary>Gets the updated structural model containing all generated nodes and shell elements.</summary>
    public StructuralModel Model { get; }

    /// <summary>
    /// Gets the 2D grid of generated (or reused) node IDs indexed as <c>[iu, iv]</c>
    /// for <c>0 &lt;= iu &lt;= DivisionsU</c> and <c>0 &lt;= iv &lt;= DivisionsV</c>.
    /// </summary>
    public string[,] NodeGrid { get; }

    /// <summary>Gets the ordered list of all generated shell element IDs.</summary>
    public IReadOnlyList<string> ShellIds { get; }

    /// <summary>Gets the node IDs along the <c>v = 0</c> boundary edge.</summary>
    public IReadOnlyList<string> BottomEdgeNodeIds { get; }

    /// <summary>Gets the node IDs along the <c>v = DivisionsV</c> boundary edge.</summary>
    public IReadOnlyList<string> TopEdgeNodeIds { get; }

    /// <summary>Gets the node IDs along the <c>u = 0</c> boundary edge.</summary>
    public IReadOnlyList<string> LeftEdgeNodeIds { get; }

    /// <summary>Gets the node IDs along the <c>u = DivisionsU</c> boundary edge.</summary>
    public IReadOnlyList<string> RightEdgeNodeIds { get; }

    /// <summary>Gets all unique perimeter node IDs around the 4 boundary edges.</summary>
    public IReadOnlyList<string> PerimeterNodeIds { get; }

    /// <summary>
    /// Initializes a new <see cref="RectangularMeshResult"/>.
    /// </summary>
    public RectangularMeshResult(
        StructuralModel model,
        string[,] nodeGrid,
        IReadOnlyList<string> shellIds,
        IReadOnlyList<string> bottomEdgeNodeIds,
        IReadOnlyList<string> topEdgeNodeIds,
        IReadOnlyList<string> leftEdgeNodeIds,
        IReadOnlyList<string> rightEdgeNodeIds,
        IReadOnlyList<string> perimeterNodeIds)
    {
        Model = model;
        NodeGrid = nodeGrid;
        ShellIds = shellIds;
        BottomEdgeNodeIds = bottomEdgeNodeIds;
        TopEdgeNodeIds = topEdgeNodeIds;
        LeftEdgeNodeIds = leftEdgeNodeIds;
        RightEdgeNodeIds = rightEdgeNodeIds;
        PerimeterNodeIds = perimeterNodeIds;
    }
}

/// <summary>
/// Auto-mesher for rectangular slabs, walls, and arbitrary 3D rectangular panels using
/// 4-node Mindlin-Reissner (<see cref="ShellElementType.MindlinQuad4"/>),
/// 4-node DKQ (<see cref="ShellElementType.DkqQuad4"/>), or
/// 3-node DKT (<see cref="ShellElementType.DktTriangle3"/>) shell elements, with automatic
/// coincident-node stitching into an existing <see cref="StructuralModel"/>.
/// </summary>
public static class RectangularShellMesher
{
    /// <summary>
    /// Meshes a horizontal rectangular slab in the global <c>X-Z</c> plane at elevation <paramref name="elevationY"/>
    /// (with local normal pointing along global <c>+Y</c>) or in the global <c>X-Y</c> plane via
    /// <see cref="MeshHorizontalSlabXY"/>.
    /// </summary>
    public static RectangularMeshResult MeshHorizontalSlabXZ(
        StructuralModel baseModel,
        Length originX,
        Length originZ,
        Length elevationY,
        Length spanX,
        Length spanZ,
        int divisionsX,
        int divisionsZ,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        TriangleSplitPattern trianglePattern = TriangleSplitPattern.Alternating,
        string idPrefix = "SLAB",
        double mergeToleranceMeters = 1e-6)
    {
        GeometryGuard.EnsurePositive(spanX);
        GeometryGuard.EnsurePositive(spanZ);

        // u = +X, v = -Z so u x v = +Y (upward local normal)
        // Start at (originX, elevationY, originZ + spanZ) or keep u = +Z, v = +X -> u x v = +Y
        // Using origin = (originX, elevationY, originZ), u = (+spanX, 0, 0), v = (0, 0, -spanZ) has u x v = +Y,
        // or origin = (originX, elevationY, originZ), u = (0, 0, +spanZ), v = (+spanX, 0, 0) has u x v = +Y.
        // To keep u aligned with +X and v aligned with +Z (with +Y normal, order nodes CCW looking from +Y):
        // Note: (+X) x (+Z) = -Y, so for +Y normal we map grid u -> +X, v -> +Z and wind CCW in +Y (or use u=+X, v=+Z with -Y normal).
        // Even cleaner: define u = (spanX, 0, 0), v = (0, 0, spanZ) from (originX, elevationY, originZ) and wind corners
        // (0,0)->(0,1)->(1,1)->(1,0) so normal = (+Z) x (+X) = +Y! Let's use MeshPanel with u=(0,0,spanZ) or explicit orientation.
        return MeshPanel(
            baseModel,
            origin: (originX.Meters, elevationY.Meters, originZ.Meters + spanZ.Meters),
            axisU: (spanX.Meters, 0.0, 0.0),
            axisV: (0.0, 0.0, -spanZ.Meters),
            divisionsU: divisionsX,
            divisionsV: divisionsZ,
            materialId: materialId,
            thickness: thickness,
            elementType: elementType,
            behavior: behavior,
            trianglePattern: trianglePattern,
            idPrefix: idPrefix,
            mergeToleranceMeters: mergeToleranceMeters);
    }

    /// <summary>
    /// Meshes a horizontal rectangular plate/slab in the global <c>X-Y</c> plane at elevation <paramref name="elevationZ"/>
    /// with local <c>+X</c> along global <c>+X</c>, local <c>+Y</c> along global <c>+Y</c>, and local normal along global <c>+Z</c>.
    /// </summary>
    public static RectangularMeshResult MeshHorizontalSlabXY(
        StructuralModel baseModel,
        Length originX,
        Length originY,
        Length elevationZ,
        Length spanX,
        Length spanY,
        int divisionsX,
        int divisionsY,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        TriangleSplitPattern trianglePattern = TriangleSplitPattern.Alternating,
        string idPrefix = "PLATE",
        double mergeToleranceMeters = 1e-6)
    {
        GeometryGuard.EnsurePositive(spanX);
        GeometryGuard.EnsurePositive(spanY);

        return MeshPanel(
            baseModel,
            origin: (originX.Meters, originY.Meters, elevationZ.Meters),
            axisU: (spanX.Meters, 0.0, 0.0),
            axisV: (0.0, spanY.Meters, 0.0),
            divisionsU: divisionsX,
            divisionsV: divisionsY,
            materialId: materialId,
            thickness: thickness,
            elementType: elementType,
            behavior: behavior,
            trianglePattern: trianglePattern,
            idPrefix: idPrefix,
            mergeToleranceMeters: mergeToleranceMeters);
    }

    /// <summary>
    /// Meshes a vertical rectangular shear wall in the global <c>X-Y</c> plane (spanning along <c>+X</c> and height along <c>+Y</c>,
    /// with local normal along global <c>+Z</c>) at coordinate <paramref name="planeZ"/>.
    /// </summary>
    public static RectangularMeshResult MeshVerticalWallXY(
        StructuralModel baseModel,
        Length originX,
        Length baseElevationY,
        Length planeZ,
        Length widthX,
        Length heightY,
        int divisionsX,
        int divisionsY,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        TriangleSplitPattern trianglePattern = TriangleSplitPattern.Alternating,
        string idPrefix = "WALL",
        double mergeToleranceMeters = 1e-6)
    {
        GeometryGuard.EnsurePositive(widthX);
        GeometryGuard.EnsurePositive(heightY);

        return MeshPanel(
            baseModel,
            origin: (originX.Meters, baseElevationY.Meters, planeZ.Meters),
            axisU: (widthX.Meters, 0.0, 0.0),
            axisV: (0.0, heightY.Meters, 0.0),
            divisionsU: divisionsX,
            divisionsV: divisionsY,
            materialId: materialId,
            thickness: thickness,
            elementType: elementType,
            behavior: behavior,
            trianglePattern: trianglePattern,
            idPrefix: idPrefix,
            mergeToleranceMeters: mergeToleranceMeters);
    }

    /// <summary>
    /// Meshes a vertical rectangular shear wall in the global <c>Y-Z</c> plane (spanning along <c>+Z</c> and height along <c>+Y</c>,
    /// with local normal along global <c>-X</c>) at coordinate <paramref name="planeX"/>.
    /// </summary>
    public static RectangularMeshResult MeshVerticalWallYZ(
        StructuralModel baseModel,
        Length planeX,
        Length baseElevationY,
        Length originZ,
        Length widthZ,
        Length heightY,
        int divisionsZ,
        int divisionsY,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        TriangleSplitPattern trianglePattern = TriangleSplitPattern.Alternating,
        string idPrefix = "WALL",
        double mergeToleranceMeters = 1e-6)
    {
        GeometryGuard.EnsurePositive(widthZ);
        GeometryGuard.EnsurePositive(heightY);

        return MeshPanel(
            baseModel,
            origin: (planeX.Meters, baseElevationY.Meters, originZ.Meters),
            axisU: (0.0, 0.0, widthZ.Meters),
            axisV: (0.0, heightY.Meters, 0.0),
            divisionsU: divisionsZ,
            divisionsV: divisionsY,
            materialId: materialId,
            thickness: thickness,
            elementType: elementType,
            behavior: behavior,
            trianglePattern: trianglePattern,
            idPrefix: idPrefix,
            mergeToleranceMeters: mergeToleranceMeters);
    }

    /// <summary>
    /// Meshes an arbitrary 3D rectangular or parallelogram panel defined by <paramref name="origin"/>
    /// and two non-collinear span vectors <paramref name="axisU"/> and <paramref name="axisV"/> (in meters).
    /// Coincident nodes already present in <paramref name="baseModel"/> within <paramref name="mergeToleranceMeters"/>
    /// are automatically reused to stitch adjacent slabs and walls.
    /// </summary>
    public static RectangularMeshResult MeshPanel(
        StructuralModel baseModel,
        (double X, double Y, double Z) origin,
        (double X, double Y, double Z) axisU,
        (double X, double Y, double Z) axisV,
        int divisionsU,
        int divisionsV,
        string materialId,
        Length thickness,
        ShellElementType elementType = ShellElementType.MindlinQuad4,
        ShellBehavior behavior = ShellBehavior.Shell,
        TriangleSplitPattern trianglePattern = TriangleSplitPattern.Alternating,
        string idPrefix = "SH",
        double mergeToleranceMeters = 1e-6)
    {
        ArgumentNullException.ThrowIfNull(baseModel);
        if (divisionsU < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(divisionsU), divisionsU, "DivisionsU must be >= 1.");
        }

        if (divisionsV < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(divisionsV), divisionsV, "DivisionsV must be >= 1.");
        }

        if (string.IsNullOrWhiteSpace(idPrefix))
        {
            throw new ArgumentException("ID prefix cannot be null or whitespace.", nameof(idPrefix));
        }

        GeometryGuard.EnsureValidCoordinates(origin.X, origin.Y, origin.Z);
        GeometryGuard.EnsureValidCoordinates(axisU.X, axisU.Y, axisU.Z);
        GeometryGuard.EnsureValidCoordinates(axisV.X, axisV.Y, axisV.Z);
        GeometryGuard.EnsurePositive(thickness);
        GeometryGuard.EnsureNonNegative(mergeToleranceMeters);

        double cx = (axisU.Y * axisV.Z) - (axisU.Z * axisV.Y);
        double cy = (axisU.Z * axisV.X) - (axisU.X * axisV.Z);
        double cz = (axisU.X * axisV.Y) - (axisU.Y * axisV.X);
        if (Math.Sqrt((cx * cx) + (cy * cy) + (cz * cz)) <= 1e-12)
        {
            throw new ArgumentException("Span vectors axisU and axisV must be non-collinear and non-zero.");
        }

        var model = baseModel;
        double tolSq = mergeToleranceMeters * mergeToleranceMeters;
        var existingNodes = model.Nodes.Values.ToList();

        var nodeGrid = new string[divisionsU + 1, divisionsV + 1];
        int nextNodeNumber = 1;

        string GetOrCreateNode(double x, double y, double z)
        {
            if (mergeToleranceMeters > 0.0)
            {
                for (int k = 0; k < existingNodes.Count; k++)
                {
                    StructuralNode en = existingNodes[k];
                    double dx = en.X.Meters - x;
                    double dy = en.Y.Meters - y;
                    double dz = en.Z.Meters - z;
                    if (((dx * dx) + (dy * dy) + (dz * dz)) <= tolSq)
                    {
                        return en.Id;
                    }
                }
            }

            string candidateId;
            do
            {
                candidateId = $"{idPrefix}_N{nextNodeNumber++}";
            }
            while (model.Nodes.ContainsKey(candidateId));

            var node = new StructuralNode(candidateId, Length.FromMeters(x), Length.FromMeters(y), Length.FromMeters(z));
            model = model.WithNode(node);
            existingNodes.Add(node);
            return candidateId;
        }

        for (int iv = 0; iv <= divisionsV; iv++)
        {
            double tv = (double)iv / divisionsV;
            for (int iu = 0; iu <= divisionsU; iu++)
            {
                double tu = (double)iu / divisionsU;
                double x = origin.X + (tu * axisU.X) + (tv * axisV.X);
                double y = origin.Y + (tu * axisU.Y) + (tv * axisV.Y);
                double z = origin.Z + (tu * axisU.Z) + (tv * axisV.Z);
                nodeGrid[iu, iv] = GetOrCreateNode(x, y, z);
            }
        }

        var shellIds = new List<string>();
        int nextShellNumber = 1;

        string NextShellId()
        {
            string id;
            do
            {
                id = $"{idPrefix}_E{nextShellNumber++}";
            }
            while (model.Shells.ContainsKey(id));
            return id;
        }

        for (int iv = 0; iv < divisionsV; iv++)
        {
            for (int iu = 0; iu < divisionsU; iu++)
            {
                string n0 = nodeGrid[iu, iv];
                string n1 = nodeGrid[iu + 1, iv];
                string n2 = nodeGrid[iu + 1, iv + 1];
                string n3 = nodeGrid[iu, iv + 1];

                if (elementType != ShellElementType.DktTriangle3)
                {
                    string sid = NextShellId();
                    model = model.WithShell(ShellElement.CreateQuad4(
                        sid, n0, n1, n2, n3, materialId, thickness, elementType, behavior));
                    shellIds.Add(sid);
                }
                else if (trianglePattern == TriangleSplitPattern.UnionJack)
                {
                    double tu = (iu + 0.5) / divisionsU;
                    double tv = (iv + 0.5) / divisionsV;
                    double cxm = origin.X + (tu * axisU.X) + (tv * axisV.X);
                    double cym = origin.Y + (tu * axisU.Y) + (tv * axisV.Y);
                    double czm = origin.Z + (tu * axisU.Z) + (tv * axisV.Z);
                    string nc = GetOrCreateNode(cxm, cym, czm);

                    string s1 = NextShellId();
                    model = model.WithShell(ShellElement.CreateTriangle3(s1, n0, n1, nc, materialId, thickness, behavior));
                    shellIds.Add(s1);

                    string s2 = NextShellId();
                    model = model.WithShell(ShellElement.CreateTriangle3(s2, n1, n2, nc, materialId, thickness, behavior));
                    shellIds.Add(s2);

                    string s3 = NextShellId();
                    model = model.WithShell(ShellElement.CreateTriangle3(s3, n2, n3, nc, materialId, thickness, behavior));
                    shellIds.Add(s3);

                    string s4 = NextShellId();
                    model = model.WithShell(ShellElement.CreateTriangle3(s4, n3, n0, nc, materialId, thickness, behavior));
                    shellIds.Add(s4);
                }
                else
                {
                    bool usePositive = trianglePattern switch
                    {
                        TriangleSplitPattern.PositiveDiagonal => true,
                        TriangleSplitPattern.NegativeDiagonal => false,
                        TriangleSplitPattern.Alternating => ((iu + iv) & 1) == 0,
                        _ => true,
                    };

                    if (usePositive)
                    {
                        string s1 = NextShellId();
                        model = model.WithShell(ShellElement.CreateTriangle3(s1, n0, n1, n2, materialId, thickness, behavior));
                        shellIds.Add(s1);

                        string s2 = NextShellId();
                        model = model.WithShell(ShellElement.CreateTriangle3(s2, n0, n2, n3, materialId, thickness, behavior));
                        shellIds.Add(s2);
                    }
                    else
                    {
                        string s1 = NextShellId();
                        model = model.WithShell(ShellElement.CreateTriangle3(s1, n0, n1, n3, materialId, thickness, behavior));
                        shellIds.Add(s1);

                        string s2 = NextShellId();
                        model = model.WithShell(ShellElement.CreateTriangle3(s2, n1, n2, n3, materialId, thickness, behavior));
                        shellIds.Add(s2);
                    }
                }
            }
        }

        var bottom = new string[divisionsU + 1];
        var top = new string[divisionsU + 1];
        for (int iu = 0; iu <= divisionsU; iu++)
        {
            bottom[iu] = nodeGrid[iu, 0];
            top[iu] = nodeGrid[iu, divisionsV];
        }

        var left = new string[divisionsV + 1];
        var right = new string[divisionsV + 1];
        for (int iv = 0; iv <= divisionsV; iv++)
        {
            left[iv] = nodeGrid[0, iv];
            right[iv] = nodeGrid[divisionsU, iv];
        }

        var perimeter = new List<string>((2 * divisionsU) + (2 * divisionsV));
        var perimSet = new HashSet<string>(StringComparer.Ordinal);
        void AddRangeUnique(string[] arr)
        {
            foreach (string id in arr)
            {
                if (perimSet.Add(id))
                {
                    perimeter.Add(id);
                }
            }
        }

        AddRangeUnique(bottom);
        AddRangeUnique(right);
        AddRangeUnique(top);
        AddRangeUnique(left);

        return new RectangularMeshResult(model, nodeGrid, shellIds, bottom, top, left, right, perimeter);
    }
}
