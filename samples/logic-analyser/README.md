# Nightscope LA-16 Logic Analyser

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/logic-analyser/)**

![Nightscope LA-16 Logic Analyser](screenshot.png)

## The prompt

```text
Build a professional digital logic analyser using Avalonia, targeting desktop and WebAssembly. Create a distinctive visual identity inspired by premium electronic test and measurement equipment, using a deep midnight-blue background, desaturated steel-blue surfaces, fine grid lines and luminous signal traces. Use square-edged panels, recessed instrument controls, compact segmented buttons and thin borders. Use a technical monospace font throughout the signal workspace, paired with a compact industrial sans-serif font for navigation and controls. Avoid conventional dashboard cards, rounded containers and excessive whitespace.

Create a compact instrument header displaying acquisition status, sampling frequency, capture duration, memory utilisation and simulated device connectivity. Include prominent Run, Stop and Single Capture controls with illuminated status indicators that respond to the current acquisition state.

Make the central waveform timeline the dominant feature of the application. Display sixteen independent digital signal channels with crisp rising and falling edges, individually configurable trace colours, channel labels and logical state indicators. Include a graduated horizontal time ruler that dynamically adjusts its units between seconds, milliseconds, microseconds and nanoseconds as the user zooms. Support smooth mouse-wheel zooming centred on the cursor, horizontal panning, vertical channel scrolling and draggable channel reordering.

Implement protocol decoding for SPI, I²C and UART, displaying decoded data directly beneath the corresponding digital signals as colour-coded rectangular segments containing hexadecimal values, addresses, commands and data bytes. Make decoded segments interactive, revealing detailed information when hovered or selected. Visually distinguish protocol events such as start conditions, acknowledgements, stop conditions and framing errors.

Add an interactive measurement system with two draggable vertical timing cursors, displaying elapsed time, frequency and sample count in a floating measurement overlay. Allow users to inspect individual pulses, measure pulse widths and calculate duty cycles. Include automatic snapping to signal transitions, with a precise crosshair and contextual measurement labels.

Build a narrow, collapsible channel configuration panel with editable channel names, colour selectors, visibility toggles, logical state indicators and expandable protocol decoder settings. Allow users to group related channels into named buses and collapse them into a single decoded representation.

Create a resizable bottom inspection panel containing a timestamped table of decoded protocol transactions. Include column sorting, hexadecimal and decimal display modes, search filtering and error highlighting. Selecting a transaction should smoothly navigate the waveform timeline to the corresponding signal activity and highlight the relevant channels. Selecting a decoded waveform segment should reciprocally select its associated transaction.

Include a miniature overview navigator showing the entire captured signal buffer, with a draggable and resizable viewport selection. Add a bookmark system that lets users mark significant signal events, assign names and colours, and quickly navigate between them.

Build a slide-out acquisition configuration panel with adjustable sample rates, capture depths, channel selection and simulated trigger conditions, including rising edge, falling edge and pattern matching. Display a movable trigger marker directly on the waveform timeline.

Provide four selectable demonstration captures: communication with an I²C temperature sensor, SPI flash memory transactions, UART serial communication and a multi-channel digital bus containing intermittent timing errors. Generate coherent synthetic signals and derive protocol decoding directly from those signals rather than displaying unrelated hardcoded labels.

Use efficient custom drawing for waveform rendering, dynamically adapting the level of detail to the current zoom level. Ensure navigation remains smooth even when displaying hundreds of thousands of simulated samples. Include keyboard shortcuts, contextual tooltips, responsive panel resizing and subtle illuminated control feedback. Prioritise precision and responsiveness over decorative animation.

Generate all signal data locally and ensure the application operates without physical hardware or external services. Make every visible control functional. The finished application should resemble a sophisticated professional logic analyser used by embedded systems engineers, rather than a generic data visualisation application.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | TreeDataGrid (`Avalonia.Controls.TreeDataGrid` 12.3.3) |

## Notes

- Every signal is synthetic and generated in code; no hardware or network is involved. The decoders read the sampled edges, not the generator's data.
- The run was interrupted partway through and resumed with the single word "continue". That message said nothing about the app; the prompt above was not changed or added to.
- Wheel zoom and hover measurements need a mouse or trackpad. On a touch screen use the ZOOM, FIT and TXN keys and drag to pan.
