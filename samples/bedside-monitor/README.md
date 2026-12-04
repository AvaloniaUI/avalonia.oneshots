# Bedside Monitor

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/bedside-monitor/)**

![Bedside Monitor](screenshot.png)

## The prompt

```text
Build a sophisticated patient vital signs monitoring application using Avalonia, targeting desktop and WebAssembly, inspired by modern intensive care bedside monitoring equipment. Use a pure black background with edge-to-edge content, luminous colour-coded physiological signals and exceptionally large numerical readings. Avoid conventional dashboard cards, sidebars, rounded containers, gradients and shadows. Use a geometric sans-serif font for large numerical readings, a condensed technical font for parameter labels and a monospace font for timestamps and measurement units. Establish a strict colour identity for each physiological parameter: bright green for ECG and heart rate, cyan for oxygen saturation, red for blood pressure, yellow for respiration and soft violet for temperature.

Create a narrow header displaying fictional patient information, bed number, monitoring duration, connection status and a continuously updating clock. Include a prominent alarm status strip that changes colour and displays contextual messages when simulated physiological parameters move outside their configured demonstration ranges.

Divide the main display into horizontal physiological monitoring channels, each featuring a continuously animated waveform on the left and oversized numerical readings on the right. Include a multi-lead ECG trace, a pulse oximetry plethysmograph, an arterial blood pressure waveform and a respiratory waveform. Render the signals using custom drawing with a continuously advancing sweep, subtle measurement grids and realistic-looking synthetic signal variation. Ensure the waveforms remain smooth and responsive as the window resizes.

Display systolic, diastolic and mean arterial pressure readings, heart rate, oxygen saturation, respiratory rate and body temperature. Include miniature historical trend graphs beneath the numerical readings, with animated transitions as values change. Allow individual monitoring channels to be expanded, reordered or temporarily hidden.

Build a retractable simulation control panel that allows users to select fictional patient scenarios, including stable recovery, elevated heart rate, irregular rhythm, reduced oxygen saturation and simulated sensor disconnection. Transition smoothly between scenarios, updating waveforms, numerical readings and alarm states together. Include simulated audible alarms with mute and acknowledgement controls, a visible silence countdown and a timestamped alarm history.

Add a dedicated historical trends mode that replaces the live waveforms with synchronised physiological charts, adjustable time ranges, draggable inspection cursors and recorded event markers. Include a freeze-frame function that allows users to inspect historical waveform segments while monitoring continues in the background.

Create a touch-friendly bottom control strip with clearly recognisable icons for alarm acknowledgement, waveform configuration, historical trends, simulation settings and full-screen mode. Use restrained but purposeful animations, including pulsing heartbeat indicators, flashing alarm boundaries, smoothly scrolling signals and subtle numerical transitions.

Generate all physiological signals and patient information locally using synthetic data. Ensure every control is functional, the application runs without external services, and the simulation is clearly identified as a demonstration not intended for clinical use. The finished application should feel like a premium, purpose-built medical monitoring instrument rather than a general-purpose software dashboard.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- A demonstration, not a medical device and not for clinical use. The patient, every waveform, every reading and the alarm history are generated in code when the app starts.
- Alarm tones play in the browser build only, and only after the first click, tap or key press, because browsers block sound until then. The desktop head shows alarms visually.
- Full screen asks the browser through its Fullscreen API. The automated browsers used to check this run refuse that request, so the key was verified only as far as the request being made on a user gesture.
- On a very short window, such as a phone held sideways, the channel stack scrolls instead of shrinking the readings.
- Poppins, Barlow Condensed and IBM Plex Mono are bundled under the SIL Open Font Licence; the licence texts sit beside the fonts.
