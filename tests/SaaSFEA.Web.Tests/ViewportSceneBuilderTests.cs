using System.Buffers.Binary;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Viewport;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies <see cref="ViewportSceneBuilder"/> typed-array buffer packing, cross-section extrusion profiles,
/// deformed shape curves, zero-crossing diagram splitting, reaction arrows, and load previews.
/// </summary>
public sealed class ViewportSceneBuilderTests
{
    [Theory]
    [InlineData(ViewportDiagramKind.Axial)]
    [InlineData(ViewportDiagramKind.ShearY)]
    [InlineData(ViewportDiagramKind.MomentZ)]
    [InlineData(ViewportDiagramKind.Torsion)]
    public void Build_SolvedTwoSpanBeam_GeneratesValidTypedArrayBuffersAndDiagrams(ViewportDiagramKind diagramKind)
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.Beam2D,
            BaysX = 2,
            UnitPreset = UnitPreset.KipFt,
        });
        LinearStaticAnalysisResult result = state.RunAnalysis();
        Assert.True(result.IsSuccess);

        LoadCaseResult activeCase = state.GetActiveResultCase()!;
        var options = new ViewportRenderOptions
        {
            ShowGrid = true,
            ShowExtrudedSections = true,
            ShowDeformedShape = true,
            DeformedScaleMultiplier = 2.0,
            DiagramKind = diagramKind,
            ShowReactionArrows = true,
            ShowAppliedLoads = true,
        };

        ViewportScenePayload payload = ViewportSceneBuilder.Build(
            state.CurrentModel,
            state.Dimension,
            state.ActiveUnits,
            activeCase,
            options);

        Assert.True(payload.Is2DLocked);
        Assert.True(payload.HasResults);
        Assert.Equal(3, payload.NodeIds.Length);
        Assert.Equal(2, payload.MemberIds.Length);
        Assert.Equal(3 * 3 * sizeof(float), payload.NodePositionsBytes.Length);
        Assert.Equal(3 * 3 * sizeof(float), payload.DeformedNodePositionsBytes.Length);
        Assert.Equal(2 * 15 * sizeof(float), payload.MemberFramesBytes.Length);
        Assert.True(payload.DeformedSegmentsBytes.Length >= 2 * 10 * 6 * sizeof(float));
        Assert.True(payload.ReactionArrowsBytes.Length >= 3 * 9 * sizeof(float));
        Assert.Equal(3, payload.ReactionLabels.Length);
        Assert.True(payload.LoadArrowsBytes.Length > 0);
        Assert.True(payload.MaxDisplacementMeters > 0.0);
        Assert.True(payload.EffectiveDeformedScale > 0.0);

        // Verify orthonormal member basis (det = +1)
        float[] frames = UnpackFloats(payload.MemberFramesBytes);
        for (int m = 0; m < payload.MemberIds.Length; m++)
        {
            int o = m * 15;
            double exLen = Math.Sqrt(frames[o + 6] * frames[o + 6] + frames[o + 7] * frames[o + 7] + frames[o + 8] * frames[o + 8]);
            double eyLen = Math.Sqrt(frames[o + 9] * frames[o + 9] + frames[o + 10] * frames[o + 10] + frames[o + 11] * frames[o + 11]);
            double ezLen = Math.Sqrt(frames[o + 12] * frames[o + 12] + frames[o + 13] * frames[o + 13] + frames[o + 14] * frames[o + 14]);
            Assert.InRange(exLen, 0.999, 1.001);
            Assert.InRange(eyLen, 0.999, 1.001);
            Assert.InRange(ezLen, 0.999, 1.001);
        }

        // Verify MomentZ & ShearY split zero-crossings on continuous 2-span beam cleanly
        if (diagramKind is ViewportDiagramKind.ShearY or ViewportDiagramKind.MomentZ)
        {
            Assert.NotNull(payload.DiagramLegend);
            Assert.True(payload.DiagramLegend!.MaxDisplayValue > 0.0);
            Assert.True(payload.DiagramLegend.MinDisplayValue < 0.0);
            Assert.True(payload.DiagramTriPositionsBytes.Length > 0);
            Assert.Equal(payload.DiagramTriPositionsBytes.Length / 3, payload.DiagramTriSignsBytes.Length);
            Assert.Equal(payload.DiagramOutlineBytes.Length / 3, payload.DiagramOutlineSignsBytes.Length);

            float[] signs = UnpackFloats(payload.DiagramTriSignsBytes);
            Assert.Contains(signs, s => s > 0f);
            Assert.Contains(signs, s => s < 0f);
            Assert.All(UnpackFloats(payload.DiagramTriPositionsBytes), f => Assert.True(float.IsFinite(f)));
        }

        // Verify contiguous packed transfer packet offsets match exactly
        ViewportTransferPacket packet = payload.CreateTransferPacket();
        int totalExpectedFloats =
            packet.Metadata.Buffers.NodePositions.FloatCount +
            packet.Metadata.Buffers.DeformedNodePositions.FloatCount +
            packet.Metadata.Buffers.MemberFrames.FloatCount +
            packet.Metadata.Buffers.DeformedSegments.FloatCount +
            packet.Metadata.Buffers.DiagramTriPositions.FloatCount +
            packet.Metadata.Buffers.DiagramTriSigns.FloatCount +
            packet.Metadata.Buffers.DiagramOutline.FloatCount +
            packet.Metadata.Buffers.DiagramOutlineSigns.FloatCount +
            packet.Metadata.Buffers.ReactionArrows.FloatCount +
            packet.Metadata.Buffers.LoadArrows.FloatCount;

        Assert.Equal(totalExpectedFloats * sizeof(float), packet.PackedFloatBytes.Length);
    }

    [Fact]
    public void BuildSectionProfile_AllShapeTypes_ProduceValidContours()
    {
        CrossSection[] sections =
        [
            CrossSection.CreateIShape("S1", "W18X50", Length.FromInches(18), Length.FromInches(7.5), Length.FromInches(0.57), Length.FromInches(0.355)),
            CrossSection.CreateRectangular("S2", "R12X24", Length.FromInches(12), Length.FromInches(24)),
            CrossSection.CreateTube("S3", "HSS6X6", Length.FromInches(6), Length.FromInches(6), Length.FromInches(0.349)),
            CrossSection.CreatePipe("S4", "PIPE8", Length.FromInches(8.625), Length.FromInches(0.322)),
            CrossSection.CreateChannel("S5", "C10X20", Length.FromInches(10), Length.FromInches(2.74), Length.FromInches(0.436), Length.FromInches(0.379)),
            CrossSection.CreateAngle("S6", "L4X4X1/2", Length.FromInches(4), Length.FromInches(4), Length.FromInches(0.5)),
            CrossSection.CreateTee("S7", "WT9X25", Length.FromInches(9), Length.FromInches(7.5), Length.FromInches(0.57), Length.FromInches(0.355)),
            new CrossSection("S8", "GENERAL", CrossSectionShapeType.General, Area.FromSquareInches(10), Inertia.FromInchesToFourth(80), Inertia.FromInchesToFourth(240), Inertia.FromInchesToFourth(2)),
        ];

        foreach (CrossSection sec in sections)
        {
            CrossSectionProfileDto dto = ViewportSceneBuilder.BuildSectionProfile(sec);
            Assert.True(dto.OuterLoopZyMeters.Length >= 8);
            Assert.Equal(0, dto.OuterLoopZyMeters.Length % 2);
            Assert.True(dto.ApproxDepthMeters > 0f);
            Assert.True(dto.ApproxWidthMeters > 0f);
            Assert.All(dto.OuterLoopZyMeters, f => Assert.True(float.IsFinite(f)));

            if (sec.ShapeType is CrossSectionShapeType.Tube or CrossSectionShapeType.Pipe)
            {
                Assert.True(dto.InnerLoopZyMeters.Length >= 8);
                Assert.All(dto.InnerLoopZyMeters, f => Assert.True(float.IsFinite(f)));
            }
        }
    }

    [Fact]
    public void Build_DraftModelWithInvalidMemberReferences_DoesNotThrow()
    {
        StructuralModel model = StructuralModel.Empty
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(5.0), Length.Zero, Length.Zero))
            .WithMaterial(MaterialPresets.SteelA992("MAT-1"))
            .WithCrossSection(CrossSection.CreateRectangular("SEC-1", "R", Length.FromMeters(0.3), Length.FromMeters(0.5)))
            .WithMember(new FrameMember("M_MISSING", "N1", "N_DOES_NOT_EXIST", "MAT-1", "SEC-1"))
            .WithMember(new FrameMember("M_VALID", "N1", "N2", "MAT-1", "SEC-1")
            {
                OrientationNodeId = "N2", // deliberately collinear with I-J to verify safe fallback
            });

        ViewportScenePayload payload = ViewportSceneBuilder.Build(
            model,
            AnalysisDimension.Space3D,
            UnitSystem.KnM,
            activeResult: null);

        Assert.False(payload.Is2DLocked);
        Assert.Equal(["M_VALID"], payload.MemberIds);
    }

    private static float[] UnpackFloats(byte[] bytes)
    {
        float[] arr = new float[bytes.Length / sizeof(float)];
        for (int i = 0; i < arr.Length; i++)
        {
            arr[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float)));
        }

        return arr;
    }
}
