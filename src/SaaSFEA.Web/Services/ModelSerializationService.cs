using System.Text.Json;
using System.Text.Json.Serialization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Serializes and deserializes <see cref="WorkspaceSnapshot"/> instances to/from the canonical
/// <c>.sfea.json</c> SI file format with lossless double precision.
/// </summary>
public static class ModelSerializationService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Serializes <paramref name="snapshot"/> into canonical <c>.sfea.json</c> text.
    /// </summary>
    public static string Serialize(WorkspaceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        StructuralModel m = snapshot.Model;

        var doc = new SfeaDocumentDto
        {
            Schema = "sfea-v1",
            Dimension = snapshot.Dimension,
            Metadata = new MetadataDto
            {
                Title = m.Metadata.Title,
                Description = m.Metadata.Description,
                DisplayUnitPreset = m.Metadata.DisplayUnitPreset,
                GravityMetersPerSecondSquared = m.Metadata.GravityMetersPerSecondSquared,
            },
            Nodes = m.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).Select(n => new NodeDto
            {
                Id = n.Id,
                Label = n.Label,
                XMeters = n.X.Meters,
                YMeters = n.Y.Meters,
                ZMeters = n.Z.Meters,
            }).ToList(),
            Materials = m.Materials.Values.OrderBy(x => x.Id, StringComparer.Ordinal).Select(ToMaterialDto).ToList(),
            CrossSections = m.CrossSections.Values.OrderBy(s => s.Id, StringComparer.Ordinal).Select(ToSectionDto).ToList(),
            Supports = m.Supports.Values.OrderBy(s => s.Id, StringComparer.Ordinal).Select(s => new SupportDto
            {
                Id = s.Id,
                NodeId = s.NodeId,
                RestrainDx = s.RestrainDx,
                RestrainDy = s.RestrainDy,
                RestrainDz = s.RestrainDz,
                RestrainRx = s.RestrainRx,
                RestrainRy = s.RestrainRy,
                RestrainRz = s.RestrainRz,
                SpringKxNPerM = s.SpringKxNewtonsPerMeter,
                SpringKyNPerM = s.SpringKyNewtonsPerMeter,
                SpringKzNPerM = s.SpringKzNewtonsPerMeter,
                SpringKrxNmPerRad = s.SpringKrxNewtonMetersPerRad,
                SpringKryNmPerRad = s.SpringKryNewtonMetersPerRad,
                SpringKrzNmPerRad = s.SpringKrzNewtonMetersPerRad,
                SpringKxBehavior = s.SpringKxBehavior,
                SpringKyBehavior = s.SpringKyBehavior,
                SpringKzBehavior = s.SpringKzBehavior,
            }).ToList(),
            Members = m.Members.Values.OrderBy(mem => mem.Id, StringComparer.Ordinal).Select(mem => new MemberDto
            {
                Id = mem.Id,
                StartNodeId = mem.StartNodeId,
                EndNodeId = mem.EndNodeId,
                MaterialId = mem.MaterialId,
                CrossSectionId = mem.CrossSectionId,
                RollAngleRadians = mem.RollAngle.Radians,
                OrientationNodeId = mem.OrientationNodeId,
                MemberType = mem.MemberType,
                StartReleases = mem.StartReleases,
                EndReleases = mem.EndReleases,
                StartOffsetMeters = mem.RigidOffsets.StartOffset.Meters,
                EndOffsetMeters = mem.RigidOffsets.EndOffset.Meters,
                TensionCompressionFlag = mem.TensionCompressionFlag,
                ShearDeformationFlag = mem.ShearDeformationFlag,
                Label = mem.Label,
            }).ToList(),
            LoadCases = m.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => new LoadCaseDto
            {
                Id = c.Id,
                Name = c.Name,
                Category = c.Category,
                SelfWeightFactor = c.SelfWeightFactor,
            }).ToList(),
            NodalLoads = m.NodalLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => new NodalLoadDto
            {
                Id = l.Id,
                LoadCaseId = l.LoadCaseId,
                NodeId = l.NodeId,
                FxNewtons = l.Fx.Newtons,
                FyNewtons = l.Fy.Newtons,
                FzNewtons = l.Fz.Newtons,
                MxNewtonMeters = l.Mx.NewtonMeters,
                MyNewtonMeters = l.My.NewtonMeters,
                MzNewtonMeters = l.Mz.NewtonMeters,
            }).ToList(),
            MemberPointLoads = m.MemberPointLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => new MemberPointLoadDto
            {
                Id = l.Id,
                LoadCaseId = l.LoadCaseId,
                MemberId = l.MemberId,
                Direction = l.Direction,
                ForceNewtons = l.ForceMagnitude.Newtons,
                MomentNewtonMeters = l.MomentMagnitude.NewtonMeters,
                RelativePosition = l.RelativePosition,
            }).ToList(),
            MemberDistributedLoads = m.MemberDistributedLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => new MemberDistributedLoadDto
            {
                Id = l.Id,
                LoadCaseId = l.LoadCaseId,
                MemberId = l.MemberId,
                Direction = l.Direction,
                StartIntensityNPerM = l.StartIntensity.NewtonsPerMeter,
                EndIntensityNPerM = l.EndIntensity.NewtonsPerMeter,
                StartRelativePosition = l.StartRelativePosition,
                EndRelativePosition = l.EndRelativePosition,
                IsProjected = l.IsProjected,
            }).ToList(),
            MemberThermalLoads = m.MemberThermalLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => new MemberThermalLoadDto
            {
                Id = l.Id,
                LoadCaseId = l.LoadCaseId,
                MemberId = l.MemberId,
                UniformDeltaTKelvin = l.UniformTemperatureChangeKelvin,
                GradientYKPerM = l.GradientYKelvinPerMeter,
                GradientZKPerM = l.GradientZKelvinPerMeter,
            }).ToList(),
            LoadCombinations = m.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => new LoadCombinationDto
            {
                Id = c.Id,
                Name = c.Name,
                CombinationType = c.CombinationType,
                Factors = c.Factors.Select(f => new LoadCaseFactorDto { LoadCaseId = f.LoadCaseId, Factor = f.Factor }).ToList(),
            }).ToList(),
            Shells = m.Shells.Values.OrderBy(sh => sh.Id, StringComparer.Ordinal).Select(sh => new ShellDto
            {
                Id = sh.Id,
                NodeIds = [.. sh.NodeIds],
                MaterialId = sh.MaterialId,
                ThicknessMeters = sh.Thickness.Meters,
                ElementType = sh.ElementType,
                Behavior = sh.Behavior,
                ShearCorrectionFactor = sh.ShearCorrectionFactor,
                DrillingStiffnessFactor = sh.DrillingStiffnessFactor,
                MaterialAngleRadians = sh.MaterialAngle.Radians,
                Label = sh.Label,
            }).ToList(),
            AreaPressureLoads = m.AreaPressureLoads.Values.OrderBy(al => al.Id, StringComparer.Ordinal).Select(al => new AreaPressureLoadDto
            {
                Id = al.Id,
                LoadCaseId = al.LoadCaseId,
                ShellId = al.ShellId,
                Direction = al.Direction,
                Distribution = al.Distribution,
                PressurePascals = al.Pressure.Pascals,
                ReferenceElevationMeters = al.ReferenceElevation.Meters,
                PressureGradientNPerM3 = al.PressureGradientNewtonsPerCubicMeter,
                ElevationAxis = al.ElevationAxis,
                ClampNegativeToZero = al.ClampNegativeToZero,
                NodalPressuresPascals = al.NodalPressures?.Select(p => p.Pascals).ToList(),
            }).ToList(),
            RigidDiaphragms = m.RigidDiaphragms.Values.OrderBy(rd => rd.Id, StringComparer.Ordinal).Select(rd => new RigidDiaphragmDto
            {
                Id = rd.Id,
                MasterNodeId = rd.MasterNodeId,
                SlaveNodeIds = rd.SlaveNodeIds.OrderBy(id => id, StringComparer.Ordinal).ToList(),
                Plane = rd.Plane,
                Label = rd.Label,
            }).ToList(),
        };

        return JsonSerializer.Serialize(doc, JsonOptions);
    }

    /// <summary>
    /// Deserializes <c>.sfea.json</c> text into a validated <see cref="WorkspaceSnapshot"/>.
    /// </summary>
    public static WorkspaceSnapshot Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        SfeaDocumentDto doc = JsonSerializer.Deserialize<SfeaDocumentDto>(json, JsonOptions)
            ?? throw new InvalidDataException("Invalid or empty .sfea.json document.");

        bool hasKnownSchema = !string.IsNullOrWhiteSpace(doc.Schema) &&
                              doc.Schema.StartsWith("sfea-", StringComparison.OrdinalIgnoreCase);
        bool hasStructuralContent = doc.Nodes is not null ||
                                    doc.Members is not null ||
                                    doc.Shells is not null ||
                                    doc.Materials is not null ||
                                    doc.CrossSections is not null;
        if (!hasKnownSchema && !hasStructuralContent)
        {
            throw new InvalidDataException("File does not match the SaaSFEA .sfea.json schema (missing 'schema': 'sfea-v1').");
        }

        StructuralModel model = StructuralModel.Empty with
        {
            Metadata = doc.Metadata is null
                ? new StructuralModelMetadata()
                : new StructuralModelMetadata
                {
                    Title = string.IsNullOrWhiteSpace(doc.Metadata.Title) ? "Imported Model" : doc.Metadata.Title,
                    Description = doc.Metadata.Description,
                    DisplayUnitPreset = doc.Metadata.DisplayUnitPreset,
                    GravityMetersPerSecondSquared = doc.Metadata.GravityMetersPerSecondSquared,
                },
        };

        foreach (NodeDto n in doc.Nodes ?? [])
        {
            model = model.WithNode(new StructuralNode(
                n.Id, Length.FromMeters(n.XMeters), Length.FromMeters(n.YMeters), Length.FromMeters(n.ZMeters), n.Label));
        }

        foreach (MaterialDto mat in doc.Materials ?? [])
        {
            model = model.WithMaterial(FromMaterialDto(mat));
        }

        foreach (SectionDto sec in doc.CrossSections ?? [])
        {
            model = model.WithCrossSection(FromSectionDto(sec));
        }

        foreach (SupportDto sup in doc.Supports ?? [])
        {
            model = model.WithSupport(new NodalSupport(
                sup.Id, sup.NodeId,
                sup.RestrainDx, sup.RestrainDy, sup.RestrainDz,
                sup.RestrainRx, sup.RestrainRy, sup.RestrainRz,
                sup.SpringKxNPerM, sup.SpringKyNPerM, sup.SpringKzNPerM,
                sup.SpringKrxNmPerRad, sup.SpringKryNmPerRad, sup.SpringKrzNmPerRad)
            {
                SpringKxBehavior = sup.SpringKxBehavior,
                SpringKyBehavior = sup.SpringKyBehavior,
                SpringKzBehavior = sup.SpringKzBehavior,
            });
        }

        foreach (MemberDto mem in doc.Members ?? [])
        {
            model = model.WithMember(new FrameMember(mem.Id, mem.StartNodeId, mem.EndNodeId, mem.MaterialId, mem.CrossSectionId)
            {
                RollAngle = Angle.FromRadians(mem.RollAngleRadians),
                OrientationNodeId = mem.OrientationNodeId,
                MemberType = mem.MemberType,
                StartReleases = mem.StartReleases ?? EndReleases.Fixed,
                EndReleases = mem.EndReleases ?? EndReleases.Fixed,
                RigidOffsets = new RigidOffsets(Length.FromMeters(mem.StartOffsetMeters), Length.FromMeters(mem.EndOffsetMeters)),
                TensionCompressionFlag = mem.TensionCompressionFlag,
                ShearDeformationFlag = mem.ShearDeformationFlag,
                Label = mem.Label,
            });
        }

        foreach (LoadCaseDto lc in doc.LoadCases ?? [])
        {
            model = model.WithLoadCase(new LoadCase(lc.Id, lc.Name, lc.Category, lc.SelfWeightFactor));
        }

        foreach (NodalLoadDto nl in doc.NodalLoads ?? [])
        {
            model = model.WithNodalLoad(new NodalLoad(
                nl.Id, nl.LoadCaseId, nl.NodeId,
                Force.FromNewtons(nl.FxNewtons), Force.FromNewtons(nl.FyNewtons), Force.FromNewtons(nl.FzNewtons),
                Moment.FromNewtonMeters(nl.MxNewtonMeters), Moment.FromNewtonMeters(nl.MyNewtonMeters), Moment.FromNewtonMeters(nl.MzNewtonMeters)));
        }

        foreach (MemberPointLoadDto pl in doc.MemberPointLoads ?? [])
        {
            model = model.WithMemberPointLoad(new MemberPointLoad(
                pl.Id, pl.LoadCaseId, pl.MemberId, pl.Direction,
                Force.FromNewtons(pl.ForceNewtons), pl.RelativePosition, Moment.FromNewtonMeters(pl.MomentNewtonMeters)));
        }

        foreach (MemberDistributedLoadDto dl in doc.MemberDistributedLoads ?? [])
        {
            model = model.WithMemberDistributedLoad(new MemberDistributedLoad(
                dl.Id, dl.LoadCaseId, dl.MemberId, dl.Direction,
                DistributedLoad.FromNewtonsPerMeter(dl.StartIntensityNPerM),
                DistributedLoad.FromNewtonsPerMeter(dl.EndIntensityNPerM),
                dl.StartRelativePosition, dl.EndRelativePosition, dl.IsProjected));
        }

        foreach (MemberThermalLoadDto tl in doc.MemberThermalLoads ?? [])
        {
            model = model.WithMemberThermalLoad(new MemberThermalLoad(
                tl.Id, tl.LoadCaseId, tl.MemberId,
                tl.UniformDeltaTKelvin, tl.GradientYKPerM, tl.GradientZKPerM));
        }

        foreach (LoadCombinationDto c in doc.LoadCombinations ?? [])
        {
            var factors = (c.Factors ?? []).Select(f => new LoadCaseFactor(f.LoadCaseId, f.Factor));
            model = model.WithLoadCombination(new LoadCombination(c.Id, c.Name, c.CombinationType, factors));
        }

        foreach (ShellDto sh in doc.Shells ?? [])
        {
            model = model.WithShell(new ShellElement(
                sh.Id,
                sh.NodeIds ?? [],
                sh.MaterialId,
                Length.FromMeters(sh.ThicknessMeters),
                sh.ElementType,
                sh.Behavior,
                sh.ShearCorrectionFactor,
                sh.DrillingStiffnessFactor,
                Angle.FromRadians(sh.MaterialAngleRadians),
                sh.Label));
        }

        foreach (AreaPressureLoadDto al in doc.AreaPressureLoads ?? [])
        {
            AreaPressureLoad load = al.Distribution switch
            {
                AreaPressureDistribution.Hydrostatic => AreaPressureLoad.Hydrostatic(
                    al.Id,
                    al.LoadCaseId,
                    al.ShellId,
                    al.Direction,
                    Length.FromMeters(al.ReferenceElevationMeters),
                    al.PressureGradientNPerM3,
                    Stress.FromPascals(al.PressurePascals),
                    al.ElevationAxis,
                    al.ClampNegativeToZero),
                AreaPressureDistribution.NodalVarying => AreaPressureLoad.NodalVarying(
                    al.Id,
                    al.LoadCaseId,
                    al.ShellId,
                    al.Direction,
                    (al.NodalPressuresPascals ?? []).Select(Stress.FromPascals).ToList()),
                _ => AreaPressureLoad.Uniform(
                    al.Id,
                    al.LoadCaseId,
                    al.ShellId,
                    al.Direction,
                    Stress.FromPascals(al.PressurePascals)),
            };
            model = model.WithAreaPressureLoad(load);
        }

        foreach (RigidDiaphragmDto rd in doc.RigidDiaphragms ?? [])
        {
            model = model.WithRigidDiaphragm(new RigidDiaphragm(
                rd.Id,
                rd.MasterNodeId,
                rd.SlaveNodeIds ?? [],
                rd.Plane,
                rd.Label));
        }

        return new WorkspaceSnapshot(model, doc.Dimension);
    }

    private static MaterialDto ToMaterialDto(Material material) => material switch
    {
        IsotropicMaterial iso => new MaterialDto
        {
            Kind = "isotropic",
            Id = iso.Id,
            Name = iso.Name,
            Category = iso.Category,
            DensityKgPerM3 = iso.DensityKgPerCubicMeter,
            YieldStrengthPa = iso.YieldStrength?.Pascals,
            UltimateStrengthPa = iso.UltimateStrength?.Pascals,
            CompressiveStrengthPa = iso.CompressiveStrength?.Pascals,
            ElasticModulusPa = iso.ElasticModulus.Pascals,
            PoissonsRatio = iso.PoissonsRatio,
            ShearModulusPa = iso.ShearModulus.Pascals,
            ThermalExpansion = iso.ThermalExpansionCoefficient,
        },
        OrthotropicMaterial ortho => new MaterialDto
        {
            Kind = "orthotropic",
            Id = ortho.Id,
            Name = ortho.Name,
            Category = ortho.Category,
            DensityKgPerM3 = ortho.DensityKgPerCubicMeter,
            YieldStrengthPa = ortho.YieldStrength?.Pascals,
            UltimateStrengthPa = ortho.UltimateStrength?.Pascals,
            CompressiveStrengthPa = ortho.CompressiveStrength?.Pascals,
            ExPa = ortho.Ex.Pascals,
            EyPa = ortho.Ey.Pascals,
            EzPa = ortho.Ez.Pascals,
            Nuxy = ortho.Nuxy,
            Nuyz = ortho.Nuyz,
            Nuxz = ortho.Nuxz,
            GxyPa = ortho.Gxy.Pascals,
            GyzPa = ortho.Gyz.Pascals,
            GxzPa = ortho.Gxz.Pascals,
            ThermalExpansion = ortho.AlphaX,
            AlphaY = ortho.AlphaY,
            AlphaZ = ortho.AlphaZ,
        },
        _ => throw new NotSupportedException($"Unsupported material type '{material.GetType().Name}'."),
    };

    private static Material FromMaterialDto(MaterialDto dto)
    {
        if (string.Equals(dto.Kind, "orthotropic", StringComparison.OrdinalIgnoreCase))
        {
            return new OrthotropicMaterial(
                dto.Id, dto.Name, dto.Category,
                Stress.FromPascals(dto.ExPa), Stress.FromPascals(dto.EyPa), Stress.FromPascals(dto.EzPa),
                dto.Nuxy, dto.Nuyz, dto.Nuxz,
                Stress.FromPascals(dto.GxyPa), Stress.FromPascals(dto.GyzPa), Stress.FromPascals(dto.GxzPa),
                dto.DensityKgPerM3, dto.ThermalExpansion, dto.AlphaY, dto.AlphaZ)
            {
                YieldStrength = dto.YieldStrengthPa.HasValue ? Stress.FromPascals(dto.YieldStrengthPa.Value) : null,
                UltimateStrength = dto.UltimateStrengthPa.HasValue ? Stress.FromPascals(dto.UltimateStrengthPa.Value) : null,
                CompressiveStrength = dto.CompressiveStrengthPa.HasValue ? Stress.FromPascals(dto.CompressiveStrengthPa.Value) : null,
            };
        }

        return new IsotropicMaterial(
            dto.Id, dto.Name, dto.Category,
            Stress.FromPascals(dto.ElasticModulusPa), dto.PoissonsRatio, dto.DensityKgPerM3,
            dto.ThermalExpansion, dto.ShearModulusPa.HasValue ? Stress.FromPascals(dto.ShearModulusPa.Value) : null)
        {
            YieldStrength = dto.YieldStrengthPa.HasValue ? Stress.FromPascals(dto.YieldStrengthPa.Value) : null,
            UltimateStrength = dto.UltimateStrengthPa.HasValue ? Stress.FromPascals(dto.UltimateStrengthPa.Value) : null,
            CompressiveStrength = dto.CompressiveStrengthPa.HasValue ? Stress.FromPascals(dto.CompressiveStrengthPa.Value) : null,
        };
    }

    private static SectionDto ToSectionDto(CrossSection s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        ShapeType = s.ShapeType,
        AreaM2 = s.Area.SquareMeters,
        InertiaYM4 = s.InertiaY.MetersToFourth,
        InertiaZM4 = s.InertiaZ.MetersToFourth,
        TorsionalConstantM4 = s.TorsionalConstant.MetersToFourth,
        ShearAreaYM2 = s.ShearAreaY.SquareMeters,
        ShearAreaZM2 = s.ShearAreaZ.SquareMeters,
        SectionModulusYM3 = s.SectionModulusY.CubicMeters,
        SectionModulusZM3 = s.SectionModulusZ.CubicMeters,
        PlasticModulusYM3 = s.PlasticModulusY.CubicMeters,
        PlasticModulusZM3 = s.PlasticModulusZ.CubicMeters,
        WarpingConstantM6 = s.WarpingConstantM6,
        WidthM = s.Dimensions?.Width?.Meters,
        DepthM = s.Dimensions?.Depth?.Meters,
        WallThicknessM = s.Dimensions?.WallThickness?.Meters,
        FlangeThicknessM = s.Dimensions?.FlangeThickness?.Meters,
        WebThicknessM = s.Dimensions?.WebThickness?.Meters,
    };

    private static CrossSection FromSectionDto(SectionDto d) => new(
        d.Id, d.Name, d.ShapeType,
        Area.FromSquareMeters(d.AreaM2),
        Inertia.FromMetersToFourth(d.InertiaYM4),
        Inertia.FromMetersToFourth(d.InertiaZM4),
        Inertia.FromMetersToFourth(d.TorsionalConstantM4),
        Area.FromSquareMeters(d.ShearAreaYM2),
        Area.FromSquareMeters(d.ShearAreaZM2),
        SectionModulus.FromCubicMeters(d.SectionModulusYM3),
        SectionModulus.FromCubicMeters(d.SectionModulusZM3),
        SectionModulus.FromCubicMeters(d.PlasticModulusYM3),
        SectionModulus.FromCubicMeters(d.PlasticModulusZM3),
        d.WarpingConstantM6)
    {
        Dimensions = d.WidthM.HasValue || d.DepthM.HasValue
            ? new CrossSectionDimensions(
                Width: d.WidthM.HasValue ? Length.FromMeters(d.WidthM.Value) : null,
                Depth: d.DepthM.HasValue ? Length.FromMeters(d.DepthM.Value) : null,
                WallThickness: d.WallThicknessM.HasValue ? Length.FromMeters(d.WallThicknessM.Value) : null,
                FlangeThickness: d.FlangeThicknessM.HasValue ? Length.FromMeters(d.FlangeThicknessM.Value) : null,
                WebThickness: d.WebThicknessM.HasValue ? Length.FromMeters(d.WebThicknessM.Value) : null)
            : null,
    };

    private sealed class SfeaDocumentDto
    {
        public string? Schema { get; set; }
        public AnalysisDimension Dimension { get; set; }
        public MetadataDto? Metadata { get; set; }
        public List<NodeDto>? Nodes { get; set; }
        public List<MaterialDto>? Materials { get; set; }
        public List<SectionDto>? CrossSections { get; set; }
        public List<SupportDto>? Supports { get; set; }
        public List<MemberDto>? Members { get; set; }
        public List<LoadCaseDto>? LoadCases { get; set; }
        public List<NodalLoadDto>? NodalLoads { get; set; }
        public List<MemberPointLoadDto>? MemberPointLoads { get; set; }
        public List<MemberDistributedLoadDto>? MemberDistributedLoads { get; set; }
        public List<MemberThermalLoadDto>? MemberThermalLoads { get; set; }
        public List<LoadCombinationDto>? LoadCombinations { get; set; }
        public List<ShellDto>? Shells { get; set; }
        public List<AreaPressureLoadDto>? AreaPressureLoads { get; set; }
        public List<RigidDiaphragmDto>? RigidDiaphragms { get; set; }
    }

    private sealed class MetadataDto
    {
        public string Title { get; set; } = "Untitled Structural Model";
        public string? Description { get; set; }
        public UnitPreset DisplayUnitPreset { get; set; } = UnitPreset.KipFt;
        public double GravityMetersPerSecondSquared { get; set; } = 9.80665;
    }

    private sealed class NodeDto
    {
        public string Id { get; set; } = "";
        public string? Label { get; set; }
        public double XMeters { get; set; }
        public double YMeters { get; set; }
        public double ZMeters { get; set; }
    }

    private sealed class MaterialDto
    {
        public string Kind { get; set; } = "isotropic";
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public MaterialCategory Category { get; set; }
        public double DensityKgPerM3 { get; set; }
        public double? YieldStrengthPa { get; set; }
        public double? UltimateStrengthPa { get; set; }
        public double? CompressiveStrengthPa { get; set; }
        public double ElasticModulusPa { get; set; }
        public double PoissonsRatio { get; set; }
        public double? ShearModulusPa { get; set; }
        public double ThermalExpansion { get; set; }
        public double ExPa { get; set; }
        public double EyPa { get; set; }
        public double EzPa { get; set; }
        public double Nuxy { get; set; }
        public double Nuyz { get; set; }
        public double Nuxz { get; set; }
        public double GxyPa { get; set; }
        public double GyzPa { get; set; }
        public double GxzPa { get; set; }
        public double AlphaY { get; set; }
        public double AlphaZ { get; set; }
    }

    private sealed class SectionDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public CrossSectionShapeType ShapeType { get; set; }
        public double AreaM2 { get; set; }
        public double InertiaYM4 { get; set; }
        public double InertiaZM4 { get; set; }
        public double TorsionalConstantM4 { get; set; }
        public double ShearAreaYM2 { get; set; }
        public double ShearAreaZM2 { get; set; }
        public double SectionModulusYM3 { get; set; }
        public double SectionModulusZM3 { get; set; }
        public double PlasticModulusYM3 { get; set; }
        public double PlasticModulusZM3 { get; set; }
        public double WarpingConstantM6 { get; set; }
        public double? WidthM { get; set; }
        public double? DepthM { get; set; }
        public double? WallThicknessM { get; set; }
        public double? FlangeThicknessM { get; set; }
        public double? WebThicknessM { get; set; }
    }

    private sealed class SupportDto
    {
        public string Id { get; set; } = "";
        public string NodeId { get; set; } = "";
        public bool RestrainDx { get; set; }
        public bool RestrainDy { get; set; }
        public bool RestrainDz { get; set; }
        public bool RestrainRx { get; set; }
        public bool RestrainRy { get; set; }
        public bool RestrainRz { get; set; }
        public double SpringKxNPerM { get; set; }
        public double SpringKyNPerM { get; set; }
        public double SpringKzNPerM { get; set; }
        public double SpringKrxNmPerRad { get; set; }
        public double SpringKryNmPerRad { get; set; }
        public double SpringKrzNmPerRad { get; set; }
        public TensionCompressionFlag SpringKxBehavior { get; set; }
        public TensionCompressionFlag SpringKyBehavior { get; set; }
        public TensionCompressionFlag SpringKzBehavior { get; set; }
    }

    private sealed class MemberDto
    {
        public string Id { get; set; } = "";
        public string StartNodeId { get; set; } = "";
        public string EndNodeId { get; set; } = "";
        public string MaterialId { get; set; } = "";
        public string CrossSectionId { get; set; } = "";
        public double RollAngleRadians { get; set; }
        public string? OrientationNodeId { get; set; }
        public FrameMemberType MemberType { get; set; }
        public EndReleases? StartReleases { get; set; }
        public EndReleases? EndReleases { get; set; }
        public double StartOffsetMeters { get; set; }
        public double EndOffsetMeters { get; set; }
        public TensionCompressionFlag TensionCompressionFlag { get; set; }
        public bool ShearDeformationFlag { get; set; } = true;
        public string? Label { get; set; }
    }

    private sealed class LoadCaseDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public LoadCaseCategory Category { get; set; }
        public double SelfWeightFactor { get; set; }
    }

    private sealed class NodalLoadDto
    {
        public string Id { get; set; } = "";
        public string LoadCaseId { get; set; } = "";
        public string NodeId { get; set; } = "";
        public double FxNewtons { get; set; }
        public double FyNewtons { get; set; }
        public double FzNewtons { get; set; }
        public double MxNewtonMeters { get; set; }
        public double MyNewtonMeters { get; set; }
        public double MzNewtonMeters { get; set; }
    }

    private sealed class MemberPointLoadDto
    {
        public string Id { get; set; } = "";
        public string LoadCaseId { get; set; } = "";
        public string MemberId { get; set; } = "";
        public LoadDirection Direction { get; set; }
        public double ForceNewtons { get; set; }
        public double MomentNewtonMeters { get; set; }
        public double RelativePosition { get; set; }
    }

    private sealed class MemberDistributedLoadDto
    {
        public string Id { get; set; } = "";
        public string LoadCaseId { get; set; } = "";
        public string MemberId { get; set; } = "";
        public LoadDirection Direction { get; set; }
        public double StartIntensityNPerM { get; set; }
        public double EndIntensityNPerM { get; set; }
        public double StartRelativePosition { get; set; }
        public double EndRelativePosition { get; set; }
        public bool IsProjected { get; set; }
    }

    private sealed class MemberThermalLoadDto
    {
        public string Id { get; set; } = "";
        public string LoadCaseId { get; set; } = "";
        public string MemberId { get; set; } = "";
        public double UniformDeltaTKelvin { get; set; }
        public double GradientYKPerM { get; set; }
        public double GradientZKPerM { get; set; }
    }

    private sealed class LoadCombinationDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public LoadCombinationType CombinationType { get; set; }
        public List<LoadCaseFactorDto>? Factors { get; set; }
    }

    private sealed class LoadCaseFactorDto
    {
        public string LoadCaseId { get; set; } = "";
        public double Factor { get; set; }
    }

    private sealed class ShellDto
    {
        public string Id { get; set; } = "";
        public List<string>? NodeIds { get; set; }
        public string MaterialId { get; set; } = "";
        public double ThicknessMeters { get; set; }
        public ShellElementType ElementType { get; set; }
        public ShellBehavior Behavior { get; set; }
        public double ShearCorrectionFactor { get; set; } = 5.0 / 6.0;
        public double DrillingStiffnessFactor { get; set; } = 1e-3;
        public double MaterialAngleRadians { get; set; }
        public string? Label { get; set; }
    }

    private sealed class AreaPressureLoadDto
    {
        public string Id { get; set; } = "";
        public string LoadCaseId { get; set; } = "";
        public string ShellId { get; set; } = "";
        public AreaLoadDirection Direction { get; set; }
        public AreaPressureDistribution Distribution { get; set; }
        public double PressurePascals { get; set; }
        public double ReferenceElevationMeters { get; set; }
        public double PressureGradientNPerM3 { get; set; }
        public HydrostaticAxis ElevationAxis { get; set; } = HydrostaticAxis.GlobalY;
        public bool ClampNegativeToZero { get; set; } = true;
        public List<double>? NodalPressuresPascals { get; set; }
    }

    private sealed class RigidDiaphragmDto
    {
        public string Id { get; set; } = "";
        public string MasterNodeId { get; set; } = "";
        public List<string>? SlaveNodeIds { get; set; }
        public DiaphragmPlane Plane { get; set; } = DiaphragmPlane.XZ;
        public string? Label { get; set; }
    }
}
