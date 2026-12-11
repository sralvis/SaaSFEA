using Microsoft.JSInterop;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Browser Web Worker implementation of <see cref="ISolverBridge"/> connecting Blazor UI to
/// <c>./js/solverWorkerBridge.js</c> with binary <c>ArrayBuffer</c> transfers and instant termination-based cancellation.
/// </summary>
public sealed class BrowserSolverWorkerBridge : ISolverBridge, IAsyncDisposable
{
    private readonly IJSRuntime _js;
    private IJSObjectReference? _module;

    /// <summary>
    /// Initializes a new <see cref="BrowserSolverWorkerBridge"/> using Blazor JS interop.
    /// </summary>
    public BrowserSolverWorkerBridge(IJSRuntime js)
    {
        _js = js ?? throw new ArgumentNullException(nameof(js));
    }

    /// <inheritdoc />
    public bool UsesDedicatedWorker => true;

    /// <inheritdoc />
    public async Task<SolverExecutionOutcome> ExecuteAsync(
        SolverExecutionRequest request,
        Action<SolverProgressUpdate>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        byte[] requestBytes = WorkerSolverBinaryCodec.EncodeRequest(request);
        IJSObjectReference module = await GetModuleAsync(cancellationToken).ConfigureAwait(false);

        bool supported = await module.InvokeAsync<bool>("isWorkerSupported", cancellationToken).ConfigureAwait(false);
        if (!supported)
        {
            return SolverWorkerEngine.ExecuteRequest(request, onProgress, cancellationToken);
        }

        var callbackSink = new ProgressCallbackSink(onProgress);
        using var dotNetRef = DotNetObjectReference.Create(callbackSink);

        using CancellationTokenRegistration cancelReg = cancellationToken.Register(() =>
        {
            _ = CancelWorkerInternalAsync(module);
        });

        try
        {
            byte[] resultBytes = await module.InvokeAsync<byte[]>(
                "runSolverJob",
                cancellationToken,
                requestBytes,
                dotNetRef).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested || resultBytes.Length == 0)
            {
                return CreateCancelledOutcome(request);
            }

            return WorkerSolverBinaryCodec.DecodeOutcome(resultBytes);
        }
        catch (OperationCanceledException)
        {
            await CancelWorkerInternalAsync(module).ConfigureAwait(false);
            return CreateCancelledOutcome(request);
        }
        catch (JSException jsEx) when (cancellationToken.IsCancellationRequested)
        {
            await CancelWorkerInternalAsync(module).ConfigureAwait(false);
            _ = jsEx;
            return CreateCancelledOutcome(request);
        }
    }

    private async Task<IJSObjectReference> GetModuleAsync(CancellationToken ct)
    {
        if (_module is not null)
        {
            return _module;
        }

        _module = await _js.InvokeAsync<IJSObjectReference>(
            "import",
            ct,
            "./js/solverWorkerBridge.js").ConfigureAwait(false);
        return _module;
    }

    private static async Task CancelWorkerInternalAsync(IJSObjectReference module)
    {
        try
        {
            await module.InvokeAsync<bool>("cancelSolverJob").ConfigureAwait(false);
        }
        catch
        {
            // Worker already terminated or disposed
        }
    }

    private static SolverExecutionOutcome CreateCancelledOutcome(SolverExecutionRequest request) =>
        new()
        {
            JobId = request.JobId,
            Status = SolverExecutionStatus.Cancelled,
            RunMode = request.RunMode,
            ElapsedMilliseconds = 0.0,
            ErrorMessage = "Analysis cancelled by user.",
        };

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore disposal exceptions on browser shutdown
            }

            _module = null;
        }
    }

    private sealed class ProgressCallbackSink
    {
        private readonly Action<SolverProgressUpdate>? _onProgress;

        public ProgressCallbackSink(Action<SolverProgressUpdate>? onProgress)
        {
            _onProgress = onProgress;
        }

        [JSInvokable]
        public Task OnWorkerProgress(byte[] progressBytes)
        {
            if (_onProgress is not null && progressBytes is { Length: > 0 })
            {
                SolverProgressUpdate update = WorkerSolverBinaryCodec.DecodeProgress(progressBytes);
                _onProgress(update);
            }

            return Task.CompletedTask;
        }
    }
}
