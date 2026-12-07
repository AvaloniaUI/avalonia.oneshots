# Cor Vellum

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cardiology-analysis-studio/)**

![Cor Vellum electrophysiology studio](screenshot.png)

## The prompt

```text
Build a sophisticated cardiology analysis studio using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by traditional electrocardiogram recording paper, contemporary scientific publications and premium cardiology instrumentation. Use warm ivory backgrounds, delicate salmon-pink plotting grids, deep oxblood typography and restrained cobalt-blue accents. Combine an elegant editorial serif font for prominent headings and patient names with a compact sans-serif for interface controls and a precision monospace font for measurements and timestamps. Incorporate subtle paper textures, finely ruled measurement grids and beautifully composed scientific visualisations. Avoid conventional dashboard cards, dark themes, excessive rounded corners and generic healthcare software styling.

Make an expansive, interactive twelve-lead ECG workspace the centrepiece of the application. Render exceptionally crisp cardiac waveforms against authentic-looking electrocardiogram paper, with fine subdivisions, heavier major grid lines and clearly labelled leads. Include selectable three-channel, six-channel and twelve-channel layouts, alongside an extended rhythm strip. Generate coherent synthetic cardiac signals with recognisable P waves, QRS complexes and T waves, subtle physiological variation and configurable signal noise.

Support smooth horizontal scrolling, cursor-centred magnification, adjustable waveform amplitude and selectable display speeds. Allow individual leads to be expanded into a dedicated inspection view without losing their relationship to the complete recording. Include synchronised vertical inspection cursors that extend across all visible leads.

Create a beautifully illustrated anatomical heart visualisation alongside the waveform workspace. Render a detailed, semi-translucent heart with visible chambers, major blood vessels and an illustrative electrical conduction system. Animate electrical activity travelling through the heart in synchronisation with the synthetic ECG signals. Allow users to rotate the anatomical illustration, isolate individual structures and switch between anatomical and electrical conduction views.

Implement precision waveform measurement tools with draggable electronic calipers for inspecting time intervals, waveform amplitudes and distances between selected signal features. Include dedicated measurement modes for PR intervals, QRS duration, QT intervals and beat-to-beat timing. Render measurements as delicate cobalt-blue overlays with fine leader lines, draggable endpoints and dynamically updated numerical labels. Derive all measurements directly from the synthetic waveform data.

Build a dedicated beat comparison workspace that extracts individual cardiac cycles from a recording and displays them as overlapping, colour-coded waveforms. Allow users to align beats against a common reference point, adjust overlay transparency and inspect morphological differences. Include an illustrative average beat representation and a graphical distribution of measured intervals.

Create an immersive historical recording explorer inspired by a physical archive of electrocardiogram documents. Present previous examinations as beautifully typeset paper records with miniature waveform previews, recording dates, durations and fictional examination notes. Allow users to select two or more recordings and compare them in synchronised side-by-side or overlapping views.

Include a long-duration Holter monitoring workspace featuring a continuous twenty-four-hour synthetic recording. Display cardiac activity as densely arranged horizontal waveform strips, accompanied by a compact overview navigator and an interactive heart rate timeline. Allow users to move seamlessly from an entire day's recording down to individual cardiac cycles. Include selectable event markers, searchable annotations and bookmarks for significant waveform segments.

Build a sophisticated heart rate variability exploration workspace featuring interactive beat interval distributions, Poincaré plots, frequency-domain visualisations and historical trend charts. Use carefully coordinated scientific colour palettes, shared inspection cursors and selectable time ranges. Calculate illustrative statistics directly from the generated beat intervals without providing clinical interpretations or diagnostic conclusions.

Create an interactive electrical axis visualisation featuring a circular anatomical reference diagram, animated directional vectors and corresponding synthetic lead measurements. Allow users to adjust the illustrative electrical orientation and observe corresponding changes across the ECG leads and anatomical representation.

Include a retractable signal simulation laboratory with adjustable heart rate, rhythm regularity, electrical orientation, waveform amplitude and baseline noise. Provide several predefined demonstration recordings representing regular rhythm, elevated heart rate, reduced heart rate, variable beat intervals, simulated ectopic beats and motion artefacts. Changes should propagate coherently throughout the waveform displays, anatomical animations and analytical visualisations.

Build an annotation and review system that allows users to highlight waveform segments, attach observations, mark individual beats and organise significant findings into a chronological examination journal. Selecting an annotation should navigate directly to its associated recording, time position and magnification level.

Design an exceptionally refined examination report preview inspired by printed cardiology reports and scientific journals. Combine selected ECG strips, annotated measurements, historical comparisons, anatomical illustrations and fictional examination notes within a beautifully typeset document. Allow users to customise the report composition and export illustrative results.

Use efficient custom drawing extensively for cardiac waveforms, electrocardiogram paper, anatomical illustrations, measurement overlays and scientific charts. Employ viewport-aware rendering and appropriate signal decimation to maintain excellent performance when navigating long recordings in WebAssembly. Include exceptionally smooth zooming, precise caliper interactions, animated electrical propagation and seamless transitions between analytical workspaces.

Generate all cardiac signals, patient information, anatomical illustrations and historical recordings locally using a coherent synthetic simulation model. Bundle everything required to run without external services or physical medical equipment. Ensure every visible control is functional and clearly identify the application as an illustrative, non-clinical demonstration without automated diagnosis, disease classification or treatment recommendations.

The finished application should resemble a flagship cardiac electrophysiology analysis platform commissioned by a world-class medical instrumentation manufacturer, demonstrating Avalonia's capabilities in high-performance waveform rendering, sophisticated signal analysis, anatomical visualisation and beautifully crafted scientific software.
```

## Details

| | |
|---|---|
| Built by | OpenAI Codex (GPT-6) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia Controls Charts 12.3.1 |

## Notes

Journal entries and bookmarks last for the current session. The report exports as a self-contained HTML document with its selected waveforms, measurements, illustrations and notes.
