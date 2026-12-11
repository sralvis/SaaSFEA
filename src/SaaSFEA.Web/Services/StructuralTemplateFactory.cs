using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Identifies the built-in quick-start structural template wizards.
/// </summary>
public enum StructuralTemplateKind
{
    /// <summary>Continuous or simply supported 2D steel beam in the X-Y plane.</summary>
    Beam2D = 0,

    /// <summary>2D pitched or parallel-chord Pratt/Warren truss in the X-Y plane.</summary>
    Truss2D = 1,

    /// <summary>2D rigid moment portal frame in the X-Y plane.</summary>
    PortalFrame2D = 2,

    /// <summary>3D multi-bay, multi-story steel space frame.</summary>
    SpaceFrame3D = 3,

    /// <summary>3D meshed rectangular reinforced-concrete slab with perimeter supports and area pressure loads.</summary>
    PlateSlab3D = 4,
}

/// <summary>
/// Configurable engineering parameters for generating a quick structural template in canonical SI units.
/// </summary>
public sealed record StructuralTemplateParameters
{
    /// <summary>Gets the template kind.</summary>
    public StructuralTemplateKind Kind { get; init; } = StructuralTemplateKind.Beam2D;

    /// <summary>Gets the number of spans or bays along global X (&gt;= 1).</summary>
    public int BaysX { get; init; } = 2;

    /// <summary>Gets the number of bays along global Z for 3D space frames (&gt;= 1).</summary>
    public int BaysZ { get; init; } = 1;

    /// <summary>Gets the number of stories along global Y for frames (&gt;= 1).</summary>
    public int StoriesY { get; init; } = 1;

    /// <summary>Gets the bay/span length along X.</summary>
    public Length SpanLength { get; init; } = Length.FromFeet(24.0);

    /// <summary>Gets the bay length along Z for 3D space frames.</summary>
    public Length BayWidthZ { get; init; } = Length.FromFeet(20.0);

    /// <summary>Gets the story or truss depth height along Y.</summary>
    public Length Height { get; init; } = Length.FromFeet(14.0);

    /// <summary>Gets the gravity uniform dead load magnitude (positive downward).</summary>
    public DistributedLoad DeadUniformLoad { get; init; } = DistributedLoad.FromKipsPerFoot(1.2);

    /// <summary>Gets the gravity uniform live load magnitude (positive downward).</summary>
    public DistributedLoad LiveUniformLoad { get; init; } = DistributedLoad.FromKipsPerFoot(1.8);

    /// <summary>Gets the lateral wind load force applied at the roof/eave level along +X.</summary>
    public Force LateralWindForce { get; init; } = Force.FromKips(8.0);

    /// <summary>Gets the nodal vertical point load magnitude for trusses (positive downward).</summary>
    public Force TrussNodalLoad { get; init; } = Force.FromKips(12.0);

    /// <summary>Gets whether frame column bases or plate slab perimeter edges are fully fixed (true) or pinned (false).</summary>
    public bool FixedBase { get; init; } = true;

    /// <summary>Gets the uniform shell thickness for plate/shell templates.</summary>
    public Length ShellThickness { get; init; } = Length.FromInches(8.0);

    /// <summary>Gets the mesh divisions along global X for plate/shell templates.</summary>
    public int MeshDivisionsX { get; init; } = 6;

    /// <summary>Gets the mesh divisions along global Z for plate/shell templates.</summary>
    public int MeshDivisionsZ { get; init; } = 4;

    /// <summary>Gets the uniform dead surface pressure magnitude for plate/shell templates (positive downward).</summary>
    public Stress SurfaceDeadPressure { get; init; } = Stress.FromPsf(85.0);

    /// <summary>Gets the uniform live surface pressure magnitude for plate/shell templates (positive downward).</summary>
    public Stress SurfaceLivePressure { get; init; } = Stress.FromPsf(50.0);

    /// <summary>Gets the preferred display unit preset for the generated model.</summary>
    public UnitPreset UnitPreset { get; init; } = UnitPreset.KipFt;
}

/// <summary>
/// Generates ready-to-solve canonical <see cref="StructuralModel"/> templates with realistic steel sections,
/// materials, boundary conditions, primary load cases, and ASCE 7-22 combinations.
/// </summary>
public static class StructuralTemplateFactory
{
    /// <summary>
    /// Creates a blank structural model configured for <paramref name="unitPreset"/> and <paramref name="dimension"/>.
    /// </summary>
    public static WorkspaceSnapshot CreateBlank(
        UnitPreset unitPreset = UnitPreset.KipFt,
        AnalysisDimension dimension = AnalysisDimension.PlaneXY2D,
        string title = "Untitled Structural Model")
    {
        StructuralModel model = StructuralModel.Empty with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = title,
                DisplayUnitPreset = unitPreset,
            },
        };

        return new WorkspaceSnapshot(model, dimension);
    }

    /// <summary>
    /// Builds a complete, validated structural model from <paramref name="parameters"/>.
    /// </summary>
    public static WorkspaceSnapshot CreateFromTemplate(StructuralTemplateParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        GeometryGuard.EnsurePositive(parameters.SpanLength, nameof(parameters.SpanLength));
        GeometryGuard.EnsurePositive(parameters.Height, nameof(parameters.Height));
        GeometryGuard.EnsurePositive(parameters.BayWidthZ, nameof(parameters.BayWidthZ));

        int baysX = Math.Clamp(parameters.BaysX, 1, 12);
        int baysZ = Math.Clamp(parameters.BaysZ, 1, 8);
        int stories = Math.Clamp(parameters.StoriesY, 1, 10);

        return parameters.Kind switch
        {
            StructuralTemplateKind.Beam2D => BuildBeam2D(parameters, baysX),
            StructuralTemplateKind.Truss2D => BuildTruss2D(parameters, Math.Max(2, baysX)),
            StructuralTemplateKind.PortalFrame2D => BuildPortalFrame2D(parameters, baysX, stories),
            StructuralTemplateKind.SpaceFrame3D => BuildSpaceFrame3D(parameters, baysX, baysZ, stories),
            StructuralTemplateKind.PlateSlab3D => BuildPlateSlab3D(parameters),
            _ => throw new ArgumentOutOfRangeException(nameof(parameters.Kind), parameters.Kind, "Unsupported template kind."),
        };
    }

    private static WorkspaceSnapshot BuildBeam2D(StructuralTemplateParameters p, int spans)
    {
        Material steel = MaterialPresets.SteelA992("MAT-A992");
        CrossSection beamSec = CreateW18X50("SEC-W18X50");

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(beamSec)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0));

        for (int i = 0; i <= spans; i++)
        {
            string nid = $"N{i + 1}";
            model = model.WithNode(new StructuralNode(nid, p.SpanLength * i, Length.Zero, Length.Zero));

            NodalSupport support = i == 0
                ? NodalSupport.Pinned($"SUP-{nid}", nid)
                : NodalSupport.RollerY($"SUP-{nid}", nid);
            model = model.WithSupport(support);
        }

        double wDead = Math.Abs(p.DeadUniformLoad.NewtonsPerMeter);
        double wLive = Math.Abs(p.LiveUniformLoad.NewtonsPerMeter);

        for (int i = 0; i < spans; i++)
        {
            string mid = $"B{i + 1}";
            model = model.WithMember(new FrameMember(mid, $"N{i + 1}", $"N{i + 2}", steel.Id, beamSec.Id)
            {
                Label = $"Span {i + 1}",
            });

            if (wDead > 0.0)
            {
                model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                    $"DL-{mid}", "DL", mid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wDead)));
            }

            if (wLive > 0.0)
            {
                model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                    $"LL-{mid}", "LL", mid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wLive)));
            }
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true) with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"{spans}-Span 2D Steel Beam",
                Description = "Generated via 2D Beam Quick Wizard (ASTM A992, W18x50).",
                DisplayUnitPreset = p.UnitPreset,
            },
        };

        return new WorkspaceSnapshot(model, AnalysisDimension.PlaneXY2D);
    }

    private static WorkspaceSnapshot BuildTruss2D(StructuralTemplateParameters p, int panels)
    {
        // Enforce even panel count >= 2 for symmetric Pratt truss layout
        if (panels % 2 != 0)
        {
            panels++;
        }

        Material steel = MaterialPresets.SteelA992("MAT-A992");
        CrossSection chordSec = CrossSection.CreateTube(
            "SEC-HSS6X6", "HSS6X6X3/8",
            Length.FromInches(6.0), Length.FromInches(6.0), Length.FromInches(0.349));
        CrossSection webSec = CrossSection.CreateTube(
            "SEC-HSS4X4", "HSS4X4X1/4",
            Length.FromInches(4.0), Length.FromInches(4.0), Length.FromInches(0.233));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(chordSec)
            .WithCrossSection(webSec)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Roof Live", LoadCaseCategory.RoofLive, selfWeightFactor: 0.0));

        Length panelWidth = p.SpanLength / panels;
        for (int i = 0; i <= panels; i++)
        {
            Length x = panelWidth * i;
            model = model.WithNode(new StructuralNode($"NB{i + 1}", x, Length.Zero, Length.Zero));
            model = model.WithNode(new StructuralNode($"NT{i + 1}", x, p.Height, Length.Zero));
        }

        model = model
            .WithSupport(NodalSupport.Pinned("SUP-L", "NB1"))
            .WithSupport(NodalSupport.RollerY("SUP-R", $"NB{panels + 1}"));

        int mIdx = 1;
        for (int i = 0; i < panels; i++)
        {
            model = model.WithMember(new FrameMember($"M{mIdx++}", $"NB{i + 1}", $"NB{i + 2}", steel.Id, chordSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                Label = "Bottom Chord",
            });
            model = model.WithMember(new FrameMember($"M{mIdx++}", $"NT{i + 1}", $"NT{i + 2}", steel.Id, chordSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                Label = "Top Chord",
            });
        }

        for (int i = 0; i <= panels; i++)
        {
            model = model.WithMember(new FrameMember($"M{mIdx++}", $"NB{i + 1}", $"NT{i + 1}", steel.Id, webSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                Label = "Vertical",
            });
        }

        int mid = panels / 2;
        for (int i = 0; i < panels; i++)
        {
            // Symmetric Pratt diagonals sloping down toward center
            string nStart = i < mid ? $"NT{i + 1}" : $"NB{i + 1}";
            string nEnd = i < mid ? $"NB{i + 2}" : $"NT{i + 2}";
            model = model.WithMember(new FrameMember($"M{mIdx++}", nStart, nEnd, steel.Id, webSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                Label = "Diagonal",
            });
        }

        double pLive = Math.Abs(p.TrussNodalLoad.Newtons);
        if (pLive > 0.0)
        {
            for (int i = 1; i < panels; i++)
            {
                model = model.WithNodalLoad(new NodalLoad(
                    $"NL-{i}", "LL", $"NT{i + 1}", fy: Force.FromNewtons(-pLive)));
            }
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true) with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"{panels}-Panel 2D Pratt Truss",
                Description = "Generated via 2D Truss Quick Wizard (ASTM A992, HSS Tube Sections).",
                DisplayUnitPreset = p.UnitPreset,
            },
        };

        return new WorkspaceSnapshot(model, AnalysisDimension.PlaneXY2D);
    }

    private static WorkspaceSnapshot BuildPortalFrame2D(StructuralTemplateParameters p, int bays, int stories)
    {
        Material steel = MaterialPresets.SteelA992("MAT-A992");
        CrossSection colSec = CreateW14X68("SEC-W14X68");
        CrossSection beamSec = CreateW18X50("SEC-W18X50");

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0))
            .WithLoadCase(new LoadCase("WL", "Wind +X", LoadCaseCategory.Wind, selfWeightFactor: 0.0));

        string NodeId(int ix, int iy) => $"N_{ix}_{iy}";

        for (int iy = 0; iy <= stories; iy++)
        {
            for (int ix = 0; ix <= bays; ix++)
            {
                string nid = NodeId(ix, iy);
                model = model.WithNode(new StructuralNode(nid, p.SpanLength * ix, p.Height * iy, Length.Zero));

                if (iy == 0)
                {
                    NodalSupport sup = p.FixedBase
                        ? NodalSupport.Fixed($"SUP-{nid}", nid)
                        : NodalSupport.Pinned($"SUP-{nid}", nid);
                    model = model.WithSupport(sup);
                }
            }
        }

        double wDead = Math.Abs(p.DeadUniformLoad.NewtonsPerMeter);
        double wLive = Math.Abs(p.LiveUniformLoad.NewtonsPerMeter);
        double wWind = Math.Abs(p.LateralWindForce.Newtons);

        int colIdx = 1;
        int beamIdx = 1;
        for (int iy = 0; iy < stories; iy++)
        {
            for (int ix = 0; ix <= bays; ix++)
            {
                model = model.WithMember(new FrameMember(
                    $"C{colIdx++}", NodeId(ix, iy), NodeId(ix, iy + 1), steel.Id, colSec.Id)
                {
                    Label = $"Column L{iy + 1}",
                });
            }

            for (int ix = 0; ix < bays; ix++)
            {
                string bid = $"G{beamIdx++}";
                model = model.WithMember(new FrameMember(
                    bid, NodeId(ix, iy + 1), NodeId(ix + 1, iy + 1), steel.Id, beamSec.Id)
                {
                    Label = $"Girder L{iy + 1}",
                });

                if (wDead > 0.0)
                {
                    model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                        $"DL-{bid}", "DL", bid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wDead)));
                }

                if (wLive > 0.0)
                {
                    model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                        $"LL-{bid}", "LL", bid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wLive)));
                }
            }

            if (wWind > 0.0)
            {
                model = model.WithNodalLoad(new NodalLoad(
                    $"WL-L{iy + 1}", "WL", NodeId(0, iy + 1), fx: Force.FromNewtons(wWind)));
            }
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true) with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"{bays}-Bay {stories}-Story 2D Portal Frame",
                Description = "Generated via 2D Portal Frame Quick Wizard (ASTM A992, Moment Frame).",
                DisplayUnitPreset = p.UnitPreset,
            },
        };

        return new WorkspaceSnapshot(model, AnalysisDimension.PlaneXY2D);
    }

    private static WorkspaceSnapshot BuildSpaceFrame3D(StructuralTemplateParameters p, int baysX, int baysZ, int stories)
    {
        Material steel = MaterialPresets.SteelA992("MAT-A992");
        CrossSection colSec = CreateW14X68("SEC-W14X68");
        CrossSection beamSec = CreateW18X50("SEC-W18X50");

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0))
            .WithLoadCase(new LoadCase("WX", "Wind +X", LoadCaseCategory.Wind, selfWeightFactor: 0.0));

        string NodeId(int ix, int iy, int iz) => $"N_{ix}_{iy}_{iz}";

        for (int iy = 0; iy <= stories; iy++)
        {
            for (int ix = 0; ix <= baysX; ix++)
            {
                for (int iz = 0; iz <= baysZ; iz++)
                {
                    string nid = NodeId(ix, iy, iz);
                    model = model.WithNode(new StructuralNode(
                        nid, p.SpanLength * ix, p.Height * iy, p.BayWidthZ * iz));

                    if (iy == 0)
                    {
                        NodalSupport sup = p.FixedBase
                            ? NodalSupport.Fixed($"SUP-{nid}", nid)
                            : NodalSupport.Pinned($"SUP-{nid}", nid);
                        model = model.WithSupport(sup);
                    }
                }
            }
        }

        double wDead = Math.Abs(p.DeadUniformLoad.NewtonsPerMeter);
        double wLive = Math.Abs(p.LiveUniformLoad.NewtonsPerMeter);
        double wWind = Math.Abs(p.LateralWindForce.Newtons);

        int colIdx = 1;
        int bxIdx = 1;
        int bzIdx = 1;

        for (int iy = 0; iy < stories; iy++)
        {
            // Columns along +Y
            for (int ix = 0; ix <= baysX; ix++)
            {
                for (int iz = 0; iz <= baysZ; iz++)
                {
                    model = model.WithMember(new FrameMember(
                        $"C{colIdx++}", NodeId(ix, iy, iz), NodeId(ix, iy + 1, iz), steel.Id, colSec.Id)
                    {
                        Label = $"Column L{iy + 1}",
                    });
                }
            }

            // Beams parallel to X
            for (int iz = 0; iz <= baysZ; iz++)
            {
                for (int ix = 0; ix < baysX; ix++)
                {
                    string bid = $"BX{bxIdx++}";
                    model = model.WithMember(new FrameMember(
                        bid, NodeId(ix, iy + 1, iz), NodeId(ix + 1, iy + 1, iz), steel.Id, beamSec.Id)
                    {
                        Label = $"X-Girder L{iy + 1}",
                    });

                    if (wDead > 0.0)
                    {
                        model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                            $"DL-{bid}", "DL", bid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wDead)));
                    }

                    if (wLive > 0.0)
                    {
                        model = model.WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                            $"LL-{bid}", "LL", bid, LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-wLive)));
                    }
                }
            }

            // Beams parallel to Z
            for (int ix = 0; ix <= baysX; ix++)
            {
                for (int iz = 0; iz < baysZ; iz++)
                {
                    string bid = $"BZ{bzIdx++}";
                    model = model.WithMember(new FrameMember(
                        bid, NodeId(ix, iy + 1, iz), NodeId(ix, iy + 1, iz + 1), steel.Id, beamSec.Id)
                    {
                        Label = $"Z-Girder L{iy + 1}",
                    });
                }
            }

            if (wWind > 0.0)
            {
                double windPerFrame = wWind / (baysZ + 1);
                for (int iz = 0; iz <= baysZ; iz++)
                {
                    model = model.WithNodalLoad(new NodalLoad(
                        $"WX-L{iy + 1}-Z{iz}", "WX", NodeId(0, iy + 1, iz), fx: Force.FromNewtons(windPerFrame)));
                }
            }
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true) with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"{baysX}x{baysZ}x{stories} 3D Space Frame",
                Description = "Generated via 3D Space Frame Quick Wizard (ASTM A992, Moment Space Frame).",
                DisplayUnitPreset = p.UnitPreset,
            },
        };

        return new WorkspaceSnapshot(model, AnalysisDimension.Space3D);
    }

    private static WorkspaceSnapshot BuildPlateSlab3D(StructuralTemplateParameters p)
    {
        GeometryGuard.EnsurePositive(p.ShellThickness, nameof(p.ShellThickness));

        Material concrete = MaterialPresets.Concrete4000Psi("MAT-CONC-4000");
        int divX = Math.Clamp(p.MeshDivisionsX, 1, 24);
        int divZ = Math.Clamp(p.MeshDivisionsZ, 1, 24);

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(concrete)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, selfWeightFactor: 1.0))
            .WithLoadCase(new LoadCase("LL", "Live", LoadCaseCategory.Live, selfWeightFactor: 0.0));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXZ(
            baseModel: model,
            originX: Length.Zero,
            originZ: Length.Zero,
            elevationY: Length.Zero,
            spanX: p.SpanLength,
            spanZ: p.BayWidthZ,
            divisionsX: divX,
            divisionsZ: divZ,
            materialId: concrete.Id,
            thickness: p.ShellThickness,
            elementType: ShellElementType.MindlinQuad4,
            behavior: ShellBehavior.Shell,
            idPrefix: "S");

        model = mesh.Model;

        foreach (string nid in mesh.PerimeterNodeIds)
        {
            NodalSupport sup = p.FixedBase
                ? NodalSupport.Fixed($"SUP-{nid}", nid)
                : NodalSupport.Pinned($"SUP-{nid}", nid);
            model = model.WithSupport(sup);
        }

        double pDeadPa = Math.Abs(p.SurfaceDeadPressure.Pascals);
        double pLivePa = Math.Abs(p.SurfaceLivePressure.Pascals);

        foreach (string sid in mesh.ShellIds)
        {
            if (pDeadPa > 0.0)
            {
                model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                    $"DL-{sid}", "DL", sid, AreaLoadDirection.GlobalY, Stress.FromPascals(-pDeadPa)));
            }

            if (pLivePa > 0.0)
            {
                model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                    $"LL-{sid}", "LL", sid, AreaLoadDirection.GlobalY, Stress.FromPascals(-pLivePa)));
            }
        }

        model = model.WithGeneratedAsce722Combinations(includeLrfd: true, includeAsd: true) with
        {
            Metadata = new StructuralModelMetadata
            {
                Title = $"{divX}x{divZ} 3D Concrete Plate Slab",
                Description = "Generated via 3D Plate Slab Quick Wizard (4,000 psi concrete, Mindlin-Reissner Quad4 shells).",
                DisplayUnitPreset = p.UnitPreset,
            },
        };

        return new WorkspaceSnapshot(model, AnalysisDimension.Space3D);
    }

    private static CrossSection CreateW18X50(string id) => CrossSection.CreateIShape(
        id: id,
        name: "W18X50",
        depth: Length.FromInches(18.0),
        flangeWidth: Length.FromInches(7.50),
        flangeThickness: Length.FromInches(0.570),
        webThickness: Length.FromInches(0.355));

    private static CrossSection CreateW14X68(string id) => CrossSection.CreateIShape(
        id: id,
        name: "W14X68",
        depth: Length.FromInches(14.0),
        flangeWidth: Length.FromInches(10.0),
        flangeThickness: Length.FromInches(0.720),
        webThickness: Length.FromInches(0.415));
}
