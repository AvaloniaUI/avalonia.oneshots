import { dotnet } from './_framework/dotnet.js'

let player;
const journalKey = 'sonarada-journal-v1';
globalThis.study = {
    load() { try { return localStorage.getItem(journalKey); } catch { return null; } },
    save(data) { try { localStorage.setItem(journalKey, data); } catch { /* Private storage can be unavailable. */ } },
    stop() { if (player) { player.pause(); player = undefined; } },
    play(key, fraction, rate) {
        globalThis.study.stop();
        const clip = new Audio(new URL('./audio/' + encodeURIComponent(key) + '.wav', document.baseURI));
        player = clip;
        clip.playbackRate = rate;
        if (fraction > 0) clip.addEventListener('loadedmetadata', () => { clip.currentTime = fraction * clip.duration; }, { once: true });
        clip.play().catch(() => {});
    }
};

const is_browser = typeof window != "undefined";
if (!is_browser) throw new Error(`Expected to be running in a browser`);

const dotnetRuntime = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArgumentsFromQuery()
    .create();

const config = dotnetRuntime.getConfig();

await dotnetRuntime.runMain(config.mainAssemblyName, [globalThis.location.href]);
