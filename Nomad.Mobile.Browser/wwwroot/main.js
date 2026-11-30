// Starts the app, and if it can't, says why on the page instead of leaving "Loading Nomad…" up forever.
function report(title, detail) {
    const box = document.getElementById('nomad-loading') || document.body;
    box.innerHTML = '';
    const h = document.createElement('div');
    h.textContent = title;
    h.style.fontWeight = '600';
    h.style.marginBottom = '8px';
    const p = document.createElement('div');
    p.textContent = detail;
    p.style.whiteSpace = 'pre-wrap';
    p.style.fontSize = '13px';
    p.style.maxWidth = '640px';
    box.append(h, p);
}

function browserProblem() {
    if (typeof WebAssembly === 'undefined') {
        return 'This browser has WebAssembly switched off, and Nomad runs on it. In Microsoft Edge that is usually "Enhance your security on the web" '
            + '(Settings › Privacy, search, and services): add this site under its Exceptions, or set it to Balanced, then reload. '
            + 'If those settings are greyed out, your employer has locked them.';
    }
    try {
        // SIMD: .NET's runtime needs it; a module using one v128 instruction validates only where it is supported.
        const simd = new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0, 1, 5, 1, 96, 0, 1, 123, 3, 2, 1, 0, 10, 10, 1, 8, 0, 65, 0, 253, 15, 253, 98, 11]);
        if (!WebAssembly.validate(simd)) {
            return 'This browser is too old for Nomad (no WebAssembly SIMD). Update it, or use a current Edge, Chrome or Firefox.';
        }
    } catch (e) {
        return 'WebAssembly is blocked in this browser: ' + e;
    }
    return null;
}

window.addEventListener('unhandledrejection', e => report("Nomad couldn't start.", String(e.reason?.stack || e.reason)));
window.addEventListener('error', e => report("Nomad couldn't start.", String(e.error?.stack || e.message)));

const problem = browserProblem();
if (problem) {
    report("Nomad can't run in this browser.", problem);
} else {
    try {
        const { dotnet } = await import('./_framework/dotnet.js');
        const runtime = await dotnet
            .withDiagnosticTracing(false)
            .withApplicationArgumentsFromQuery()
            .create();
        const config = runtime.getConfig();
        await runtime.runMain(config.mainAssemblyName, [globalThis.location.href]);
    } catch (e) {
        report("Nomad couldn't start.", String(e?.stack || e));
    }
}
