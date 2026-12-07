# Valmere ACC · Airspace Workstation

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/atc-simulator/)**

![Valmere ACC · Airspace Workstation](screenshot.png)

## The prompt

```text
Build a sophisticated air traffic control simulator using Avalonia, targeting desktop and WebAssembly. Draw inspiration from European en-route air traffic control centres, using a muted charcoal-green radar surface, pale mint-green aircraft symbols, warm ivory typography and desaturated blue geographical features. Surround the radar workspace with compact slate-grey instrument panels, square-edged controls and exceptionally thin dividers. Use a technical monospace font for aircraft identifiers, headings, flight levels and timestamps, alongside a condensed sans-serif font for interface controls. Reserve amber and red exclusively for simulated traffic alerts. Avoid conventional dashboard cards, rounded containers, photographic imagery and excessive visual decoration.

Make a large, edge-to-edge radar display the centrepiece of the application, showing an entirely fictional airspace containing detailed coastlines, rivers, airport layouts, navigation waypoints, controlled airspace boundaries and interconnected airways. Render geographical features with subtle linework and translucent fills, allowing aircraft movements to remain visually prominent. Include concentric range rings, geographical coordinates, compass markings and an adjustable distance scale. Support smooth cursor-centred zooming, panning and configurable map layers.

Populate the airspace with dozens of continuously moving simulated commercial aircraft, each represented by a precise radar symbol, a projected movement vector and a trail of historical position markers. Attach compact, authentic-looking data blocks displaying fictional callsigns, flight levels, ground speeds, aircraft types and climb or descent indicators. Implement intelligent label positioning to minimise overlapping data blocks, whilst allowing users to manually reposition labels using draggable leader lines.

Selecting an aircraft should highlight its historical trajectory, reveal its planned route and display a detailed flight information panel. Include departure and arrival airports, aircraft characteristics, simulated weather conditions, flight progress and historical altitude and speed charts. Allow users to pin multiple aircraft for simultaneous monitoring.

Build a right-hand flight progress strip board inspired by traditional paper-based air traffic control systems. Represent each flight as a compact, horizontally arranged ivory strip containing handwritten-inspired annotations, technical identifiers and colour-coded status markings. Allow strips to be dragged between arrival, departure, transit and completed sections. Synchronise strip selections with aircraft selections on the radar display.

Include a bottom-mounted airspace analysis panel containing an interactive vertical profile of the selected aircraft, sector occupancy visualisation and a timestamped operational event feed. Allow the panel to be collapsed or resized to maximise the radar workspace.

Create animated weather overlays showing fictional precipitation systems, thunderstorms and wind patterns moving across the airspace. Use translucent radar-style colour bands and adjustable overlay opacity. Include a weather timeline that allows users to inspect historical and projected synthetic weather conditions.

Implement a coherent simulation engine that generates aircraft movements, changing flight levels, departure and arrival activity, weather systems and illustrative proximity alerts. Provide selectable demonstration scenarios featuring a quiet overnight sector, a busy morning arrival wave, congested metropolitan airspace and weather-related traffic disruption. Include simulation speed controls, pause, reset and a draggable historical playback timeline.

Add interactive radar tools for measuring distances between aircraft, displaying illustrative projected positions, highlighting flight routes and inspecting sector boundaries. Include configurable aircraft trail lengths, label density, map brightness and movement vector visibility. Provide an alternative airport surface monitoring mode showing detailed fictional taxiways, runways, stands, ground vehicles and aircraft moving around the airport.

Use efficient custom drawing for geographical features, radar symbology, aircraft trajectories, weather overlays and dynamic labels. Include subtle radar refresh effects, smoothly interpolated aircraft movement, precise cursor feedback and understated selection animations. Maintain excellent rendering performance as traffic density increases.

Generate all geography, aircraft information, weather conditions and flight behaviour locally. Use entirely fictional airports, callsigns and airspace configurations, with no live aviation feeds or operational navigation capabilities. Ensure every visible control is functional and clearly identify the application as an illustrative simulation not intended for real-world air traffic control.

The finished application should resemble a bespoke, high-performance airspace visualisation workstation developed for a major aerospace technology company, demonstrating Avalonia's capabilities in complex real-time rendering, information-dense interfaces and continuously animated data visualisation.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia.Controls.Charts 12.3.1 |

## Notes

- An illustrative simulation only. The airspace, airports, callsigns, aircraft types and weather are all fictional and generated locally; it is not for real-world air traffic control.
- On a narrow window the flight, strip and analysis panels start closed; open them from the FLIGHT, STRIPS and ANALYSIS buttons in the top bar.
