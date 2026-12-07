# Halcyon HX-900 Glass Cockpit

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/glass-cockpit/)**

![Halcyon HX-900 Glass Cockpit](screenshot.png)

## The prompt

```text
Build a premium glass cockpit flight simulator using Avalonia, targeting desktop and WebAssembly. Draw inspiration from contemporary business jet avionics and high-end aerospace industrial design. Surround the digital instruments with a warm champagne-grey metallic enclosure, recessed rotary controls, tactile physical-style buttons and finely engraved labels. Use optically black instrument displays with exceptionally crisp vector graphics, luminous white typography, magenta navigation indicators, cyan selected values and traditional blue and ochre artificial horizon colours. Avoid conventional application navigation, dashboard cards, decorative gradients and consumer-style interface elements. The application should feel like an integrated avionics system rather than desktop software.

Divide the cockpit into two large instrument displays: a Primary Flight Display and a Multi-Function Display, separated by a narrow physical-style control column.

Make the artificial horizon the centrepiece of the Primary Flight Display, with a continuously rotating and translating horizon, graduated pitch ladder, bank angle indicators, fixed aircraft reference symbol and animated flight director guidance. Surround it with vertically scrolling airspeed and altitude tapes, rolling numerical readouts, selected altitude markers and a responsive vertical speed indicator. Include a rotating compass rose, heading bug, ground speed, simulated wind direction and flight mode annunciations. Ensure every instrument responds coherently to the underlying flight simulation.

Give the Multi-Function Display a detailed, interactive navigation map featuring procedurally generated terrain, coastlines, fictional airports, rivers, navigation waypoints and a magenta flight route. Render terrain using muted topographical colours, subtle contour lines and elevation-dependent shading. Include smooth map rotation, adjustable range, north-up and heading-up orientations, waypoint selection and an animated aircraft position indicator. Draw navigation information directly over the map using authentic-looking avionics symbology.

Create an alternative synthetic vision mode that replaces the conventional artificial horizon with a procedurally rendered three-dimensional terrain perspective, including distant mountains, atmospheric haze, a fictional runway and overlaid flight instrumentation. Ensure the terrain perspective responds smoothly to simulated changes in aircraft attitude, altitude and heading.

Build an interactive flight planning interface within the Multi-Function Display, allowing users to select fictional airports, add and reorder waypoints, inspect route distances and visualise the resulting flight path. Include a vertical flight profile showing terrain elevation and the aircraft's simulated trajectory.

Add an engine instrumentation strip displaying twin-engine thrust, rotational speed, exhaust temperature, fuel flow and remaining fuel. Use compact circular gauges, animated needles, segmented indicators and precise numerical readouts. Include a selectable systems page showing illustrated electrical, hydraulic and fuel system diagrams with animated flow indicators.

Design a physical-style control panel above the displays with interactive rotary encoders for selected heading, altitude, airspeed and vertical speed. Allow the controls to be adjusted through dragging, mouse-wheel interaction and keyboard input. Include illuminated autopilot mode buttons and clearly visible selection feedback. Implement simplified simulated autopilot behaviour so that selecting a new heading or altitude produces gradual, coordinated changes across the instruments.

Include several selectable flight scenarios, such as cruising above mountainous terrain, climbing after departure, descending towards a coastal airport, flying through simulated turbulence and approaching a fictional runway at dusk. Provide a retractable simulation panel with adjustable aircraft attitude, throttle, environmental conditions, simulation speed and pause controls.

Add a display reversion mode that combines essential flight instruments into a single screen, alongside adjustable instrument brightness and a night illumination mode that changes the appearance of the physical controls.

Use custom drawing extensively to achieve smooth instrument movement, precise symbology, rotating compass scales, scrolling measurement tapes and responsive terrain visualisation. Prioritise fluid animation and visual fidelity, with instruments updating continuously rather than jumping between discrete values. Include subtle illumination, mechanical control feedback and realistic display transitions.

Generate all terrain, navigation information, aircraft telemetry and flight behaviour locally using a coherent synthetic simulation. Bundle everything required to run without external services or specialised hardware. Ensure every visible control is functional and clearly identify the application as an illustrative simulation not intended for real-world flight operations or navigation.

The finished application should resemble a bespoke avionics suite developed for a luxury aircraft manufacturer, demonstrating Avalonia's ability to deliver sophisticated, high-performance embedded graphical interfaces.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- An illustrative simulation, not for real-world flight operations or navigation. The terrain, airports, waypoints, aircraft and flight model are fictional and generated in code; nothing is loaded from a network.
- The prompt names desktop and WebAssembly. This folder ships the browser build plus a desktop head; no mobile head was built. Below 900 px wide the two displays stack and the control column becomes a row between them.
- The rotary encoders take drag, mouse wheel and arrow keys, and a press to sync. Touch input was not tested.
