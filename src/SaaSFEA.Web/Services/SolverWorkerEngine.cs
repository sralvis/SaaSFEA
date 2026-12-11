using System.Diagnostics;
using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Solvers.Nonlinear;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Platform-agnostic solver orchestrator executed inside the Web Worker (and unit-tested directly on desktop <c>net10.0</c>).
/// Runs linear static, nonlinear P-Delta / gap, modal dynamic, and linear buckling analyses, emitting live convergence telemetry.
/// </summary>
public static class SolverWorkerEngine
{
    /// <summary>
    /// Executes a complete structural analysis request synchronously on the calling thread,
    /// invoking <paramref name="onProgress"/> as load cases and iterations advance.
    /// </summary>
    public static SolverExecutionOutcome ExecuteRequest(
        SolverExecutionRequest request,
        Action<SolverProgressUpdate>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sw = Stopwatch.StartNew();
        var convergenceLogs = new List<ConvergenceLogEntry>();

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            EmitProgress(
                onProgress,
                request.JobId,
                stage: "Deserializing Model",
                percent: 4.0,
                caseId: string.Empty,
                isCombination: false,
                caseIndex: 0,
                totalCases: 0,
                iteration: 0,
                maxIterations: 0,
                relDisp: 0.0,
                relAxial: 0.0,
                statusChanges: 0,
                converged: false,
                message: "Parsing structural model in Web Worker...");

            WorkspaceSnapshot snapshot = ModelSerializationService.Deserialize(request.ModelJson);
            StructuralModel model = snapshot.Model;

            LinearStaticAnalysisResult? linearResult = null;
            NonlinearAnalysisResult? nonlinearResult = null;
            ModalAnalysisResult? modalResult = null;
            LinearBucklingResult? bucklingResult = null;

            bool runSecondaryModal = request.AlsoRunModal && request.RunMode is SolverRunMode.LinearStatic or SolverRunMode.NonlinearPDelta;
            bool runSecondaryBuckling = request.AlsoRunBuckling && request.RunMode is SolverRunMode.LinearStatic or SolverRunMode.NonlinearPDelta;
            double staticEndPercent = (runSecondaryModal || runSecondaryBuckling) ? 68.0 : 96.0;

            if (request.RunMode == SolverRunMode.LinearStatic)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EmitProgress(
                    onProgress,
                    request.JobId,
                    stage: "Linear Static Solve",
                    percent: 22.0,
                    caseId: string.Empty,
                    isCombination: false,
                    caseIndex: 0,
                    totalCases: model.LoadCases.Count + model.LoadCombinations.Count,
                    iteration: 1,
                    maxIterations: 1,
                    relDisp: 0.0,
                    relAxial: 0.0,
                    statusChanges: 0,
                    converged: false,
                    message: $"Assembling & factorizing stiffness matrix ({model.Nodes.Count} nodes, {model.Members.Count} members, {model.Shells.Count} shells)...");

                linearResult = LinearStaticSolver.Solve(
                    model,
                    new LinearStaticOptions { Dimension = request.Dimension });

                RecordLinearLogs(linearResult, convergenceLogs);

                EmitProgress(
                    onProgress,
                    request.JobId,
                    stage: "Linear Static Solve",
                    percent: staticEndPercent,
                    caseId: string.Empty,
                    isCombination: false,
                    caseIndex: model.LoadCases.Count + model.LoadCombinations.Count,
                    totalCases: model.LoadCases.Count + model.LoadCombinations.Count,
                    iteration: 1,
                    maxIterations: 1,
                    relDisp: 0.0,
                    relAxial: 0.0,
                    statusChanges: 0,
                    converged: linearResult.IsSuccess,
                    message: linearResult.IsSuccess
                        ? $"Linear static solve completed ({linearResult.LoadCaseResults.Count} cases, {linearResult.LoadCombinationResults.Count} combos)."
                        : "Linear static solve reported errors.");
            }
            else if (request.RunMode == SolverRunMode.NonlinearPDelta)
            {
                NonlinearSolverOptions coreOpts = request.NonlinearConfig.ToCoreOptions(request.Dimension);
                nonlinearResult = NonlinearStaticSolver.Solve(
                    model,
                    coreOpts,
                    report =>
                    {
                        double caseSpan = (staticEndPercent - 8.0) / Math.Max(1, report.TotalCases);
                        double iterFrac = report.Converged
                            ? 1.0
                            : Math.Min(0.95, report.Iteration / (double)Math.Max(1, Math.Min(report.MaxIterations, 12)));
                        double pct = 8.0 + ((report.CaseIndex - 1 + iterFrac) * caseSpan);

                        string note = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} Iter {1}: dU={2:E2}, dN={3:E2}, flips={4}{5}",
                            report.CaseId,
                            report.Iteration,
                            report.RelativeDisplacementChange,
                            report.RelativeAxialForceChange,
                            report.ActiveStatusChanges,
                            report.Converged ? " [CONVERGED]" : string.Empty);

                        EmitProgress(
                            onProgress,
                            request.JobId,
                            stage: coreOpts.EnablePDelta ? "P-Delta & Nonlinear Solve" : "Nonlinear T/C Solve",
                            percent: Math.Clamp(pct, 8.0, staticEndPercent),
                            caseId: report.CaseId,
                            isCombination: report.IsCombination,
                            caseIndex: report.CaseIndex,
                            totalCases: report.TotalCases,
                            iteration: report.Iteration,
                            maxIterations: report.MaxIterations,
                            relDisp: report.RelativeDisplacementChange,
                            relAxial: report.RelativeAxialForceChange,
                            statusChanges: report.ActiveStatusChanges,
                            converged: report.Converged,
                            message: note);
                    },
                    cancellationToken);

                RecordNonlinearLogs(nonlinearResult, convergenceLogs);
                linearResult = BuildLinearViewFromNonlinear(nonlinearResult);
            }

            if (request.RunMode == SolverRunMode.ModalOnly || runSecondaryModal)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double startPct = request.RunMode == SolverRunMode.ModalOnly ? 20.0 : 72.0;
                double endPct = (runSecondaryBuckling && request.RunMode != SolverRunMode.ModalOnly) ? 84.0 : 96.0;

                EmitProgress(
                    onProgress,
                    request.JobId,
                    stage: "Modal Eigenvalue Extraction",
                    percent: startPct,
                    caseId: "MODAL",
                    isCombination: false,
                    caseIndex: 1,
                    totalCases: 1,
                    iteration: 0,
                    maxIterations: request.ModalConfig.MaxIterations,
                    relDisp: 0.0,
                    relAxial: 0.0,
                    statusChanges: 0,
                    converged: false,
                    message: $"Extracting {request.ModalConfig.ModeCount} natural vibration modes ({request.ModalConfig.SolverMethod}, {request.ModalConfig.MassFormulation} mass)...");

                modalResult = ModalAnalysisSolver.Solve(
                    model,
                    request.ModalConfig.ToCoreOptions(request.Dimension));

                RecordModalLogs(modalResult, convergenceLogs);

                EmitProgress(
                    onProgress,
                    request.JobId,
                    stage: "Modal Eigenvalue Extraction",
                    percent: endPct,
                    caseId: "MODAL",
                    isCombination: false,
                    caseIndex: 1,
                    totalCases: 1,
                    iteration: modalResult.Iterations,
                    maxIterations: request.ModalConfig.MaxIterations,
                    relDisp: 0.0,
                    relAxial: 0.0,
                    statusChanges: 0,
                    converged: modalResult.Converged,
                    message: modalResult.IsSuccess && modalResult.Modes.Count > 0
                        ? $"Extracted {modalResult.Modes.Count} modes (f1 = {modalResult.Modes[0].FrequencyHz:F3} Hz)."
                        : "Modal eigenvalue solve finished with diagnostics.");
            }

            if (request.RunMode == SolverRunMode.BucklingOnly || runSecondaryBuckling)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double startPct = request.RunMode == SolverRunMode.BucklingOnly ? 20.0 : 86.0;

                string refLoadId = ResolveReferenceLoadId(model, request.BucklingConfig.ReferenceLoadId);
                if (string.IsNullOrWhiteSpace(refLoadId))
                {
                    bucklingResult = new LinearBucklingResult
                    {
                        IsSuccess = false,
                        Converged = false,
                        Iterations = 0,
                        ReferenceLoadId = string.Empty,
                        ValidationResult = StructuralModelValidator.Validate(model),
                        Diagnostics = [],
                        Modes = [],
                    };
                    convergenceLogs.Add(new ConvergenceLogEntry(
                        "BUCKLING",
                        IsCombination: false,
                        Iteration: 0,
                        RelativeDisplacementChange: 0.0,
                        RelativeAxialForceChange: 0.0,
                        ActiveStatusChanges: 0,
                        Converged: false,
                        StatusNote: "No primary load case or combination defined for reference buckling load."));
                }
                else
                {
                    EmitProgress(
                        onProgress,
                        request.JobId,
                        stage: "Linear Buckling Analysis",
                        percent: startPct,
                        caseId: refLoadId,
                        isCombination: false,
                        caseIndex: 1,
                        totalCases: 1,
                        iteration: 0,
                        maxIterations: request.BucklingConfig.MaxIterations,
                        relDisp: 0.0,
                        relAxial: 0.0,
                        statusChanges: 0,
                        converged: false,
                        message: $"Solving linear buckling eigenproblem under reference load '{refLoadId}'...");

                    bucklingResult = LinearBucklingSolver.Solve(
                        model,
                        refLoadId,
                        request.BucklingConfig.ToCoreOptions(request.Dimension));

                    RecordBucklingLogs(bucklingResult, convergenceLogs);
                }
            }

            sw.Stop();
            EmitProgress(
                onProgress,
                request.JobId,
                stage: "Complete",
                percent: 100.0,
                caseId: string.Empty,
                isCombination: false,
                caseIndex: 0,
                totalCases: 0,
                iteration: 0,
                maxIterations: 0,
                relDisp: 0.0,
                relAxial: 0.0,
                statusChanges: 0,
                converged: true,
                message: $"Completed in {sw.Elapsed.TotalMilliseconds:F0} ms.");

            return new SolverExecutionOutcome
            {
                JobId = request.JobId,
                Status = SolverExecutionStatus.Completed,
                RunMode = request.RunMode,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                LinearResult = linearResult,
                NonlinearResult = nonlinearResult,
                ModalResult = modalResult,
                BucklingResult = bucklingResult,
                ConvergenceLogs = convergenceLogs,
            };
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            return new SolverExecutionOutcome
            {
                JobId = request.JobId,
                Status = SolverExecutionStatus.Cancelled,
                RunMode = request.RunMode,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                ErrorMessage = "Analysis cancelled by user.",
                ConvergenceLogs = convergenceLogs,
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new SolverExecutionOutcome
            {
                JobId = request.JobId,
                Status = SolverExecutionStatus.Failed,
                RunMode = request.RunMode,
                ElapsedMilliseconds = sw.Elapsed.TotalMilliseconds,
                ErrorMessage = ex.Message,
                ConvergenceLogs = convergenceLogs,
            };
        }
    }

    private static string ResolveReferenceLoadId(StructuralModel model, string requestedId)
    {
        if (!string.IsNullOrWhiteSpace(requestedId) &&
            (model.LoadCases.ContainsKey(requestedId) || model.LoadCombinations.ContainsKey(requestedId)))
        {
            return requestedId;
        }

        return model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault()
            ?? model.LoadCombinations.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault()
            ?? string.Empty;
    }

    private static LinearStaticAnalysisResult BuildLinearViewFromNonlinear(NonlinearAnalysisResult nl)
    {
        var cases = nl.LoadCaseResults.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.Result,
            StringComparer.Ordinal);
        var combos = nl.LoadCombinationResults.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.Result,
            StringComparer.Ordinal);
        var firstDiagnostics = cases.Values.FirstOrDefault()?.Diagnostics
            ?? combos.Values.FirstOrDefault()?.Diagnostics
            ?? [];

        return new LinearStaticAnalysisResult(
            nl.IsSuccess,
            nl.ValidationResult,
            firstDiagnostics,
            OriginalBandwidth: 0,
            ReorderedBandwidth: 0,
            FactorNonZeroCount: 0,
            cases,
            combos);
    }

    private static void RecordLinearLogs(LinearStaticAnalysisResult res, List<ConvergenceLogEntry> logs)
    {
        foreach (LoadCaseResult lc in res.LoadCaseResults.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            logs.Add(new ConvergenceLogEntry(
                lc.LoadCaseId,
                IsCombination: false,
                Iteration: 1,
                RelativeDisplacementChange: 0.0,
                RelativeAxialForceChange: 0.0,
                ActiveStatusChanges: 0,
                Converged: lc.IsSuccess,
                StatusNote: string.Format(
                    CultureInfo.InvariantCulture,
                    "Direct sparse LDL^T | residual {0:E2}",
                    lc.RelativeResidualNorm)));
        }

        foreach (LoadCaseResult combo in res.LoadCombinationResults.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            logs.Add(new ConvergenceLogEntry(
                combo.LoadCaseId,
                IsCombination: true,
                Iteration: 1,
                RelativeDisplacementChange: 0.0,
                RelativeAxialForceChange: 0.0,
                ActiveStatusChanges: 0,
                Converged: combo.IsSuccess,
                StatusNote: string.Format(
                    CultureInfo.InvariantCulture,
                    "Linear superposition combo | residual {0:E2}",
                    combo.RelativeResidualNorm)));
        }
    }

    private static void RecordNonlinearLogs(NonlinearAnalysisResult res, List<ConvergenceLogEntry> logs)
    {
        AppendNonlinearGroup(res.LoadCaseResults, isCombination: false, logs);
        AppendNonlinearGroup(res.LoadCombinationResults, isCombination: true, logs);
    }

    private static void AppendNonlinearGroup(
        IReadOnlyDictionary<string, NonlinearLoadCaseResult> group,
        bool isCombination,
        List<ConvergenceLogEntry> logs)
    {
        foreach (NonlinearLoadCaseResult item in group.Values.OrderBy(c => c.LoadCaseId, StringComparer.Ordinal))
        {
            int count = item.IterationHistory.Count;
            for (int i = 0; i < count; i++)
            {
                NonlinearIterationRecord rec = item.IterationHistory[i];
                bool isLast = i == count - 1;
                bool iterConverged = isLast && item.Converged;
                string note = iterConverged
                    ? "Converged"
                    : isLast && !item.IsSuccess
                        ? (item.Result.Diagnostics.FirstOrDefault()?.Message ?? "Solver stopped / non-convergent")
                        : rec.ActiveStatusChanges > 0
                            ? $"T/C status update ({rec.ActiveStatusChanges} flip{(rec.ActiveStatusChanges == 1 ? "" : "s")})"
                            : "P-Delta geometric stiffness update";

                logs.Add(new ConvergenceLogEntry(
                    item.LoadCaseId,
                    isCombination,
                    rec.Iteration,
                    rec.RelativeDisplacementChange,
                    rec.RelativeAxialForceChange,
                    rec.ActiveStatusChanges,
                    iterConverged,
                    note));
            }
        }
    }

    private static void RecordModalLogs(ModalAnalysisResult res, List<ConvergenceLogEntry> logs)
    {
        string note = res.Modes.Count > 0
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0} mode(s), f1 = {1:F4} Hz, cumMass X/Y/Z = {2:P1}/{3:P1}/{4:P1}",
                res.Modes.Count,
                res.Modes[0].FrequencyHz,
                res.CumulativeMassRatioX,
                res.CumulativeMassRatioY,
                res.CumulativeMassRatioZ)
            : res.Diagnostics.FirstOrDefault()?.Message ?? "Modal extraction finished without modes.";

        logs.Add(new ConvergenceLogEntry(
            "MODAL",
            IsCombination: false,
            Iteration: res.Iterations,
            RelativeDisplacementChange: 0.0,
            RelativeAxialForceChange: 0.0,
            ActiveStatusChanges: 0,
            Converged: res.Converged,
            StatusNote: note));
    }

    private static void RecordBucklingLogs(LinearBucklingResult res, List<ConvergenceLogEntry> logs)
    {
        string note = res.Modes.Count > 0
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0} buckling mode(s) under '{1}', lambda_cr1 = {2:F4}",
                res.Modes.Count,
                res.ReferenceLoadId,
                res.Modes[0].LoadFactor)
            : res.Diagnostics.FirstOrDefault()?.Message ?? $"Buckling analysis under '{res.ReferenceLoadId}' finished without modes.";

        logs.Add(new ConvergenceLogEntry(
            $"BUCKLING ({res.ReferenceLoadId})",
            IsCombination: false,
            Iteration: res.Iterations,
            RelativeDisplacementChange: 0.0,
            RelativeAxialForceChange: 0.0,
            ActiveStatusChanges: 0,
            Converged: res.Converged,
            StatusNote: note));
    }

    private static void EmitProgress(
        Action<SolverProgressUpdate>? onProgress,
        string jobId,
        string stage,
        double percent,
        string caseId,
        bool isCombination,
        int caseIndex,
        int totalCases,
        int iteration,
        int maxIterations,
        double relDisp,
        double relAxial,
        int statusChanges,
        bool converged,
        string message)
    {
        onProgress?.Invoke(new SolverProgressUpdate(
            jobId,
            stage,
            percent,
            caseId,
            isCombination,
            caseIndex,
            totalCases,
            iteration,
            maxIterations,
            relDisp,
            relAxial,
            statusChanges,
            converged,
            message));
    }
}
