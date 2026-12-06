# Aurea IP-2 Infusion Pump Simulator

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/infusion-pump-simulator/)**

![Aurea IP-2 Infusion Pump Simulator](screenshot.png)

## The prompt

```text
Build a premium medical infusion pump simulator using Avalonia, targeting desktop and WebAssembly. Draw inspiration from contemporary touchscreen medical equipment, combining a soft ivory instrument enclosure, pale mineral-grey surfaces, deep petrol-blue typography and restrained teal accents. Use a rounded humanist sans-serif font for interface labels and a highly legible tabular font for numerical readings. Reserve amber for warnings and red for simulated critical alarms. Avoid conventional dashboard layouts, navigation sidebars and excessive visual decoration. The application should feel like the embedded interface of a beautifully engineered physical medical device.

Create a distinctive instrument enclosure with softly rounded outer corners, subtle recessed surfaces and an integrated touchscreen display. Include small illuminated equipment status indicators, a battery indicator, simulated mains power status and a prominent physical-style start/pause control beneath the touchscreen.

Divide the touchscreen into two primary infusion channels, each with its own colour identity, independently animated fluid delivery visualisation and equipment status. Display prominent numerical readings for simulated infusion rate, volume delivered, volume remaining and estimated completion time. Include a beautifully rendered vertical fluid reservoir for each channel, with translucent fluid, graduated measurement markings and an animated fluid level that gradually decreases during the simulation.

Create an interactive tubing visualisation connecting each fluid reservoir to its corresponding infusion mechanism. Animate fluid movement along the tubing while the simulated infusion is active, with subtle pulses indicating delivery activity. Allow users to select either channel to reveal a detailed configuration and monitoring interface.

Build a touch-friendly infusion profile editor with an oversized numerical keypad, selectable demonstration profiles and an interactive timeline showing simulated delivery rates over time. Allow users to configure illustrative constant-rate, intermittent and multi-stage profiles using draggable timeline segments. Display a live visual preview of the resulting delivery pattern. Use fictional fluid identifiers and abstract simulation parameters rather than real medication names or clinically applicable dosing recommendations.

Include a dedicated monitoring screen with synchronised historical charts showing simulated delivery rate, accumulated volume and line pressure. Allow users to scrub through the session history, inspect individual measurements and review timestamped equipment events. Include a miniature session timeline that remains visible while navigating between screens.

Implement several selectable equipment scenarios, including normal operation, an empty reservoir, simulated tubing obstruction, low battery and sensor disconnection. Each scenario should produce corresponding changes in the equipment visualisation, status indicators and alarm interface. Create a prominent alarm overlay with clear contextual information, animated perimeter lighting and functional acknowledgement controls. Include optional simulated audible feedback.

Add an equipment overview screen containing an illustrated representation of the infusion pump, highlighting its individual mechanical subsystems, battery condition, reservoir connections and simulated sensor states. Selecting a subsystem should reveal its associated telemetry and historical activity.

Use fluid, purposeful transitions between touchscreen views, with horizontally sliding screens, animated numerical changes, tactile button feedback and smoothly expanding configuration panels. Ensure the interface remains comfortable to operate using touch, mouse or keyboard. Include a portrait-oriented single-device mode and an expanded landscape mode for monitoring both infusion channels simultaneously.

Generate all equipment telemetry, fluid delivery behaviour and alarm events locally using a coherent simulation model. Ensure every visible control is functional and the application operates without external services or physical medical equipment. Clearly identify the device as a non-clinical simulation, with no real medication dosing logic or hardware control capabilities.

The finished application should resemble a next-generation medical device interface designed by a specialist industrial design studio, demonstrating Avalonia's suitability for sophisticated embedded touchscreen experiences.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- This is a non-clinical simulation of a fictional device. It is not a medical device, controls no hardware and must not be used for training on, or decisions about, real patient care. Fluid identifiers, limits and alarm behaviour are invented.
- The run stopped once, before any app code was written, on an environment blocker: the Charts MCP server had no licence key in its environment. The repo owner fixed the environment and told the agent to carry on. No message described the app any further. The Charts MCP tools were then called by running the same server from the shell.
- Audible feedback plays in the browser through WebAudio, which browsers only allow after the first tap or key press. The desktop head has no audio and shows each tone on the speaker indicator instead.
- Interface text is set in Lato, copyright (c) 2010-2011 tyPoland Lukasz Dziedzic, under the SIL Open Font License 1.1. Numbers use Inter.
