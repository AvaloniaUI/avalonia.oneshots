import { dotnet } from './_framework/dotnet.js'

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

// ---------------------------------------------------------------------------
// Host services called from .NET: simulated alarm tones and full screen.
// Browsers only allow sound after a user gesture, so the audio context is
// created on the first touch, click or key press.
// ---------------------------------------------------------------------------
let audioContext = null;

function ensureAudio() {
    try {
        if (!audioContext) {
            const Ctor = globalThis.AudioContext || globalThis.webkitAudioContext;
            if (!Ctor) return null;
            audioContext = new Ctor();
        }
        if (audioContext.state === 'suspended') audioContext.resume();
        return audioContext;
    } catch {
        return null;
    }
}

for (const name of ['pointerdown', 'keydown', 'touchend'])
    globalThis.addEventListener(name, ensureAudio, { passive: true, capture: true });

function pulse(ctx, at, frequency, duration, level) {
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = 'triangle';
    osc.frequency.value = frequency;
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(level, at + 0.012);
    gain.gain.setValueAtTime(level, at + duration - 0.03);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + duration);
    osc.connect(gain).connect(ctx.destination);
    osc.start(at);
    osc.stop(at + duration + 0.02);
}

globalThis.bedsideMonitor = {
    // priority: 1 technical, 2 medium, 3 high
    playTone(priority) {
        const ctx = audioContext;
        if (!ctx || ctx.state !== 'running') return;
        const t = ctx.currentTime + 0.02;
        if (priority >= 3) {
            // Five-pulse burst: three, a gap, then two.
            [0, 0.16, 0.32, 0.62, 0.78].forEach(o => pulse(ctx, t + o, 988, 0.11, 0.16));
        } else if (priority === 2) {
            [0, 0.24, 0.48].forEach(o => pulse(ctx, t + o, 740, 0.16, 0.13));
        } else {
            [0, 0.3].forEach(o => pulse(ctx, t + o, 440, 0.2, 0.1));
        }
    },

    toggleFullscreen() {
        try {
            const doc = globalThis.document;
            const active = doc.fullscreenElement || doc.webkitFullscreenElement;
            if (active) {
                (doc.exitFullscreen || doc.webkitExitFullscreen).call(doc);
            } else {
                const el = doc.documentElement;
                const request = el.requestFullscreen || el.webkitRequestFullscreen;
                if (request) {
                    const result = request.call(el);
                    if (result && result.catch) result.catch(() => { });
                }
            }
        } catch {
            // Full screen is not available here (for example inside some embedded frames).
        }
    }
};

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
