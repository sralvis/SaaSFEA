// Dedicated ES Module Web Worker booting its own headless .NET WebAssembly runtime
// so FEA matrix assembly, sparse LDL^T factorization, nonlinear iteration, and eigensolvers
// execute off the main thread without blocking 60fps Blazor UI or Three.js rendering.

// CRITICAL: Set dotnetSidecar BEFORE importing dotnet.js so .NET does not misinterpret
// worker startup as a pthread sidecar waiting for window globals, and NEVER assign self.onmessage.
globalThis.dotnetSidecar = true;

let exportsPromise = null;
let activeJobId = "";

async function ensureRuntimeExports(dotnetJsUrl) {
    if (exportsPromise) {
        return exportsPromise;
    }

    exportsPromise = (async () => {
        const resolvedUrl = dotnetJsUrl || new URL("../_framework/dotnet.js", import.meta.url).href;
        const { dotnet } = await import(resolvedUrl);

        const runtime = await dotnet.create();
        runtime.setModuleImports("solverWorker", {
            postProgressBytes: (progressBytes) => {
                // Copy out of any WASM heap view into a tight standalone ArrayBuffer before transferring
                const copy = new Uint8Array(progressBytes);
                if (typeof progressBytes?.dispose === "function") {
                    progressBytes.dispose();
                }
                self.postMessage(
                    {
                        type: "progress",
                        jobId: activeJobId,
                        buffer: copy.buffer,
                    },
                    [copy.buffer]
                );
            },
        });

        const exports = await runtime.getAssemblyExports("SaaSFEA.Web.dll");
        return exports.SaaSFEA.Web.Services.SolverWorkerEntrypoint;
    })();

    return exportsPromise;
}

self.addEventListener("message", async (event) => {
    const msg = event.data;
    if (!msg || !msg.type) {
        return;
    }

    if (msg.type === "warmup") {
        try {
            await ensureRuntimeExports(msg.dotnetUrl);
            self.postMessage({ type: "ready" });
        } catch (err) {
            self.postMessage({
                type: "error",
                jobId: "",
                message: err?.message || String(err),
            });
        }
        return;
    }

    if (msg.type === "run") {
        const jobId = String(msg.jobId || "");
        activeJobId = jobId;
        try {
            const entrypoint = await ensureRuntimeExports(msg.dotnetUrl);
            const requestBytes = new Uint8Array(msg.buffer);
            const rawResult = entrypoint.ExecuteJob(requestBytes);

            // Always copy to an independent compact Uint8Array so transferring its buffer
            // never risks detaching WebAssembly.Memory on views/spans.
            const resultCopy = new Uint8Array(rawResult);
            if (typeof rawResult?.dispose === "function") {
                rawResult.dispose();
            }

            self.postMessage(
                {
                    type: "result",
                    jobId,
                    buffer: resultCopy.buffer,
                },
                [resultCopy.buffer]
            );
        } catch (err) {
            self.postMessage({
                type: "error",
                jobId,
                message: err?.message || String(err),
            });
        } finally {
            if (activeJobId === jobId) {
                activeJobId = "";
            }
        }
    }
});
