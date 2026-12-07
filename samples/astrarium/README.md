# Astrarium

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/astrarium/)**

![Astrarium orbital observatory](screenshot.png)

## The prompt

```text
Build a sophisticated satellite operations dashboard using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by astronomical observatories, celestial cartography and contemporary spacecraft engineering. Use deep indigo backgrounds, warm copper accents, pale lunar-white typography and luminous turquoise orbital trajectories. Combine an elegant astronomical serif font for mission names and prominent headings with a condensed technical sans-serif for interface controls and a precision monospace font for telemetry and orbital measurements. Incorporate delicate celestial grids, engraved instrument markings and subtle starfield textures. Avoid conventional dashboard cards, excessive rounded corners and generic science-fiction interface styling. The application should feel like a beautifully engineered spacecraft operations workstation.

Make an enormous, interactive three-dimensional representation of Earth the centrepiece of the application. Render detailed continental geography, ocean colour variations, atmospheric scattering, polar ice, cloud formations and illuminated cities on the night side. Include a continuously moving day-night terminator and subtle atmospheric illumination. Allow users to rotate, pan and magnify the globe with exceptionally smooth camera movement.

Populate the orbital environment with a fictional constellation of satellites travelling along distinct orbital trajectories. Render orbital paths as delicate luminous curves with directional markers, historical position trails and projected positions. Include selectable orbital planes, equatorial reference lines and altitude indicators. Allow users to isolate individual satellites, highlight entire constellations and switch between Earth-centred, spacecraft-following and orbital-plane perspectives.

Create an alternative two-dimensional ground track visualisation inspired by beautifully illustrated nautical charts. Display satellite trajectories across the Earth's surface, moving coverage footprints, fictional ground station locations and illustrative communication windows. Synchronise selections, simulation time and spacecraft positions between the globe and ground track views.

Build a spacecraft inspection workspace featuring a beautifully rendered interactive three-dimensional satellite model. Include articulated solar arrays, antenna assemblies, thermal blankets, reaction wheels, batteries, optical instruments and communications equipment. Allow users to rotate the spacecraft, select individual subsystems and transition into an exploded-view representation revealing internal components. Highlight subsystem status directly on the spacecraft geometry using fine technical leader lines and contextual annotations.

Create a subsystem health monitoring interface organised around a graphical spacecraft systems diagram rather than conventional metric cards. Visualise electrical power distribution, thermal management, communications, attitude control, onboard computing and payload equipment. Animate energy and information movement between subsystems, with subtle graphical indicators communicating simulated operating conditions.

Build a dedicated telemetry analysis workspace featuring synchronised time-series visualisations for battery charge, solar generation, component temperatures, communications signal strength, orientation and onboard computing activity. Include draggable inspection cursors, configurable measurement overlays, adjustable time ranges and historical event annotations. Allow users to drag telemetry identifiers from the spacecraft diagram directly onto the analysis canvas to create new plots.

Create an immersive spacecraft power analysis mode showing the relationship between solar illumination, orbital position and battery behaviour. Render an interactive representation of the satellite entering and leaving Earth's shadow, with solar generation decreasing during simulated eclipse periods and battery charge responding accordingly. Include animated power flow diagrams and historical energy balance charts.

Design a thermal analysis workspace displaying colour-coded temperature distribution across the spacecraft's external surfaces and internal components. Use smooth thermal gradients, interactive temperature probes and an adjustable temperature legend. Allow users to compare simulated sunlit and shadowed conditions using a draggable before-and-after divider.

Include a communications overview featuring an illustrated network of fictional ground stations and moving satellite coverage areas. Visualise illustrative contact periods using a beautifully arranged chronological timeline, with synthetic signal strength curves and simulated connection status indicators. Selecting a contact period should navigate the orbital visualisation to its corresponding time.

Build a mission event explorer resembling an astronomical observation journal. Present fictional spacecraft events, subsystem notifications, simulated environmental changes and historical telemetry anomalies as chronologically arranged records with miniature visualisations. Selecting an event should restore the corresponding spacecraft position, telemetry history and simulation state.

Create an expansive orbital timeline along the bottom of the workspace, featuring playback controls, adjustable simulation speed, a draggable time scrubber and graphical representations of orbital periods, eclipse intervals and fictional ground station contacts. Ensure the Earth, spacecraft positions, subsystem telemetry and historical visualisations remain synchronised as simulation time changes.

Include four visually distinct fictional spacecraft profiles: an Earth observation satellite, a weather monitoring satellite, a scientific research spacecraft and a communications satellite. Give each spacecraft a unique physical design, orbital presentation, subsystem architecture and synthetic telemetry history.

Provide several selectable demonstration scenarios, including routine orbital operations, passage through Earth's shadow, temporary communications loss, reduced solar generation and simulated subsystem telemetry anomalies. Include a retractable simulation laboratory with scenario selection, time acceleration, pause and reset controls.

Create an immersive full-screen orbital observation mode that removes nearly all interface chrome, allowing users to appreciate the Earth, moving spacecraft, illuminated orbital paths and changing atmospheric conditions. Reveal minimal floating controls when the cursor approaches the screen edges. Include cinematic camera transitions between spacecraft, orbital perspectives and planetary views.

Use efficient custom drawing and WebAssembly-compatible rendering extensively for planetary imagery, spacecraft geometry, orbital trajectories, atmospheric effects, technical overlays and scientific visualisations. Employ appropriate levels of detail, cached geometry and viewport-aware rendering to maintain smooth performance. Include fluid camera movement, animated solar arrays, subtle spacecraft orientation changes, rolling telemetry counters and beautifully orchestrated transitions between analytical workspaces.

Generate all spacecraft geometry, planetary visual assets, orbital movement, subsystem behaviour and telemetry locally using coherent illustrative simulation models. Bundle everything required to run without external services, live satellite feeds or specialised hardware. Use entirely fictional spacecraft and ground stations, with no operational spacecraft command capabilities or real mission data. Ensure every visible control is functional within the demonstration.

The finished application should resemble a flagship spacecraft visualisation and telemetry platform commissioned by a world-class European space technology company, demonstrating Avalonia's ability to deliver spectacular planetary visualisations, complex scientific instrumentation, real-time telemetry analysis and sophisticated aerospace engineering software.
```

## Details

| | |
|---|---|
| Built by | OpenAI Codex (GPT-6) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia.Controls.Charts 12.3.1 |
