import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// Local persistence for the app's own state. Storage can be unavailable (private windows), so both calls fail quietly.
const storeKey = "fauve-bank.state.v1";
globalThis.fauveStore = {
    load: () => {
        try { return globalThis.localStorage.getItem(storeKey); } catch { return null; }
    },
    save: (json) => {
        try { globalThis.localStorage.setItem(storeKey, json); } catch { }
    }
};

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
