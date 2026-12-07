# Tessel Point Refinery Console

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/refinery-console/)**

![Tessel Point Refinery Console](screenshot.png)

## The prompt

```text
Build a sophisticated oil refinery monitoring console using Avalonia, targeting desktop and WebAssembly. Draw inspiration from large-scale industrial process control rooms, traditional illuminated mimic panels and contemporary process engineering software. Use a warm mineral-grey background, ivory instrument surfaces, charcoal technical linework and fine engineering-grid textures. Combine condensed industrial typography with a technical monospace font for equipment identifiers, timestamps and process measurements. Use muted blue for active process flows, amber for warnings and red exclusively for simulated critical alarms. Avoid conventional dashboard cards, rounded containers, decorative gradients and excessive visual ornamentation. The application should feel like a panoramic industrial control room condensed into a single interactive workstation.

Make an enormous, interactive process synoptic diagram the centrepiece of the application. Illustrate a fictional refinery using beautifully detailed vector representations of distillation towers, heat exchangers, storage vessels, pumps, compressors, cooling systems and interconnected pipelines. Give each equipment type a distinctive technical silhouette, incorporating subtle dimensional shading, instrumentation labels and equipment identification numbers. Arrange the facility as a coherent visual composition that communicates the movement of materials through the simulated plant.

Animate material movement through pipelines using subtle directional pulses and moving flow indicators. Vary their speed according to synthetic flow measurements. Display temperature, pressure and flow readings directly alongside relevant equipment, with compact numerical labels connected through fine technical leader lines. Include smooth cursor-centred zooming, panning and an interactive miniature facility map for navigation.

Create a hierarchical facility navigator allowing users to move between the entire refinery overview and detailed views of individual processing areas. Transition smoothly between these levels of detail, revealing additional instrumentation, equipment properties and historical measurements as users zoom into specific areas.

Build an interactive tank farm visualisation featuring beautifully rendered cylindrical storage tanks with cutaway views, animated liquid levels, graduated measurement scales and individual capacity readings. Display simulated inventory volumes, filling and draining activity, product classifications and historical storage trends. Allow users to switch between an illustrated facility view and a compact comparative inventory display.

Selecting any equipment should reveal a contextual inspection panel containing its fictional specifications, current measurements, operating history and maintenance records. Include synchronised miniature trend charts, equipment health indicators and illustrated cross-sectional views. Highlight the selected equipment and its associated pipelines throughout the main process diagram.

Create a dedicated process historian workspace featuring multiple synchronised time-series charts with draggable inspection cursors, configurable measurement overlays, adjustable time ranges and event annotations. Allow users to drag measurement tags directly from the process diagram into the historian to begin monitoring them. Include interactive comparisons between equipment and simulated operating periods.

Add a persistent alarm annunciator strip across the top of the workstation, showing active alerts, acknowledged events and equipment communication status. Build an expandable alarm management console with timestamped events, severity filtering, acknowledgement controls and direct navigation to affected equipment. When a simulated anomaly occurs, highlight the relevant equipment within the process diagram without overwhelming the rest of the interface.

Include a dedicated energy and material flow visualisation using an interactive Sankey diagram, illustrating the distribution of synthetic resources between processing areas, storage facilities and output streams. Animate flow widths as simulated production volumes change.

Create an alternative facility overview using a beautifully drawn isometric representation of the refinery, including storage tanks, industrial buildings, pipe racks, processing towers and cooling infrastructure. Overlay live equipment readings and status indicators directly onto the illustration. Allow users to select equipment from either the isometric view or the technical process diagram.

Provide several demonstration scenarios, including stable production, changing inventory levels, scheduled equipment maintenance, simulated sensor failure and equipment telemetry anomalies. Include a retractable simulation panel with scenario selection, playback speed, pause, reset and historical playback controls. Ensure changes propagate coherently throughout the process visualisations, equipment readings, storage levels and event history.

Design a panoramic control room mode optimised for ultrawide displays, hiding secondary controls and maximising the process diagram, alongside a more compact workstation layout with resizable inspection panels.

Use custom drawing extensively for pipeline routing, equipment illustrations, animated process flows, technical annotations, tank visualisations and interactive charts. Prioritise precise rendering, excellent performance, smooth canvas navigation and restrained operational feedback over decorative animation.

Generate all facility geometry, equipment information, process measurements and historical data locally using an illustrative simulation model. Use entirely fictional refinery configurations, with no real process-control logic, operational engineering parameters, hardware connectivity or external service dependencies. Ensure every visible control is functional within the demonstration.

The finished application should resemble a flagship industrial monitoring workstation commissioned by a major energy company, demonstrating Avalonia's ability to deliver complex SCADA-style visualisations, information-dense industrial interfaces and sophisticated real-time monitoring experiences.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- The refinery, its tags and every reading are fictional and simulated in the browser; nothing connects to a plant or a network.
- The process synoptic, isometric overview, tank cutaways and cross-sections are custom-drawn. Every trend, sparkline, gauge, bar chart and the Sankey diagram is an Avalonia Pro chart.
- Drag a reading from the synoptic to the bottom edge of the diagram to trend it. On a phone-width screen the trend dock is hidden, so use the TREND buttons in the inspection panel instead.
- Wheel zoom needs a mouse or trackpad; on a touch screen pinch, or use the -, + and FIT keys.
