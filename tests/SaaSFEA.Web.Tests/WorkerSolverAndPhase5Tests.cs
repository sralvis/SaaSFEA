using System.Buffers.Binary;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Spreadsheets;
using SaaSFEA.Web.Components.Viewport;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

public sealed class WorkerSolverAndPhase5Tests
{
    [Fact]
    public void WorkerSolverBinaryCodec_RequestAndProgress_RoundTripExact()
    {
        var req = new SolverExecutionRequest
        {
            JobId = "job-42",
            ModelJson = "{\"schema\":\"sfea-v1\"}",
            Dimension = AnalysisDimension.Space3D,
            RunMode = SolverRunMode.NonlinearPDelta,
            AlsoRunModal = true,
            AlsoRunBuckling = true,
            NonlinearConfig = new NonlinearAnalysisConfig
            {
                EnablePDelta = true,
                PDeltaFormulation = PDeltaFormulation.StringStiffness,
                EnableTensionCompressionOnly = true,
                EnableRigidDiaphragms = false,
                MaxIterations = 75,
                DisplacementTolerance = 1e-7,
                AxialForceTolerance = 2e-6,
                InactiveMemberStiffnessFactor = 1e-4,
            },
            ModalConfig = new ModalAnalysisConfig
            {
                ModeCount = 8,
                MassFormulation = MassFormulation.Lumped,
                SolverMethod = EigenSolverMethod.Lanczos,
                IncludeElementSelfMass = true,
                IncludeLumpedRotaryInertia = true,
                EnableRigidDiaphragms = false,
                MaxIterations = 120,
                ConvergenceTolerance = 1e-9,
            },
            BucklingConfig = new BucklingAnalysisConfig
            {
                ReferenceLoadId = "DL",
                ModeCount = 3,
                GeometricStiffnessFormulation = PDeltaFormulation.Consistent,
                SolverMethod = EigenSolverMethod.SubspaceIteration,
                EnableRigidDiaphragms = true,
                IncludeNegativeModes = true,
                MaxIterations = 150,
                ConvergenceTolerance = 1e-7,
            },
        };

        byte[] encoded = WorkerSolverBinaryCodec.EncodeRequest(req);
        SolverExecutionRequest decoded = WorkerSolverBinaryCodec.DecodeRequest(encoded);

        Assert.Equal(req.JobId, decoded.JobId);
        Assert.Equal(req.ModelJson, decoded.ModelJson);
        Assert.Equal(req.Dimension, decoded.Dimension);
        Assert.Equal(req.RunMode, decoded.RunMode);
        Assert.True(decoded.AlsoRunModal);
        Assert.True(decoded.AlsoRunBuckling);
        Assert.Equal(req.NonlinearConfig, decoded.NonlinearConfig);
        Assert.Equal(req.ModalConfig, decoded.ModalConfig);
        Assert.Equal(req.BucklingConfig, decoded.BucklingConfig);

        var prog = new SolverProgressUpdate(
            "job-42", "P-Delta", 62.5, "COMBO-1", true, 2, 3, 4, 50, 1.2e-7, 3.4e-6, 1, false, "Iterating");
        SolverProgressUpdate decProg = WorkerSolverBinaryCodec.DecodeProgress(WorkerSolverBinaryCodec.EncodeProgress(prog));
        Assert.Equal(prog, decProg);
    }

    [Fact]
    public void WorkerSolverEngine_PlateSlabAndModal_EncodesDecodesFullShellAndModalResults()
    {
        WorkspaceSnapshot plateSnap = StructuralTemplateFactory.CreateFromTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.PlateSlab3D,
            SpanLength = Length.FromFeet(20),
            BayWidthZ = Length.FromFeet(16),
            MeshDivisionsX = 4,
            MeshDivisionsZ = 3,
        });

        var req = new SolverExecutionRequest
        {
            JobId = "plate-modal",
            ModelJson = ModelSerializationService.Serialize(plateSnap),
            Dimension = AnalysisDimension.Space3D,
            RunMode = SolverRunMode.LinearStatic,
            AlsoRunModal = true,
            ModalConfig = new ModalAnalysisConfig { ModeCount = 4 },
        };

        var progressUpdates = new List<SolverProgressUpdate>();
        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(req, progressUpdates.Add);

        Assert.Equal(SolverExecutionStatus.Completed, outcome.Status);
        Assert.NotNull(outcome.LinearResult);
        Assert.True(outcome.LinearResult!.IsSuccess);
        Assert.NotNull(outcome.ModalResult);
        Assert.True(outcome.ModalResult!.IsSuccess);
        Assert.True(outcome.ModalResult.Modes.Count >= 1);
        Assert.Contains(progressUpdates, p => Math.Abs(p.PercentComplete - 100.0) < 1e-6);

        // Round-trip entire binary result packet (shell stresses + eigenvectors + convergence logs)
        byte[] outcomeBytes = WorkerSolverBinaryCodec.EncodeOutcome(outcome);
        SolverExecutionOutcome roundTripped = WorkerSolverBinaryCodec.DecodeOutcome(outcomeBytes);

        Assert.Equal(outcome.JobId, roundTripped.JobId);
        Assert.Equal(outcome.Status, roundTripped.Status);
        Assert.Equal(outcome.ModalResult.Modes.Count, roundTripped.ModalResult!.Modes.Count);
        Assert.Equal(outcome.ModalResult.Modes[0].FrequencyHz, roundTripped.ModalResult.Modes[0].FrequencyHz, precision: 10);

        LoadCaseResult dlRes = roundTripped.LinearResult!.LoadCaseResults["DL"];
        Assert.Equal(12, dlRes.ShellResults.Count); // 4x3 quad mesh
        Assert.All(dlRes.ShellResults.Values, sr =>
        {
            Assert.True(sr.MaxVonMises.Pascals > 0.0);
            Assert.Equal(4, sr.NodalPoints.Count);
        });
    }

    [Fact]
    public void WorkerSolverEngine_NonlinearPDelta_StreamsLiveProgressAndLogsConvergence()
    {
        WorkspaceSnapshot portal = StructuralTemplateFactory.CreateFromTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.PortalFrame2D,
            BaysX = 1,
            StoriesY = 1,
        });

        var req = new SolverExecutionRequest
        {
            JobId = "nl-pdelta",
            ModelJson = ModelSerializationService.Serialize(portal),
            Dimension = AnalysisDimension.PlaneXY2D,
            RunMode = SolverRunMode.NonlinearPDelta,
            NonlinearConfig = new NonlinearAnalysisConfig
            {
                EnablePDelta = true,
                MaxIterations = 25,
                DisplacementTolerance = 1e-6,
            },
        };

        var ticks = new List<SolverProgressUpdate>();
        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(req, ticks.Add);

        Assert.Equal(SolverExecutionStatus.Completed, outcome.Status);
        Assert.NotNull(outcome.NonlinearResult);
        Assert.True(outcome.NonlinearResult!.IsSuccess);
        Assert.NotNull(outcome.LinearResult);
        Assert.Contains(ticks, t => t.Iteration >= 1 && !string.IsNullOrEmpty(t.CaseId));
        Assert.NotEmpty(outcome.ConvergenceLogs);
        Assert.Contains(outcome.ConvergenceLogs, l => l.Converged);
    }

    [Fact]
    public void WorkerSolverEngine_BucklingAnalysis_ExtractsPositiveCriticalFactor()
    {
        Material steel = MaterialPresets.SteelA992("MAT-1");
        CrossSection sec = CrossSection.CreateRectangular("SEC-1", "R", Length.FromMeters(0.2), Length.FromMeters(0.2));
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(sec)
            .WithLoadCase(new LoadCase("P", "Axial", LoadCaseCategory.Dead))
            .WithNode(new StructuralNode("N0", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N1", Length.Zero, Length.FromMeters(3.0), Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromMeters(6.0), Length.Zero))
            .WithSupport(NodalSupport.Fixed("S0", "N0"))
            .WithMember(new FrameMember("M1", "N0", "N1", "MAT-1", "SEC-1"))
            .WithMember(new FrameMember("M2", "N1", "N2", "MAT-1", "SEC-1"))
            .WithNodalLoad(new NodalLoad("L1", "P", "N2", fy: Force.FromKilonewtons(-100.0)));

        var req = new SolverExecutionRequest
        {
            JobId = "buckling-col",
            ModelJson = ModelSerializationService.Serialize(new WorkspaceSnapshot(model, AnalysisDimension.PlaneXY2D)),
            Dimension = AnalysisDimension.PlaneXY2D,
            RunMode = SolverRunMode.BucklingOnly,
            BucklingConfig = new BucklingAnalysisConfig { ReferenceLoadId = "P", ModeCount = 2 },
        };

        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(req);
        Assert.Equal(SolverExecutionStatus.Completed, outcome.Status);
        Assert.NotNull(outcome.BucklingResult);
        Assert.True(outcome.BucklingResult!.IsSuccess);
        Assert.True(outcome.BucklingResult.Modes.Count >= 1);
        Assert.True(outcome.BucklingResult.Modes[0].LoadFactor > 1.0);
    }

    [Fact]
    public void WorkerSolverEngine_PreCancelledToken_ReturnsCancelledStatus()
    {
        WorkspaceSnapshot beam = StructuralTemplateFactory.CreateFromTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.Beam2D,
        });

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var req = new SolverExecutionRequest
        {
            JobId = "cancel-test",
            ModelJson = ModelSerializationService.Serialize(beam),
            Dimension = AnalysisDimension.PlaneXY2D,
            RunMode = SolverRunMode.NonlinearPDelta,
        };

        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(req, onProgress: null, cts.Token);
        Assert.Equal(SolverExecutionStatus.Cancelled, outcome.Status);
    }

    [Fact]
    public void ModelSerializationService_ShellsAreaLoadsDiaphragmsAndSpringDirections_RoundTripExact()
    {
        Material conc = MaterialPresets.Concrete4000Psi("C1");
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(conc)
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead))
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(4), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(4), Length.Zero, Length.FromMeters(4)))
            .WithNode(new StructuralNode("N4", Length.Zero, Length.Zero, Length.FromMeters(4)))
            .WithSupport(new NodalSupport("S1", "N1", true, false, true, false, false, false, springKyNewtonsPerMeter: 5e6)
            {
                SpringKxBehavior = TensionCompressionFlag.TensionOnly,
                SpringKyBehavior = TensionCompressionFlag.CompressionOnly,
                SpringKzBehavior = TensionCompressionFlag.Both,
            })
            .WithShell(ShellElement.CreateQuad4("SH1", "N1", "N2", "N3", "N4", "C1", Length.FromMeters(0.25)) with { Label = "Deck" })
            .WithShell(ShellElement.CreateTriangle3("SH2", "N1", "N2", "N3", "C1", Length.FromMeters(0.15)))
            .WithAreaPressureLoad(AreaPressureLoad.Uniform("AL1", "DL", "SH1", AreaLoadDirection.GlobalY, Stress.FromKilopascals(-5.0)))
            .WithAreaPressureLoad(AreaPressureLoad.Hydrostatic("AL2", "DL", "SH2", AreaLoadDirection.LocalNormal, Length.FromMeters(3.0), 9810.0))
            .WithRigidDiaphragm(new RigidDiaphragm("D1", "N1", ["N2", "N3", "N4"], DiaphragmPlane.XZ, "Roof"));

        string json = ModelSerializationService.Serialize(new WorkspaceSnapshot(model, AnalysisDimension.Space3D));
        WorkspaceSnapshot restored = ModelSerializationService.Deserialize(json);

        Assert.Equal(2, restored.Model.Shells.Count);
        Assert.Equal(0.25, restored.Model.Shells["SH1"].Thickness.Meters, precision: 8);
        Assert.Equal("Deck", restored.Model.Shells["SH1"].Label);
        Assert.Equal(ShellElementType.DktTriangle3, restored.Model.Shells["SH2"].ElementType);

        Assert.Equal(2, restored.Model.AreaPressureLoads.Count);
        Assert.Equal(AreaPressureDistribution.Hydrostatic, restored.Model.AreaPressureLoads["AL2"].Distribution);
        Assert.Equal(9810.0, restored.Model.AreaPressureLoads["AL2"].PressureGradientNewtonsPerCubicMeter, precision: 6);

        Assert.Single(restored.Model.RigidDiaphragms);
        Assert.Equal("Roof", restored.Model.RigidDiaphragms["D1"].Label);
        Assert.Equal(TensionCompressionFlag.CompressionOnly, restored.Model.Supports["S1"].SpringKyBehavior);
        Assert.Equal(TensionCompressionFlag.TensionOnly, restored.Model.Supports["S1"].SpringKxBehavior);
    }

    [Fact]
    public void SpreadsheetMutators_ShellsDiaphragmsAreaLoadsAndSupportBehavior_EditCleanly()
    {
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(MaterialPresets.Concrete4000Psi("C1"))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead))
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(4), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(4), Length.Zero, Length.FromMeters(4)))
            .WithNode(new StructuralNode("N4", Length.Zero, Length.Zero, Length.FromMeters(4)))
            .WithSupport(new NodalSupport("SUP1", "N1", true, false, true, false, false, false, springKyNewtonsPerMeter: 1e6))
            .WithShell(ShellElement.CreateQuad4("S1", "N1", "N2", "N3", "N4", "C1", Length.FromMeters(0.2)))
            .WithAreaPressureLoad(AreaPressureLoad.Uniform("AL1", "DL", "S1", AreaLoadDirection.GlobalY, Stress.FromKilopascals(-2.0)));

        SpreadsheetUnitOption mUnit = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Length, UnitSystem.KnM);
        SpreadsheetUnitOption textUnit = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.None, UnitSystem.KnM);
        SpreadsheetUnitOption kpaUnit = SpreadsheetUnitCatalog.ResolveOption(SpreadsheetUnitKind.SurfacePressure, UnitSystem.KnM, "kPa");

        // Edit Shell thickness & ID -> Verify ID rename cascades to AreaPressureLoad
        var shBatch = new SpreadsheetBatchEditRequest("Edit shell",
        [
            new SpreadsheetCellEdit(0, "S1", "Id", "SLAB-A", textUnit),
            new SpreadsheetCellEdit(0, "S1", "Thickness", "0.35", mUnit),
        ]);
        (StructuralModel m1, SpreadsheetBatchEditResult r1) =
            SpreadsheetStructureMutator.ApplyShellsBatch(model, [model.Shells["S1"]], shBatch);
        Assert.False(r1.HasErrors);
        Assert.Equal(0.35, m1.Shells["SLAB-A"].Thickness.Meters, precision: 6);
        Assert.Equal("SLAB-A", m1.AreaPressureLoads["AL1"].ShellId);

        // Edit Support KyDir
        var supBatch = new SpreadsheetBatchEditRequest("Edit support dir",
        [
            new SpreadsheetCellEdit(0, "SUP1", "KyDir", "CompressionOnly", textUnit),
        ]);
        (StructuralModel m2, SpreadsheetBatchEditResult r2) =
            SpreadsheetStructureMutator.ApplySupportsBatch(m1, [m1.Supports["SUP1"]], supBatch);
        Assert.False(r2.HasErrors);
        Assert.Equal(TensionCompressionFlag.CompressionOnly, m2.Supports["SUP1"].SpringKyBehavior);

        // Add & Edit Area Pressure Load
        var areaBatch = new SpreadsheetBatchEditRequest("Edit area load",
        [
            new SpreadsheetCellEdit(0, "AL1", "Pressure", "-4.5", kpaUnit),
        ]);
        (StructuralModel m3, SpreadsheetBatchEditResult r3) =
            SpreadsheetLoadsMutator.ApplyAreaPressureLoadsBatch(m2, [m2.AreaPressureLoads["AL1"]], areaBatch);
        Assert.False(r3.HasErrors);
        Assert.Equal(-4500.0, m3.AreaPressureLoads["AL1"].Pressure.Pascals, precision: 4);

        // Add Rigid Diaphragm via batch paste
        var diaBatch = new SpreadsheetBatchEditRequest("Add diaphragm",
        [
            new SpreadsheetCellEdit(0, null, "Id", "DIA-1", textUnit),
            new SpreadsheetCellEdit(0, null, "MasterNodeId", "N1", textUnit),
            new SpreadsheetCellEdit(0, null, "SlaveNodes", "N2, N3, N4", textUnit),
            new SpreadsheetCellEdit(0, null, "Plane", "XZ", textUnit),
        ]);
        (StructuralModel m4, SpreadsheetBatchEditResult r4) =
            SpreadsheetStructureMutator.ApplyRigidDiaphragmsBatch(m3, [], diaBatch);
        Assert.False(r4.HasErrors);
        Assert.Single(m4.RigidDiaphragms);
        Assert.Equal(3, m4.RigidDiaphragms["DIA-1"].SlaveNodeIds.Length);
    }

    [Fact]
    public void ViewportSceneBuilder_ShellContoursAndModalAnimationBuffers_PackExactLayout()
    {
        WorkspaceSnapshot plateSnap = StructuralTemplateFactory.CreateFromTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.PlateSlab3D,
            SpanLength = Length.FromFeet(18),
            BayWidthZ = Length.FromFeet(12),
            MeshDivisionsX = 3,
            MeshDivisionsZ = 2,
        });

        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(new SolverExecutionRequest
        {
            JobId = "vp-test",
            ModelJson = ModelSerializationService.Serialize(plateSnap),
            Dimension = AnalysisDimension.Space3D,
            RunMode = SolverRunMode.LinearStatic,
            AlsoRunModal = true,
            ModalConfig = new ModalAnalysisConfig { ModeCount = 3 },
        });

        LoadCaseResult dlRes = outcome.LinearResult!.LoadCaseResults["DL"];
        var options = new ViewportRenderOptions
        {
            ShellContourKind = ViewportShellContourKind.VonMisesMax,
            ShowShellWireframe = true,
            ActiveModeSource = ViewportModeSource.Modal,
            SelectedModeNumber = 1,
            ModeAmplitudeMultiplier = 1.5,
        };

        ViewportScenePayload payload = ViewportSceneBuilder.Build(
            plateSnap.Model,
            AnalysisDimension.Space3D,
            UnitSystem.KipFt,
            dlRes,
            options,
            "DL",
            outcome.ModalResult,
            bucklingResult: null);

        Assert.Equal(6, payload.ShellIds.Length); // 3x2 Quad4 mesh -> 12 triangles = 36 verts
        Assert.Equal(12, payload.ShellTriCounts.Sum());
        Assert.Equal(36 * 3 * sizeof(float), payload.ShellTriPositionsBytes.Length);
        Assert.Equal(36 * sizeof(float), payload.ShellTriValuesBytes.Length);
        Assert.NotNull(payload.ShellContourLegend);
        Assert.True(payload.ShellContourLegend!.MaxDisplayValue > 0.0);
        Assert.NotNull(payload.ModeLegend);
        Assert.Equal(ViewportModeSource.Modal, payload.ModeLegend!.Source);
        Assert.Equal(payload.ModeShellBaseBytes.Length, payload.ModeShellDeltaBytes.Length);
        Assert.True(payload.ModeShellBaseBytes.Length > 0);

        ViewportTransferPacket packet = payload.CreateTransferPacket();
        ViewportBufferLayout b = packet.Metadata.Buffers;
        int totalFloats =
            b.NodePositions.FloatCount + b.DeformedNodePositions.FloatCount +
            b.MemberFrames.FloatCount + b.DeformedSegments.FloatCount +
            b.DiagramTriPositions.FloatCount + b.DiagramTriSigns.FloatCount +
            b.DiagramOutline.FloatCount + b.DiagramOutlineSigns.FloatCount +
            b.ReactionArrows.FloatCount + b.LoadArrows.FloatCount +
            b.ShellTriPositions.FloatCount + b.ShellTriValues.FloatCount + b.ShellEdges.FloatCount +
            b.ModeNodeBase.FloatCount + b.ModeNodeDelta.FloatCount +
            b.ModeSegmentBase.FloatCount + b.ModeSegmentDelta.FloatCount +
            b.ModeShellBase.FloatCount + b.ModeShellDelta.FloatCount;

        Assert.Equal(totalFloats * sizeof(float), packet.PackedFloatBytes.Length);
    }

    [Fact]
    public async Task ModelStateService_WorkerBridgeIntegration_RunsAsyncAndCancelsCleanly()
    {
        var bridge = new FakeWorkerBridge();
        var state = new ModelStateService(bridge);
        Assert.True(state.UsesDedicatedWorker);

        state.ApplyTemplate(new StructuralTemplateParameters { Kind = StructuralTemplateKind.PlateSlab3D });
        Assert.True(state.CurrentModel.Shells.Count > 0);
        Assert.True(state.CurrentModel.AreaPressureLoads.Count > 0);

        state.SetSolverMode(SolverRunMode.NonlinearPDelta);
        state.SetAlsoRunModal(true);
        await state.RunAnalysisAsync();

        Assert.False(state.IsSolving);
        Assert.True(state.HasAnyAnalysisResult);
        Assert.NotNull(state.NonlinearResult);
        Assert.NotNull(state.ModalResult);
        Assert.NotEmpty(state.ConvergenceLogs);
        Assert.Equal(WorkflowStepId.Results, state.ActiveStep);

        // Verify DeleteShell command cascades cleanly and supports Undo
        string firstShell = state.CurrentModel.Shells.Keys.First();
        int prevLoads = state.CurrentModel.AreaPressureLoads.Count;
        state.ExecuteCommand(ModelCommands.DeleteShell(firstShell));
        Assert.False(state.CurrentModel.Shells.ContainsKey(firstShell));
        Assert.True(state.CurrentModel.AreaPressureLoads.Count < prevLoads);

        state.Undo();
        Assert.True(state.CurrentModel.Shells.ContainsKey(firstShell));
        Assert.Equal(prevLoads, state.CurrentModel.AreaPressureLoads.Count);
    }

    private sealed class FakeWorkerBridge : ISolverBridge
    {
        public bool UsesDedicatedWorker => true;

        public Task<SolverExecutionOutcome> ExecuteAsync(
            SolverExecutionRequest request,
            Action<SolverProgressUpdate>? onProgress = null,
            CancellationToken cancellationToken = default)
        {
            SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(request, onProgress, cancellationToken);
            return Task.FromResult(outcome);
        }
    }
}
