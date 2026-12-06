import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// Simulated audible feedback: short sine tones through Web Audio, called from .NET.
let audioContext = null;
globalThis.pumpTone = (frequency, milliseconds, gain, delayMilliseconds) => {
    try {
        const Ctx = globalThis.AudioContext || globalThis.webkitAudioContext;
        if (!Ctx) return;
        if (!audioContext) audioContext = new Ctx();
        if (audioContext.state === "suspended") audioContext.resume();
        const start = audioContext.currentTime + delayMilliseconds / 1000;
        const length = Math.max(0.03, milliseconds / 1000);
        const oscillator = audioContext.createOscillator();
        const level = audioContext.createGain();
        oscillator.type = "sine";
        oscillator.frequency.value = frequency;
        level.gain.setValueAtTime(0, start);
        level.gain.linearRampToValueAtTime(gain, start + 0.008);
        level.gain.setValueAtTime(gain, start + length - 0.015);
        level.gain.linearRampToValueAtTime(0, start + length);
        oscillator.connect(level).connect(audioContext.destination);
        oscillator.start(start);
        oscillator.stop(start + length + 0.02);
    } catch {
        // Audio is optional; ignore a browser that refuses it.
    }
};

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
