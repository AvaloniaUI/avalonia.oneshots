import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// Local persistence and full screen for the app. Storage errors (private mode, quota) are swallowed.
globalThis.atriumStore = {
    get: (key) => { try { return localStorage.getItem(key); } catch { return null; } },
    set: (key, value) => { try { localStorage.setItem(key, value); return true; } catch { return false; } },
    remove: (key) => { try { localStorage.removeItem(key); } catch { } },
    fullscreen: (on) => {
        try {
            if (on && !document.fullscreenElement) document.documentElement.requestFullscreen?.().catch(() => { });
            else if (!on && document.fullscreenElement) document.exitFullscreen?.().catch(() => { });
        } catch { }
    },
};

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
