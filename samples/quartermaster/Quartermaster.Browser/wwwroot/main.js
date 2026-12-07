import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// Storage for the change log. Wrapped so that a blocked or full localStorage means "nothing stored"
// instead of an exception inside the app.
globalThis.quartermasterStore = {
    get: (key) => {
        try {
            return globalThis.localStorage.getItem(key);
        } catch {
            return null;
        }
    },
    set: (key, value) => {
        try {
            globalThis.localStorage.setItem(key, value);
            return true;
        } catch {
            return false;
        }
    },
};

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
