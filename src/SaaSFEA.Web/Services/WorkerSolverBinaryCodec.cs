using System.Text;
using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Compact IEEE-754 binary codec transferring analysis requests, progress updates, and multi-megabyte
/// FEM result arrays (<see cref="byte"/> arrays backed by transferable JS <c>ArrayBuffer</c>s)
/// without JSON floating-point serialization bloat.
/// </summary>
public static class WorkerSolverBinaryCodec
{
    private const uint MagicNumber = 0x53464541; // 'SFEA'
    private const int FormatVersion = 1;

    /// <summary>Encodes a <see cref="SolverExecutionRequest"/> into a contiguous binary buffer.</summary>
    public static byte[] EncodeRequest(SolverExecutionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var ms = new MemoryStream(capacity: Math.Max(4096, request.ModelJson.Length + 256));
        using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        w.Write(MagicNumber);
        w.Write(FormatVersion);
        WriteString(w, request.JobId);
        WriteString(w, request.ModelJson);
        w.Write((int)request.Dimension);
        w.Write((int)request.RunMode);
        w.Write(request.AlsoRunModal);
        w.Write(request.AlsoRunBuckling);

        NonlinearAnalysisConfig nl = request.NonlinearConfig;
        w.Write(nl.EnablePDelta);
        w.Write((int)nl.PDeltaFormulation);
        w.Write(nl.EnableTensionCompressionOnly);
        w.Write(nl.EnableRigidDiaphragms);
        w.Write(nl.MaxIterations);
        w.Write(nl.DisplacementTolerance);
        w.Write(nl.AxialForceTolerance);
        w.Write(nl.InactiveMemberStiffnessFactor);

        ModalAnalysisConfig mo = request.ModalConfig;
        w.Write(mo.ModeCount);
        w.Write((int)mo.MassFormulation);
        w.Write((int)mo.SolverMethod);
        w.Write(mo.IncludeElementSelfMass);
        w.Write(mo.IncludeLumpedRotaryInertia);
        w.Write(mo.EnableRigidDiaphragms);
        w.Write(mo.MaxIterations);
        w.Write(mo.ConvergenceTolerance);

        BucklingAnalysisConfig bk = request.BucklingConfig;
        WriteString(w, bk.ReferenceLoadId);
        w.Write(bk.ModeCount);
        w.Write((int)bk.GeometricStiffnessFormulation);
        w.Write((int)bk.SolverMethod);
        w.Write(bk.EnableRigidDiaphragms);
        w.Write(bk.IncludeNegativeModes);
        w.Write(bk.MaxIterations);
        w.Write(bk.ConvergenceTolerance);

        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Decodes a <see cref="SolverExecutionRequest"/> from a binary buffer.</summary>
    public static SolverExecutionRequest DecodeRequest(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        using var ms = new MemoryStream(payload, writable: false);
        using var r = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
        ValidateHeader(r);

        string jobId = ReadString(r);
        string modelJson = ReadString(r);
        var dimension = (AnalysisDimension)r.ReadInt32();
        var runMode = (SolverRunMode)r.ReadInt32();
        bool alsoRunModal = r.ReadBoolean();
        bool alsoRunBuckling = r.ReadBoolean();

        var nl = new NonlinearAnalysisConfig
        {
            EnablePDelta = r.ReadBoolean(),
            PDeltaFormulation = (PDeltaFormulation)r.ReadInt32(),
            EnableTensionCompressionOnly = r.ReadBoolean(),
            EnableRigidDiaphragms = r.ReadBoolean(),
            MaxIterations = r.ReadInt32(),
            DisplacementTolerance = r.ReadDouble(),
            AxialForceTolerance = r.ReadDouble(),
            InactiveMemberStiffnessFactor = r.ReadDouble(),
        };

        var mo = new ModalAnalysisConfig
        {
            ModeCount = r.ReadInt32(),
            MassFormulation = (MassFormulation)r.ReadInt32(),
            SolverMethod = (EigenSolverMethod)r.ReadInt32(),
            IncludeElementSelfMass = r.ReadBoolean(),
            IncludeLumpedRotaryInertia = r.ReadBoolean(),
            EnableRigidDiaphragms = r.ReadBoolean(),
            MaxIterations = r.ReadInt32(),
            ConvergenceTolerance = r.ReadDouble(),
        };

        var bk = new BucklingAnalysisConfig
        {
            ReferenceLoadId = ReadString(r),
            ModeCount = r.ReadInt32(),
            GeometricStiffnessFormulation = (PDeltaFormulation)r.ReadInt32(),
            SolverMethod = (EigenSolverMethod)r.ReadInt32(),
            EnableRigidDiaphragms = r.ReadBoolean(),
            IncludeNegativeModes = r.ReadBoolean(),
            MaxIterations = r.ReadInt32(),
            ConvergenceTolerance = r.ReadDouble(),
        };

        return new SolverExecutionRequest
        {
            JobId = jobId,
            ModelJson = modelJson,
            Dimension = dimension,
            RunMode = runMode,
            AlsoRunModal = alsoRunModal,
            AlsoRunBuckling = alsoRunBuckling,
            NonlinearConfig = nl,
            ModalConfig = mo,
            BucklingConfig = bk,
        };
    }

    /// <summary>Encodes a <see cref="SolverExecutionOutcome"/> into a contiguous binary buffer.</summary>
    public static byte[] EncodeOutcome(SolverExecutionOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        using var ms = new MemoryStream(capacity: 8192);
        using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        w.Write(MagicNumber);
        w.Write(FormatVersion);
        WriteString(w, outcome.JobId);
        w.Write((int)outcome.Status);
        w.Write((int)outcome.RunMode);
        w.Write(outcome.ElapsedMilliseconds);
        WriteNullableString(w, outcome.ErrorMessage);

        w.Write(outcome.LinearResult is not null);
        if (outcome.LinearResult is not null)
        {
            WriteLinearResult(w, outcome.LinearResult);
        }

        w.Write(outcome.NonlinearResult is not null);
        if (outcome.NonlinearResult is not null)
        {
            WriteNonlinearResult(w, outcome.NonlinearResult);
        }

        w.Write(outcome.ModalResult is not null);
        if (outcome.ModalResult is not null)
        {
            WriteModalResult(w, outcome.ModalResult);
        }

        w.Write(outcome.BucklingResult is not null);
        if (outcome.BucklingResult is not null)
        {
            WriteBucklingResult(w, outcome.BucklingResult);
        }

        w.Write(outcome.ConvergenceLogs.Count);
        foreach (ConvergenceLogEntry log in outcome.ConvergenceLogs)
        {
            WriteString(w, log.CaseId);
            w.Write(log.IsCombination);
            w.Write(log.Iteration);
            w.Write(log.RelativeDisplacementChange);
            w.Write(log.RelativeAxialForceChange);
            w.Write(log.ActiveStatusChanges);
            w.Write(log.Converged);
            WriteString(w, log.StatusNote);
        }

        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Decodes a <see cref="SolverExecutionOutcome"/> from a binary buffer.</summary>
    public static SolverExecutionOutcome DecodeOutcome(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        using var ms = new MemoryStream(payload, writable: false);
        using var r = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
        ValidateHeader(r);

        string jobId = ReadString(r);
        var status = (SolverExecutionStatus)r.ReadInt32();
        var runMode = (SolverRunMode)r.ReadInt32();
        double elapsedMs = r.ReadDouble();
        string? errorMsg = ReadNullableString(r);

        LinearStaticAnalysisResult? linear = r.ReadBoolean() ? ReadLinearResult(r) : null;
        NonlinearAnalysisResult? nonlinear = r.ReadBoolean() ? ReadNonlinearResult(r) : null;
        ModalAnalysisResult? modal = r.ReadBoolean() ? ReadModalResult(r) : null;
        LinearBucklingResult? buckling = r.ReadBoolean() ? ReadBucklingResult(r) : null;

        int logCount = r.ReadInt32();
        var logs = new List<ConvergenceLogEntry>(logCount);
        for (int i = 0; i < logCount; i++)
        {
            logs.Add(new ConvergenceLogEntry(
                ReadString(r),
                r.ReadBoolean(),
                r.ReadInt32(),
                r.ReadDouble(),
                r.ReadDouble(),
                r.ReadInt32(),
                r.ReadBoolean(),
                ReadString(r)));
        }

        return new SolverExecutionOutcome
        {
            JobId = jobId,
            Status = status,
            RunMode = runMode,
            ElapsedMilliseconds = elapsedMs,
            ErrorMessage = errorMsg,
            LinearResult = linear,
            NonlinearResult = nonlinear,
            ModalResult = modal,
            BucklingResult = buckling,
            ConvergenceLogs = logs,
        };
    }

    /// <summary>Creates a binary cancelled outcome buffer for clean termination handshakes.</summary>
    public static byte[] EncodeCancelledOutcome(string jobId, SolverRunMode runMode, double elapsedMs) =>
        EncodeOutcome(new SolverExecutionOutcome
        {
            JobId = jobId,
            Status = SolverExecutionStatus.Cancelled,
            RunMode = runMode,
            ElapsedMilliseconds = elapsedMs,
            ErrorMessage = "Analysis cancelled by user.",
        });

    /// <summary>Encodes a live <see cref="SolverProgressUpdate"/> frame into binary bytes.</summary>
    public static byte[] EncodeProgress(SolverProgressUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);

        using var ms = new MemoryStream(capacity: 256);
        using var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        w.Write(MagicNumber);
        w.Write(FormatVersion);
        WriteString(w, update.JobId);
        WriteString(w, update.Stage);
        w.Write(update.PercentComplete);
        WriteString(w, update.CaseId);
        w.Write(update.IsCombination);
        w.Write(update.CaseIndex);
        w.Write(update.TotalCases);
        w.Write(update.Iteration);
        w.Write(update.MaxIterations);
        w.Write(update.RelativeDisplacementChange);
        w.Write(update.RelativeAxialForceChange);
        w.Write(update.ActiveStatusChanges);
        w.Write(update.Converged);
        WriteString(w, update.Message);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Decodes a live <see cref="SolverProgressUpdate"/> frame from binary bytes.</summary>
    public static SolverProgressUpdate DecodeProgress(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        using var ms = new MemoryStream(payload, writable: false);
        using var r = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
        ValidateHeader(r);

        return new SolverProgressUpdate(
            JobId: ReadString(r),
            Stage: ReadString(r),
            PercentComplete: r.ReadDouble(),
            CaseId: ReadString(r),
            IsCombination: r.ReadBoolean(),
            CaseIndex: r.ReadInt32(),
            TotalCases: r.ReadInt32(),
            Iteration: r.ReadInt32(),
            MaxIterations: r.ReadInt32(),
            RelativeDisplacementChange: r.ReadDouble(),
            RelativeAxialForceChange: r.ReadDouble(),
            ActiveStatusChanges: r.ReadInt32(),
            Converged: r.ReadBoolean(),
            Message: ReadString(r));
    }

    private static void WriteLinearResult(BinaryWriter w, LinearStaticAnalysisResult res)
    {
        w.Write(res.IsSuccess);
        WriteValidationResult(w, res.ValidationResult);
        WriteDiagnostics(w, res.FactorizationDiagnostics);
        w.Write(res.OriginalBandwidth);
        w.Write(res.ReorderedBandwidth);
        w.Write(res.FactorNonZeroCount);

        w.Write(res.LoadCaseResults.Count);
        foreach (LoadCaseResult lc in res.LoadCaseResults.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            WriteLoadCaseResult(w, lc);
        }

        w.Write(res.LoadCombinationResults.Count);
        foreach (LoadCaseResult lc in res.LoadCombinationResults.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            WriteLoadCaseResult(w, lc);
        }
    }

    private static LinearStaticAnalysisResult ReadLinearResult(BinaryReader r)
    {
        bool isSuccess = r.ReadBoolean();
        ModelValidationResult validation = ReadValidationResult(r);
        IReadOnlyList<SolverDiagnostic> diag = ReadDiagnostics(r);
        int origBw = r.ReadInt32();
        int reordBw = r.ReadInt32();
        int factorNnz = r.ReadInt32();

        int caseCount = r.ReadInt32();
        var cases = new Dictionary<string, LoadCaseResult>(caseCount, StringComparer.Ordinal);
        for (int i = 0; i < caseCount; i++)
        {
            LoadCaseResult lc = ReadLoadCaseResult(r);
            cases[lc.LoadCaseId] = lc;
        }

        int comboCount = r.ReadInt32();
        var combos = new Dictionary<string, LoadCaseResult>(comboCount, StringComparer.Ordinal);
        for (int i = 0; i < comboCount; i++)
        {
            LoadCaseResult lc = ReadLoadCaseResult(r);
            combos[lc.LoadCaseId] = lc;
        }

        return new LinearStaticAnalysisResult(
            isSuccess,
            validation,
            diag,
            origBw,
            reordBw,
            factorNnz,
            cases,
            combos);
    }

    private static void WriteNonlinearResult(BinaryWriter w, NonlinearAnalysisResult res)
    {
        w.Write(res.IsSuccess);
        WriteValidationResult(w, res.ValidationResult);
        WriteNonlinearCaseDictionary(w, res.LoadCaseResults);
        WriteNonlinearCaseDictionary(w, res.LoadCombinationResults);
    }

    private static NonlinearAnalysisResult ReadNonlinearResult(BinaryReader r)
    {
        bool isSuccess = r.ReadBoolean();
        ModelValidationResult validation = ReadValidationResult(r);
        Dictionary<string, NonlinearLoadCaseResult> cases = ReadNonlinearCaseDictionary(r);
        Dictionary<string, NonlinearLoadCaseResult> combos = ReadNonlinearCaseDictionary(r);
        return new NonlinearAnalysisResult(isSuccess, validation, cases, combos);
    }

    private static void WriteNonlinearCaseDictionary(BinaryWriter w, IReadOnlyDictionary<string, NonlinearLoadCaseResult> dict)
    {
        w.Write(dict.Count);
        foreach (NonlinearLoadCaseResult item in dict.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            WriteString(w, item.LoadCaseId);
            w.Write(item.IsSuccess);
            w.Write(item.Converged);
            w.Write(item.IterationCount);
            w.Write(item.FinalRelativeDisplacementChange);
            w.Write(item.FinalRelativeAxialForceChange);
            WriteLoadCaseResult(w, item.Result);

            w.Write(item.MemberActiveStates.Count);
            foreach (var kvp in item.MemberActiveStates.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                WriteString(w, kvp.Key);
                w.Write(kvp.Value);
            }

            w.Write(item.SupportSpringActiveStates.Count);
            foreach (var kvp in item.SupportSpringActiveStates.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                WriteString(w, kvp.Key);
                w.Write(kvp.Value);
            }

            w.Write(item.IterationHistory.Count);
            foreach (NonlinearIterationRecord rec in item.IterationHistory)
            {
                w.Write(rec.Iteration);
                w.Write(rec.RelativeDisplacementChange);
                w.Write(rec.RelativeAxialForceChange);
                w.Write(rec.ActiveStatusChanges);
            }
        }
    }

    private static Dictionary<string, NonlinearLoadCaseResult> ReadNonlinearCaseDictionary(BinaryReader r)
    {
        int count = r.ReadInt32();
        var dict = new Dictionary<string, NonlinearLoadCaseResult>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string caseId = ReadString(r);
            bool isSuccess = r.ReadBoolean();
            bool converged = r.ReadBoolean();
            int iterCount = r.ReadInt32();
            double relDisp = r.ReadDouble();
            double relAxial = r.ReadDouble();
            LoadCaseResult result = ReadLoadCaseResult(r);

            int memCount = r.ReadInt32();
            var memActive = new Dictionary<string, bool>(memCount, StringComparer.Ordinal);
            for (int m = 0; m < memCount; m++)
            {
                memActive[ReadString(r)] = r.ReadBoolean();
            }

            int spCount = r.ReadInt32();
            var spActive = new Dictionary<string, bool>(spCount, StringComparer.Ordinal);
            for (int s = 0; s < spCount; s++)
            {
                spActive[ReadString(r)] = r.ReadBoolean();
            }

            int histCount = r.ReadInt32();
            var hist = new List<NonlinearIterationRecord>(histCount);
            for (int h = 0; h < histCount; h++)
            {
                hist.Add(new NonlinearIterationRecord(
                    r.ReadInt32(),
                    r.ReadDouble(),
                    r.ReadDouble(),
                    r.ReadInt32()));
            }

            dict[caseId] = new NonlinearLoadCaseResult(
                caseId, isSuccess, converged, iterCount, relDisp, relAxial,
                result, memActive, spActive, hist);
        }

        return dict;
    }

    private static void WriteModalResult(BinaryWriter w, ModalAnalysisResult res)
    {
        w.Write(res.IsSuccess);
        w.Write(res.Converged);
        w.Write(res.Iterations);
        w.Write(res.AppliedShift);
        WriteValidationResult(w, res.ValidationResult);
        WriteDiagnostics(w, res.Diagnostics);
        w.Write(res.TotalMassXKg);
        w.Write(res.TotalMassYKg);
        w.Write(res.TotalMassZKg);
        w.Write(res.CumulativeMassRatioX);
        w.Write(res.CumulativeMassRatioY);
        w.Write(res.CumulativeMassRatioZ);

        w.Write(res.Modes.Count);
        foreach (ModalModeResult mode in res.Modes)
        {
            w.Write(mode.ModeNumber);
            w.Write(mode.Eigenvalue);
            w.Write(mode.CircularFrequencyRadPerSec);
            w.Write(mode.FrequencyHz);
            w.Write(mode.PeriodSeconds);
            w.Write(mode.IsRigidBodyMode);
            w.Write(mode.ResidualNorm);
            w.Write(mode.ParticipationFactorX);
            w.Write(mode.ParticipationFactorY);
            w.Write(mode.ParticipationFactorZ);
            w.Write(mode.EffectiveModalMassXKg);
            w.Write(mode.EffectiveModalMassYKg);
            w.Write(mode.EffectiveModalMassZKg);
            w.Write(mode.MassParticipationRatioX);
            w.Write(mode.MassParticipationRatioY);
            w.Write(mode.MassParticipationRatioZ);
            WriteDisplacements(w, mode.ModeShape);
        }
    }

    private static ModalAnalysisResult ReadModalResult(BinaryReader r)
    {
        bool isSuccess = r.ReadBoolean();
        bool converged = r.ReadBoolean();
        int iterations = r.ReadInt32();
        double shift = r.ReadDouble();
        ModelValidationResult validation = ReadValidationResult(r);
        IReadOnlyList<SolverDiagnostic> diags = ReadDiagnostics(r);
        double totalMx = r.ReadDouble();
        double totalMy = r.ReadDouble();
        double totalMz = r.ReadDouble();
        double cumX = r.ReadDouble();
        double cumY = r.ReadDouble();
        double cumZ = r.ReadDouble();

        int modeCount = r.ReadInt32();
        var modes = new List<ModalModeResult>(modeCount);
        for (int i = 0; i < modeCount; i++)
        {
            modes.Add(new ModalModeResult
            {
                ModeNumber = r.ReadInt32(),
                Eigenvalue = r.ReadDouble(),
                CircularFrequencyRadPerSec = r.ReadDouble(),
                FrequencyHz = r.ReadDouble(),
                PeriodSeconds = r.ReadDouble(),
                IsRigidBodyMode = r.ReadBoolean(),
                ResidualNorm = r.ReadDouble(),
                ParticipationFactorX = r.ReadDouble(),
                ParticipationFactorY = r.ReadDouble(),
                ParticipationFactorZ = r.ReadDouble(),
                EffectiveModalMassXKg = r.ReadDouble(),
                EffectiveModalMassYKg = r.ReadDouble(),
                EffectiveModalMassZKg = r.ReadDouble(),
                MassParticipationRatioX = r.ReadDouble(),
                MassParticipationRatioY = r.ReadDouble(),
                MassParticipationRatioZ = r.ReadDouble(),
                ModeShape = ReadDisplacements(r),
            });
        }

        return new ModalAnalysisResult
        {
            IsSuccess = isSuccess,
            Converged = converged,
            Iterations = iterations,
            AppliedShift = shift,
            ValidationResult = validation,
            Diagnostics = diags,
            Modes = modes,
            TotalMassXKg = totalMx,
            TotalMassYKg = totalMy,
            TotalMassZKg = totalMz,
            CumulativeMassRatioX = cumX,
            CumulativeMassRatioY = cumY,
            CumulativeMassRatioZ = cumZ,
        };
    }

    private static void WriteBucklingResult(BinaryWriter w, LinearBucklingResult res)
    {
        w.Write(res.IsSuccess);
        w.Write(res.Converged);
        w.Write(res.Iterations);
        WriteString(w, res.ReferenceLoadId);
        WriteValidationResult(w, res.ValidationResult);
        WriteDiagnostics(w, res.Diagnostics);

        w.Write(res.Modes.Count);
        foreach (BucklingModeResult mode in res.Modes)
        {
            w.Write(mode.ModeNumber);
            w.Write(mode.LoadFactor);
            w.Write(mode.ResidualNorm);
            WriteDisplacements(w, mode.ModeShape);
        }
    }

    private static LinearBucklingResult ReadBucklingResult(BinaryReader r)
    {
        bool isSuccess = r.ReadBoolean();
        bool converged = r.ReadBoolean();
        int iterations = r.ReadInt32();
        string refId = ReadString(r);
        ModelValidationResult validation = ReadValidationResult(r);
        IReadOnlyList<SolverDiagnostic> diags = ReadDiagnostics(r);

        int modeCount = r.ReadInt32();
        var modes = new List<BucklingModeResult>(modeCount);
        for (int i = 0; i < modeCount; i++)
        {
            modes.Add(new BucklingModeResult
            {
                ModeNumber = r.ReadInt32(),
                LoadFactor = r.ReadDouble(),
                ResidualNorm = r.ReadDouble(),
                ModeShape = ReadDisplacements(r),
            });
        }

        return new LinearBucklingResult
        {
            IsSuccess = isSuccess,
            Converged = converged,
            Iterations = iterations,
            ReferenceLoadId = refId,
            ValidationResult = validation,
            Diagnostics = diags,
            Modes = modes,
        };
    }

    private static void WriteLoadCaseResult(BinaryWriter w, LoadCaseResult lc)
    {
        WriteString(w, lc.LoadCaseId);
        w.Write(lc.IsSuccess);
        w.Write(lc.RelativeResidualNorm);

        WriteDisplacements(w, lc.Displacements);

        w.Write(lc.Reactions.Count);
        foreach (SupportReaction rx in lc.Reactions.Values.OrderBy(v => v.NodeId, StringComparer.Ordinal))
        {
            WriteString(w, rx.NodeId);
            w.Write(rx.Fx.Newtons);
            w.Write(rx.Fy.Newtons);
            w.Write(rx.Fz.Newtons);
            w.Write(rx.Mx.NewtonMeters);
            w.Write(rx.My.NewtonMeters);
            w.Write(rx.Mz.NewtonMeters);
        }

        w.Write(lc.MemberResults.Count);
        foreach (MemberResult mr in lc.MemberResults.Values.OrderBy(v => v.MemberId, StringComparer.Ordinal))
        {
            WriteString(w, mr.MemberId);
            w.Write(mr.Length.Meters);

            MemberEndForces ef = mr.EndForces;
            w.Write(ef.FxI.Newtons);
            w.Write(ef.FyI.Newtons);
            w.Write(ef.FzI.Newtons);
            w.Write(ef.MxI.NewtonMeters);
            w.Write(ef.MyI.NewtonMeters);
            w.Write(ef.MzI.NewtonMeters);
            w.Write(ef.FxJ.Newtons);
            w.Write(ef.FyJ.Newtons);
            w.Write(ef.FzJ.Newtons);
            w.Write(ef.MxJ.NewtonMeters);
            w.Write(ef.MyJ.NewtonMeters);
            w.Write(ef.MzJ.NewtonMeters);

            w.Write(mr.Stations.Count);
            foreach (MemberStationResult st in mr.Stations)
            {
                w.Write(st.Position.Meters);
                w.Write(st.RelativePosition);
                w.Write(st.AxialForce.Newtons);
                w.Write(st.ShearY.Newtons);
                w.Write(st.ShearZ.Newtons);
                w.Write(st.Torsion.NewtonMeters);
                w.Write(st.MomentY.NewtonMeters);
                w.Write(st.MomentZ.NewtonMeters);
                w.Write(st.LocalU.Meters);
                w.Write(st.LocalV.Meters);
                w.Write(st.LocalW.Meters);
            }
        }

        WriteDiagnostics(w, lc.Diagnostics);

        w.Write(lc.ShellResults.Count);
        foreach (ShellElementResult sr in lc.ShellResults.Values.OrderBy(v => v.ShellId, StringComparer.Ordinal))
        {
            WriteString(w, sr.ShellId);
            w.Write((int)sr.ElementType);
            double thicknessM = sr.Thickness.Meters;
            w.Write(thicknessM);
            w.Write(sr.SurfaceArea.SquareMeters);
            WriteShellStressPointResultants(w, sr.Centroid);

            w.Write(sr.NodalPoints.Count);
            foreach (var kvp in sr.NodalPoints.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                WriteString(w, kvp.Key);
                WriteShellStressPointResultants(w, kvp.Value);
            }
        }
    }

    private static LoadCaseResult ReadLoadCaseResult(BinaryReader r)
    {
        string caseId = ReadString(r);
        bool isSuccess = r.ReadBoolean();
        double residual = r.ReadDouble();

        Dictionary<string, NodalDisplacement> displacements = ReadDisplacements(r);

        int rxCount = r.ReadInt32();
        var reactions = new Dictionary<string, SupportReaction>(rxCount, StringComparer.Ordinal);
        for (int i = 0; i < rxCount; i++)
        {
            string nodeId = ReadString(r);
            reactions[nodeId] = new SupportReaction(
                nodeId,
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()));
        }

        int memCount = r.ReadInt32();
        var memberResults = new Dictionary<string, MemberResult>(memCount, StringComparer.Ordinal);
        for (int i = 0; i < memCount; i++)
        {
            string memId = ReadString(r);
            Length len = Length.FromMeters(r.ReadDouble());
            var ef = new MemberEndForces(
                memId,
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Force.FromNewtons(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()),
                Moment.FromNewtonMeters(r.ReadDouble()));

            int stCount = r.ReadInt32();
            var stations = new List<MemberStationResult>(stCount);
            for (int s = 0; s < stCount; s++)
            {
                stations.Add(new MemberStationResult(
                    Length.FromMeters(r.ReadDouble()),
                    r.ReadDouble(),
                    Force.FromNewtons(r.ReadDouble()),
                    Force.FromNewtons(r.ReadDouble()),
                    Force.FromNewtons(r.ReadDouble()),
                    Moment.FromNewtonMeters(r.ReadDouble()),
                    Moment.FromNewtonMeters(r.ReadDouble()),
                    Moment.FromNewtonMeters(r.ReadDouble()),
                    Length.FromMeters(r.ReadDouble()),
                    Length.FromMeters(r.ReadDouble()),
                    Length.FromMeters(r.ReadDouble())));
            }

            memberResults[memId] = new MemberResult(memId, len, ef, stations);
        }

        IReadOnlyList<SolverDiagnostic> diagnostics = ReadDiagnostics(r);

        int shellCount = r.ReadInt32();
        var shellResults = new Dictionary<string, ShellElementResult>(shellCount, StringComparer.Ordinal);
        for (int i = 0; i < shellCount; i++)
        {
            string shellId = ReadString(r);
            var elemType = (ShellElementType)r.ReadInt32();
            double thicknessM = r.ReadDouble();
            Area area = Area.FromSquareMeters(r.ReadDouble());
            ShellStressPoint centroid = ReadShellStressPointResultants(r, thicknessM);

            int cornerCount = r.ReadInt32();
            var nodalPoints = new Dictionary<string, ShellStressPoint>(cornerCount, StringComparer.Ordinal);
            for (int c = 0; c < cornerCount; c++)
            {
                string nid = ReadString(r);
                nodalPoints[nid] = ReadShellStressPointResultants(r, thicknessM);
            }

            shellResults[shellId] = new ShellElementResult(
                shellId,
                elemType,
                Length.FromMeters(thicknessM),
                area,
                centroid,
                nodalPoints);
        }

        return new LoadCaseResult(
            caseId,
            isSuccess,
            residual,
            displacements,
            reactions,
            memberResults,
            diagnostics,
            shellResults);
    }

    private static void WriteDisplacements(BinaryWriter w, IReadOnlyDictionary<string, NodalDisplacement> map)
    {
        w.Write(map.Count);
        foreach (NodalDisplacement d in map.Values.OrderBy(v => v.NodeId, StringComparer.Ordinal))
        {
            WriteString(w, d.NodeId);
            w.Write(d.Dx.Meters);
            w.Write(d.Dy.Meters);
            w.Write(d.Dz.Meters);
            w.Write(d.Rx.Radians);
            w.Write(d.Ry.Radians);
            w.Write(d.Rz.Radians);
        }
    }

    private static Dictionary<string, NodalDisplacement> ReadDisplacements(BinaryReader r)
    {
        int count = r.ReadInt32();
        var dict = new Dictionary<string, NodalDisplacement>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string nid = ReadString(r);
            dict[nid] = new NodalDisplacement(
                nid,
                Length.FromMeters(r.ReadDouble()),
                Length.FromMeters(r.ReadDouble()),
                Length.FromMeters(r.ReadDouble()),
                Angle.FromRadians(r.ReadDouble()),
                Angle.FromRadians(r.ReadDouble()),
                Angle.FromRadians(r.ReadDouble()));
        }

        return dict;
    }

    private static void WriteShellStressPointResultants(BinaryWriter w, ShellStressPoint pt)
    {
        w.Write(pt.MembraneNxx);
        w.Write(pt.MembraneNyy);
        w.Write(pt.MembraneNxy);
        w.Write(pt.MomentMx);
        w.Write(pt.MomentMy);
        w.Write(pt.MomentMxy);
        w.Write(pt.ShearVxz);
        w.Write(pt.ShearVyz);
    }

    private static ShellStressPoint ReadShellStressPointResultants(BinaryReader r, double thicknessMeters) =>
        ShellStressPoint.FromSectionResultants(
            nxx: r.ReadDouble(),
            nyy: r.ReadDouble(),
            nxy: r.ReadDouble(),
            mxx: r.ReadDouble(),
            myy: r.ReadDouble(),
            mxy: r.ReadDouble(),
            vxz: r.ReadDouble(),
            vyz: r.ReadDouble(),
            thicknessMeters: thicknessMeters);

    private static void WriteValidationResult(BinaryWriter w, ModelValidationResult validation)
    {
        w.Write(validation.Issues.Count);
        foreach (ModelValidationIssue issue in validation.Issues)
        {
            w.Write((int)issue.Severity);
            WriteString(w, issue.Code);
            WriteNullableString(w, issue.EntityId);
            WriteString(w, issue.Message);
        }
    }

    private static ModelValidationResult ReadValidationResult(BinaryReader r)
    {
        int count = r.ReadInt32();
        var issues = new List<ModelValidationIssue>(count);
        for (int i = 0; i < count; i++)
        {
            issues.Add(new ModelValidationIssue(
                (ValidationSeverity)r.ReadInt32(),
                ReadString(r),
                ReadNullableString(r),
                ReadString(r)));
        }

        return new ModelValidationResult(issues);
    }

    private static void WriteDiagnostics(BinaryWriter w, IReadOnlyList<SolverDiagnostic> diagnostics)
    {
        w.Write(diagnostics.Count);
        foreach (SolverDiagnostic d in diagnostics)
        {
            w.Write(d.OriginalDofIndex);
            w.Write(d.PermutedDofIndex);
            WriteNullableString(w, d.NodeId);
            w.Write(d.Dof.HasValue);
            if (d.Dof.HasValue)
            {
                w.Write((int)d.Dof.Value);
            }

            w.Write(d.PivotValue);
            w.Write(d.OriginalDiagonal);
            w.Write(d.RelativePivotRatio);
            w.Write((int)d.Kind);
            WriteString(w, d.Message);
        }
    }

    private static IReadOnlyList<SolverDiagnostic> ReadDiagnostics(BinaryReader r)
    {
        int count = r.ReadInt32();
        var list = new List<SolverDiagnostic>(count);
        for (int i = 0; i < count; i++)
        {
            int orig = r.ReadInt32();
            int perm = r.ReadInt32();
            string? nodeId = ReadNullableString(r);
            StructuralDof? dof = r.ReadBoolean() ? (StructuralDof)r.ReadInt32() : null;
            double pivot = r.ReadDouble();
            double diag = r.ReadDouble();
            double ratio = r.ReadDouble();
            var kind = (InstabilityKind)r.ReadInt32();
            string msg = ReadString(r);
            list.Add(new SolverDiagnostic(orig, perm, nodeId, dof, pivot, diag, ratio, kind, msg));
        }

        return list;
    }

    private static void ValidateHeader(BinaryReader r)
    {
        uint magic = r.ReadUInt32();
        if (magic != MagicNumber)
        {
            throw new InvalidDataException($"Invalid SaaSFEA binary payload header 0x{magic:X8}.");
        }

        int version = r.ReadInt32();
        if (version != FormatVersion)
        {
            throw new InvalidDataException($"Unsupported SaaSFEA binary payload version {version}.");
        }
    }

    private static void WriteString(BinaryWriter w, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        w.Write(bytes.Length);
        w.Write(bytes);
    }

    private static string ReadString(BinaryReader r)
    {
        int byteCount = r.ReadInt32();
        if (byteCount == 0)
        {
            return string.Empty;
        }

        byte[] bytes = r.ReadBytes(byteCount);
        return Encoding.UTF8.GetString(bytes);
    }

    private static void WriteNullableString(BinaryWriter w, string? value)
    {
        w.Write(value is not null);
        if (value is not null)
        {
            WriteString(w, value);
        }
    }

    private static string? ReadNullableString(BinaryReader r) =>
        r.ReadBoolean() ? ReadString(r) : null;
}
