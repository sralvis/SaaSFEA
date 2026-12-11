using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Browser Web Worker JavaScript interop entrypoint invoked inside the dedicated worker <c>.NET</c> runtime.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class SolverWorkerEntrypoint
{
    /// <summary>
    /// Executes a binary-encoded solver request in the Web Worker and returns the binary-encoded outcome.
    /// </summary>
    /// <param name="requestBytes">Serialized binary request produced by <see cref="WorkerSolverBinaryCodec.EncodeRequest"/>.</param>
    /// <returns>Serialized binary outcome decoded via <see cref="WorkerSolverBinaryCodec.DecodeOutcome"/>.</returns>
    [JSExport]
    public static byte[] ExecuteJob(byte[] requestBytes)
    {
        SolverExecutionRequest request = WorkerSolverBinaryCodec.DecodeRequest(requestBytes);
        SolverExecutionOutcome outcome = SolverWorkerEngine.ExecuteRequest(
            request,
            onProgress: update =>
            {
                byte[] progressBytes = WorkerSolverBinaryCodec.EncodeProgress(update);
                PostProgressBytes(progressBytes);
            },
            CancellationToken.None);

        return WorkerSolverBinaryCodec.EncodeOutcome(outcome);
    }

    [JSImport("postProgressBytes", "solverWorker")]
    internal static partial void PostProgressBytes(byte[] progressBytes);
}
