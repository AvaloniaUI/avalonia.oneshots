# Volthavn · EV Charging Kiosk

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/ev-charging-kiosk/)**

![Volthavn · EV Charging Kiosk](screenshot.png)

## The prompt

```text
Build a premium electric vehicle charging station interface using Avalonia, targeting desktop and WebAssembly. Create a bold, contemporary visual identity inspired by Scandinavian industrial design and modern sustainable energy brands. Use a saturated ultramarine-blue background, warm cream typography, vibrant acid-green accents and oversized geometric design elements. Combine expressive, heavy-weight sans-serif headlines with clean numerical typography and generous negative space. Avoid conventional dashboard layouts, navigation sidebars, collections of cards and generic automotive styling. The application should feel like a beautifully designed public-facing touchscreen experience.

Create an immersive welcome screen featuring an oversized animated charging symbol, station availability, current energy pricing and a prominent invitation to begin charging. Include a beautifully illustrated representation of the charging station with two independently selectable charging connectors. Animate the connector status indicators and visually distinguish available, occupied and unavailable charging bays.

Design a guided charging experience with fluid transitions between connector selection, vehicle connection, charging preferences, simulated payment authorisation and active charging. Use oversized typography, prominent illustrations, simple instructions and generous touch targets throughout.

Make the active charging screen visually spectacular. Display the vehicle's battery percentage using an enormous circular progress indicator surrounding a detailed, custom-drawn electric vehicle viewed from above. Render the battery pack beneath the vehicle's silhouette, with individual battery segments illuminating as charging progresses. Include animated energy particles travelling from the charging station towards the vehicle, with their speed and intensity responding to the simulated charging power.

Display current charging power, energy delivered, estimated remaining time, accumulated cost and estimated additional driving range. Present these readings using expressive numerical typography and carefully arranged, asymmetrical layouts rather than separate dashboard cards. Include an expandable charging curve showing current and historical power delivery, with interactive inspection points and estimated completion projections.

Implement a charging preferences screen with an interactive battery target slider, selectable charging limits and a live estimate of charging duration and total cost. Include an alternative spending-limit mode that allows users to select a maximum budget and see the estimated energy and driving range it would provide.

Create a visually engaging energy pricing screen displaying hourly tariffs as a continuous interactive timeline. Distinguish peak and off-peak periods through colour and typography, and allow users to explore how different charging times affect their estimated costs.

Include a station information screen showing connector types, maximum charging capacity, station amenities and the current simulated energy mix. Visualise renewable and conventional energy sources using flowing graphical connections between wind turbines, solar panels, the electrical grid and the charging station.

Design a charging completion screen featuring a celebratory animation, an oversized summary of energy delivered and additional driving range, and a beautifully typeset digital receipt. Include a session history interface with expandable historical receipts, interactive energy consumption charts and cumulative charging statistics.

Build a retractable demonstration control panel with adjustable initial battery percentage, vehicle battery capacity, maximum charging power, electricity tariffs, ambient temperature and simulation speed. Include selectable vehicle profiles for a compact city car, a luxury saloon, an electric SUV and a commercial delivery van, each with distinctive custom-drawn illustrations and different simulated charging characteristics.

Implement a coherent charging simulation in which power delivery gradually decreases as the battery approaches its capacity, accumulated costs respond to changing tariffs and estimated completion times update dynamically. Include simulated connector disconnection, interrupted charging and temporary power reduction, with appropriate interface transitions and clear recovery options.

Use smooth, expressive animations throughout, including full-screen colour transitions, animated typography, fluid battery fills, rolling numerical counters, energy flow visualisations and tactile button feedback. Design a portrait-first kiosk experience that adapts elegantly to landscape desktop and browser displays. Ensure excellent contrast and legibility suitable for an outdoor touchscreen.

Generate all vehicle information, charging telemetry, pricing and payment interactions locally. Use no external services, real payment processing or physical charging hardware. Ensure every visible control is functional and the entire charging journey can be completed interactively.

The finished application should resemble the flagship charging experience of a design-led European energy company, demonstrating Avalonia's suitability for visually distinctive, consumer-facing embedded touchscreen applications.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- Everything is simulated in the app: vehicles, telemetry, tariffs, the energy mix and the payment. Nothing is charged and no hardware or network is involved.
- The DEMO button in the top bar opens the control panel: vehicle, battery, power, tariffs, temperature, simulation speed and the simulated faults.
