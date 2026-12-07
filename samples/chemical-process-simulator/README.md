# Nordvik & Hallé Process Studio

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/chemical-process-simulator/)**

![Nordvik & Hallé Process Studio](screenshot.png)

## The prompt

```text
Build a sophisticated chemical processing simulator using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by architectural blueprints, scientific illustration and contemporary chemical engineering software. Use a deep Prussian-blue engineering canvas, pale ivory technical linework, translucent turquoise vessel interiors and muted violet secondary accents. Combine a refined geometric sans-serif font for headings with a precision monospace font for measurements, equipment identifiers and instrumentation labels. Incorporate fine blueprint grids, technical annotations and carefully graduated measurement scales. Avoid conventional dashboard cards, rounded containers and generic industrial control room styling. The application should feel like an interactive engineering blueprint brought to life.

Make an expansive, interactive process flow diagram the centrepiece of the application. Render detailed technical illustrations of mixing vessels, reactors, heat exchangers, separation columns, pumps, filtration systems and storage containers. Use translucent cutaway representations that reveal the simulated contents and internal mechanical components of each vessel. Illustrate rotating agitators, rising bubbles, circulating fluids and changing liquid levels using smooth procedural animations.

Connect equipment through precisely routed pipelines with animated directional flow indicators. Give each fictional material stream a distinctive colour and allow users to follow its movement throughout the process. Display synthetic temperature, pressure, flow and volume measurements directly alongside the relevant equipment using floating technical annotations and fine leader lines.

Support smooth cursor-centred zooming, panning, equipment selection and semantic zoom levels that progressively reveal additional engineering detail. Include an interactive miniature process map and configurable visibility layers for equipment labels, instrumentation, material flows and measurement overlays.

Build an interactive process diagram editor with a retractable equipment library containing beautifully illustrated components. Allow users to drag vessels, pumps, pipes and instruments onto the engineering canvas, reposition equipment, connect compatible graphical ports and rearrange process layouts. Include automatic orthogonal pipeline routing, alignment guides, snapping, undo and redo, and animated connection feedback.

Create an immersive vessel inspection mode that smoothly enlarges a selected piece of equipment into a detailed cross-sectional view. Show animated internal fluid behaviour, illustrative temperature gradients, rotating mechanical assemblies and graduated liquid-level indicators. Include compact circular pressure gauges, vertical temperature scales and continuously updating numerical measurements surrounding the vessel.

Build a contextual properties inspector containing fictional equipment specifications, simulated operating measurements and historical performance charts. Allow users to adjust abstract demonstration parameters such as mixing intensity, heating intensity and incoming material flow. Changes should visibly influence the illustrative behaviour of the equipment and connected material streams without implementing real chemical reaction or process-control logic.

Create a dedicated thermal visualisation mode that transforms the entire process diagram into a continuous colour-coded representation of temperature distribution. Use smooth gradients within vessels and pipelines, interactive temperature probes and an adjustable thermal legend. Include a comparison mode with a draggable divider for inspecting two simulated process states.

Design a sophisticated process analysis workspace featuring synchronised temperature, pressure, volume and flow charts. Allow users to drag instrumentation tags directly from the process diagram onto the analysis canvas, creating new measurement plots. Include shared inspection cursors, adjustable time ranges, event annotations and side-by-side comparisons of simulated equipment behaviour.

Add an interactive material balance visualisation using a large animated Sankey diagram. Show fictional material streams moving between processing stages, with continuously changing flow widths, composition indicators and volume measurements. Selecting a stream should highlight its corresponding path through the main engineering diagram.

Include four visually distinct demonstration processes: a water purification facility, a speciality paint mixing plant, a cosmetic emulsion production line and a fictional food-grade liquid processing facility. Give each process a unique equipment arrangement, material colour palette, animated vessel behaviour and synthetic instrumentation history.

Create an expandable simulation timeline along the bottom of the workspace, featuring playback controls, adjustable simulation speed, event markers and a draggable time scrubber. Include illustrative scenarios for changing material flow, equipment inactivity, temperature fluctuations and sensor disconnection. Ensure equipment animations, measurements, historical charts and event notifications remain synchronised.

Use custom drawing extensively for technical equipment illustrations, translucent vessel interiors, animated fluids, pipeline routing, thermal overlays and engineering annotations. Include smooth canvas navigation, elegant transitions between equipment inspection modes, animated diagram connections and precise interaction feedback. Make the visual simulation sufficiently detailed that users can enjoy simply watching the processes unfold.

Generate all equipment geometry, material properties, instrumentation readings and process behaviour locally using an abstract, illustrative simulation model. Do not implement real chemical reaction kinetics, hazardous material handling procedures, engineering-validated calculations or physical equipment connectivity. Bundle everything required to run without external services and ensure every visible control is functional within the demonstration.

The finished application should resemble a beautifully engineered visual process modelling studio commissioned by a leading European scientific instrumentation company, demonstrating Avalonia’s capabilities in interactive diagram editing, sophisticated custom rendering, animated scientific visualisation and complex engineering software.
```

## Details

| | |
|---|---|
| Built by | Claude Code, Claude Opus 5.5 |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Charts |

## Notes

- A fictional, illustrative simulation. Every plant, piece of equipment, material and reading is invented and generated in code; there is no real chemistry, reaction kinetics or engineering calculation behind it.
- Layout changes made in the editor last for the session only; reloading the page restores the four demonstration processes.
- Fonts: Montserrat and IBM Plex Mono, embedded under the SIL Open Font License, with Inter as the fallback.
