import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

let fullscreenChanged;
dotnetRuntime.setModuleImports("observatory", {
    setObservationMode(enabled, exited) {
        if (fullscreenChanged) document.removeEventListener("fullscreenchange", fullscreenChanged);
        fullscreenChanged = undefined;
        if (enabled) {
            fullscreenChanged = () => { if (!document.fullscreenElement) exited(); };
            document.addEventListener("fullscreenchange", fullscreenChanged);
        }
        if (enabled && !document.fullscreenElement) {
            document.documentElement.requestFullscreen?.().catch(() => {});
        } else if (!enabled && document.fullscreenElement) {
            document.exitFullscreen().catch(() => {});
        }
    }
});

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
