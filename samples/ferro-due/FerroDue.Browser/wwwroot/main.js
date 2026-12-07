import { dotnet } from './_framework/dotnet.js';

const key = 'ferro-due.recipes.v1';
globalThis.ferroMemory = {
    load: () => localStorage.getItem(key),
    save: data => localStorage.setItem(key, data)
};

const runtime = await dotnet.withDiagnosticTracing(false).create();
await runtime.runMain(runtime.getConfig().mainAssemblyName, []);
