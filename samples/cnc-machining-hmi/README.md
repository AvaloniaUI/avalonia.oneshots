# Taktwerk TX-500 CNC Machining Simulator

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cnc-machining-hmi/)**

![Taktwerk TX-500 CNC Machining Simulator](screenshot.png)

## The prompt

```text
Build a sophisticated CNC machining interface using Avalonia, targeting desktop and WebAssembly. Draw inspiration from premium German industrial machinery, precision manufacturing equipment and contemporary automotive engineering software. Use graphite-grey structural surfaces, satin aluminium control panels, safety-orange accents and pale ice-blue technical overlays. Combine bold industrial typography with a precision monospace font for coordinates, measurements and machining parameters. Incorporate recessed controls, engraved labels, subtle material textures and strong geometric compositions. Avoid conventional dashboard cards, excessive rounded corners and generic administrative software layouts.

Create a wide instrument header displaying the active machining programme, machine status, operating mode, elapsed machining time and estimated completion time. Include prominent illuminated physical-style controls for starting, pausing and resetting the simulated machining process.

Make an interactive three-dimensional machining workspace the centrepiece of the application. Render a detailed CNC milling machine interior, featuring a spindle assembly, cutting tool, material stock, machine bed and workholding fixtures. Use realistic metallic shading, brushed material textures, directional lighting and subtle reflections. Allow users to rotate, pan and zoom the scene, with selectable orthographic, isometric, top-down and side views.

Visualise the simulated machining process in real time, with the cutting tool following predefined tool paths and progressively revealing the finished component. Render completed cutting paths in cyan, upcoming paths in translucent white and rapid non-cutting movements in dashed amber lines. Include an optional material removal visualisation, animated coolant effects and simulated metallic debris during cutting operations.

Build a compact digital readout panel displaying continuously updating X, Y and Z coordinates, spindle rotation speed, feed rate, tool position and machining progress. Use oversized numerical typography, segmented indicators and miniature historical graphs. Include animated spindle load, vibration and temperature gauges that respond coherently to the simulated machining activity.

Create an expandable machining programme explorer featuring a syntax-highlighted, read-only G-code viewer with line numbers, programme sections and an animated execution indicator. Selecting a programme section should navigate the simulation to the corresponding machining stage and highlight its associated tool path in the three-dimensional workspace. Include single-step playback and adjustable simulation speed.

Design a dedicated tool magazine interface featuring detailed illustrations of milling cutters, drills, finishing tools and other machining accessories. Present the tools within an interactive circular magazine that rotates when a different tool is selected. Display fictional tool specifications, usage history, simulated wear and remaining service life. Animate automatic tool changes within the machining workspace.

Include a machining analysis mode with synchronised historical charts for spindle load, power consumption, vibration, temperature and feed rate. Allow users to inspect individual machining events using a shared draggable timeline cursor. Highlight simulated anomalies and correlate them with the corresponding tool position and machining stage.

Build a full-width machining timeline organised into distinct operations, including roughing, drilling, contouring, finishing and inspection. Represent each operation through miniature component previews, progress indicators and estimated durations. Allow users to scrub backwards and forwards through the entire manufacturing process, with the workpiece geometry and instrument readings updating accordingly.

Provide four visually distinctive demonstration projects: a precision aluminium aerospace bracket, a decorative brass instrument housing, an automotive impeller and a complex mechanical mounting plate. Give each project a unique workpiece geometry, sequence of machining operations, tool selection and simulated telemetry.

Include an inspection mode that replaces the machining scene with an interactive representation of the finished component. Overlay illustrative dimensional measurements, surface finish visualisations and colour-coded deviation maps. Allow users to select individual features and inspect their fictional manufacturing tolerances.

Create a retractable simulation configuration panel with adjustable playback speed, material appearance, simulated spindle load and environmental effects. Include demonstration scenarios for tool wear, excessive vibration and interrupted machining, with corresponding equipment status changes and event notifications.

Use custom drawing extensively for technical overlays, precision gauges, tool path visualisation and interactive measurement graphics. Include smooth camera transitions, realistic spindle rotation, animated tool changes, rolling numerical readouts and tactile control feedback. Prioritise mechanical authenticity, rendering performance and precise interaction.

Generate all component geometry, machining sequences and equipment telemetry locally. Use predefined, illustrative tool paths rather than executable manufacturing programmes, with no physical machine connectivity or hardware control capabilities. Bundle everything required to run without external services, ensure every visible control is functional and clearly identify the application as a non-operational simulation.

The finished application should resemble the flagship machine interface of a world-class precision manufacturing equipment company, demonstrating Avalonia's ability to deliver sophisticated industrial HMIs, interactive engineering visualisations and high-performance embedded graphical interfaces.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- This is a non-operational simulation. No machine is connected, and the G-code, tool paths, loads and measurements are illustrative and generated in code. Do not run its programmes on real equipment.
- Orbit, pan and wheel zoom need a mouse or trackpad. On a touch screen drag to orbit, pinch to zoom and use the PERSP, ORTHO, ISO, TOP and SIDE keys.
- The app opens part-way through the first job with REPEAT CYCLE on, so there is always machining on screen. RESET returns to the first block.
