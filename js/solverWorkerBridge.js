// Main-thread ES module orchestrating the dedicated FEA solver Web Worker,
// resolving fingerprinted .NET runtime URLs from the document importmap,
// transferring packed binary ArrayBuffers with zero JSON float bloat, and handling hard termination cancel.

let worker = null;
let readyPromise = null;
let activeJob = null;

function resolveDotnetModuleUrl() {
    const importMapScripts = document.querySelectorAll('script[type="importmap"]');
    for (const script of importMapScripts) {
        try {
            const parsed = JSON.parse(script.textContent || "{}");
            const imports = parsed?.imports || {};
            for (const [key, value] of Object.entries(imports)) {
                if (typeof value === "string" && /(^|\/)dotnet\.js$/i.test(key)) {
                    return new URL(value, document.baseURI).href;
                }
            }
        } catch {
            // Fall through to default base-relative lookup
        }
    }

    return new URL("_framework/dotnet.js", document.baseURI).href;
}

function resolveWorkerScriptUrl() {
    return new URL("./solverWorker.js", import.meta.url).href;
}

function resetWorkerState(terminate) {
    if (terminate && worker) {
        try {
            worker.terminate();
        } catch {
            // Ignore termination errors
        }
    }
    worker = null;
    readyPromise = null;
}

function ensureWorker() {
    if (worker && readyPromise) {
        return { worker, readyPromise };
    }

    const w = new Worker(resolveWorkerScriptUrl(), { type: "module" });
    const dotnetUrl = resolveDotnetModuleUrl();

    const p = new Promise((resolve, reject) => {
        const onInitMessage = (event) => {
            const msg = event.data;
            if (!msg) return;
            if (msg.type === "ready") {
                w.removeEventListener("message", onInitMessage);
                resolve();
            } else if (msg.type === "error" && !msg.jobId) {
                w.removeEventListener("message", onInitMessage);
                reject(new Error(msg.message || "Failed to initialize FEA Web Worker runtime."));
            }
        };
        w.addEventListener("message", onInitMessage);
        w.addEventListener("error", (ev) => {
            const msg = ev?.message || "Unhandled Web Worker error.";
            if (activeJob) {
                const job = activeJob;
                activeJob = null;
                resetWorkerState(true);
                job.reject(new Error(msg));
            } else {
                resetWorkerState(true);
                reject(new Error(msg));
            }
        });
        w.postMessage({ type: "warmup", dotnetUrl });
    });

    worker = w;
    readyPromise = p;

    w.addEventListener("message", (event) => {
        const msg = event.data;
        if (!msg || !msg.type) {
            return;
        }

        if (msg.type === "progress" && activeJob && msg.jobId === activeJob.jobId) {
            const progressCopy = new Uint8Array(msg.buffer);
            if (activeJob.progressCallback) {
                Promise.resolve(
                    activeJob.progressCallback.invokeMethodAsync("OnWorkerProgress", progressCopy)
                ).catch(() => {});
            }
            return;
        }

        if (msg.type === "result" && activeJob && msg.jobId === activeJob.jobId) {
            const job = activeJob;
            activeJob = null;
            job.resolve(new Uint8Array(msg.buffer));
            return;
        }

        if (msg.type === "error" && activeJob && (!msg.jobId || msg.jobId === activeJob.jobId)) {
            const job = activeJob;
            activeJob = null;
            job.reject(new Error(msg.message || "Solver Web Worker failed."));
        }
    });

    return { worker: w, readyPromise: p };
}

/**
 * Returns whether the browser supports ES Module Dedicated Web Workers.
 */
export function isWorkerSupported() {
    return typeof Worker !== "undefined";
}

/**
 * Starts or reuses the dedicated Web Worker runtime in the background before the first solve.
 */
export async function warmupWorker() {
    if (!isWorkerSupported()) {
        return false;
    }
    const handle = ensureWorker();
    await handle.readyPromise;
    return true;
}

/**
 * Dispatches a packed binary request to the Web Worker using a transferable ArrayBuffer
 * and resolves with the packed binary result Uint8Array.
 * @param {Uint8Array} requestBytes
 * @param {any} progressDotNetRef
 * @returns {Promise<Uint8Array>}
 */
export async function runSolverJob(requestBytes, progressDotNetRef) {
    if (!isWorkerSupported()) {
        throw new Error("Dedicated Web Workers are not supported in this browser environment.");
    }

    if (activeJob) {
        const prev = activeJob;
        activeJob = null;
        resetWorkerState(true);
        prev.resolve(new Uint8Array(0));
    }

    const dotnetUrl = resolveDotnetModuleUrl();
    const { worker: w, readyPromise: p } = ensureWorker();
    await p;

    const jobId = (crypto?.randomUUID?.() ?? `job-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`);
    const copy = new Uint8Array(requestBytes);

    return await new Promise((resolve, reject) => {
        activeJob = {
            jobId,
            progressCallback: progressDotNetRef,
            resolve,
            reject,
        };

        w.postMessage(
            {
                type: "run",
                jobId,
                dotnetUrl,
                buffer: copy.buffer,
            },
            [copy.buffer]
        );
    });
}

/**
 * Terminates the active Web Worker immediately to guarantee instant cancellation of synchronous C# loops
 * while resolving the awaiting Promise with an empty Uint8Array sentinel.
 */
export function cancelSolverJob() {
    if (activeJob) {
        const job = activeJob;
        activeJob = null;
        resetWorkerState(true);
        job.resolve(new Uint8Array(0));
        return true;
    }
    resetWorkerState(true);
    return false;
}
