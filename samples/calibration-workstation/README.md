# Etalon CW-6 Sensor Calibration Workstation

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/calibration-workstation/)**

![Etalon CW-6 Sensor Calibration Workstation](screenshot.png)

## The prompt

```text
Build a sophisticated sensor calibration workstation using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by Swiss precision instrumentation, scientific laboratory equipment and beautifully typeset metrology reports. Use pale mint-grey structural surfaces, warm white plotting areas, deep burgundy accents and dark graphite typography. Combine an elegant technical serif font for prominent measurement values and instrument names with a compact sans-serif for controls and a precision monospace font for numerical data. Incorporate finely ruled graph-paper textures, delicate measurement scales and exceptionally crisp technical linework. Avoid conventional dashboard cards, excessive rounded corners and generic industrial software styling.

Create a horizontal instrument header displaying the active calibration session, fictional laboratory identification, environmental conditions, reference instrument status and elapsed measurement time. Include a prominent session progress indicator resembling a precision graduated measurement scale.

Make a large, interactive calibration graph the centrepiece of the application. Display reference measurements against sensor responses, with individual measurement points, fitted calibration curves, uncertainty bands and a dashed ideal-response line. Allow users to switch between linear, polynomial and piecewise interpolation models, with smoothly animated curve transitions. Display calculated coefficients, goodness-of-fit statistics and residual errors alongside the graph.

Directly beneath the primary calibration graph, place a synchronised residual analysis plot showing the deviation of each measurement from the fitted curve. Include configurable tolerance boundaries, colour-coded measurement points and interactive inspection cursors that simultaneously highlight corresponding values across both graphs.

Create an instrument bench visualisation featuring beautifully rendered representations of a reference instrument and the sensor undergoing calibration. Use detailed physical-style equipment illustrations, engraved labels, segmented numerical displays, rotary controls and animated connection indicators. Allow users to adjust the simulated reference input and observe the sensor response, including realistic-looking measurement noise, response delays, drift and hysteresis.

Build a guided calibration sequence interface resembling a laboratory experiment worksheet. Present each measurement stage as a numbered step with a target reference value, stabilisation indicator, captured sensor reading and calculated deviation. Allow measurements to be captured individually or through an animated automated sequence. Display captured points appearing on the calibration graph in real time.

Include an interactive measurement table with editable reference values, recorded readings, correction factors, uncertainty estimates and acceptance status. Support multi-column sorting, row selection, measurement exclusion and repeated observations. Selecting a measurement should highlight its corresponding point on every relevant visualisation, while editing a value should immediately recalculate the fitted curve and associated statistics.

Create a dedicated uncertainty analysis workspace featuring beautifully composed probability distribution curves, interactive confidence intervals and an illustrated breakdown of individual uncertainty contributions. Include adjustable synthetic parameters for reference accuracy, environmental variation, sensor repeatability and measurement resolution.

Provide a hysteresis analysis mode displaying ascending and descending measurement sequences as separate curves. Use translucent shading to emphasise differences between the curves and allow users to inspect individual measurement pairs. Include an animated demonstration showing how the sensor responds differently as the reference input increases and decreases.

Build a sensor comparison workspace allowing multiple instruments to be calibrated against the same simulated reference. Display overlapping calibration curves, comparative deviation plots and a visual matrix of measurement characteristics. Give each sensor a distinctive colour identity and technical illustration.

Include six selectable sensor types: a platinum resistance temperature sensor, a pressure transducer, a strain gauge load cell, a humidity sensor, an optical light sensor and a rotational position encoder. Give each sensor a unique physical appearance, measurement units, response characteristics and synthetic calibration dataset.

Create a historical calibration explorer displaying previous sessions along an interactive chronological timeline. Allow users to compare calibration curves across different dates, inspect long-term sensor drift and review changes in measurement repeatability.

Design a beautifully typeset calibration report preview resembling a formal laboratory certificate. Include instrument identification, environmental conditions, measurement tables, calibration curves, uncertainty summaries and fictional approval information. Allow users to customise report contents and export the demonstration results, clearly marking every report as synthetic and non-certified.

Use custom drawing extensively for calibration curves, instrument illustrations, probability distributions, measurement scales and technical annotations. Include smooth graph navigation, draggable measurement points, precise crosshair interactions, animated curve fitting and subtle mechanical control feedback. Prioritise mathematical coherence, visual precision and immediate responsiveness over decorative animation.

Generate all sensor behaviour, reference measurements, environmental conditions and calibration histories locally using coherent mathematical simulation models. Ensure every visible control is functional and changes propagate consistently across measurements, fitted curves, statistical analyses and reports. Bundle everything required to run without external services or physical instrumentation. Clearly identify the application as an illustrative simulation rather than certified metrology software.

The finished application should resemble a flagship calibration workstation commissioned by a world-class scientific instrumentation manufacturer, demonstrating Avalonia's ability to deliver sophisticated scientific visualisation, interactive mathematical analysis and exceptionally refined engineering software.
```

## Details

| | |
|---|---|
| Built by | Claude Code, Claude Opus 5.5 |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Charts, TreeDataGrid |

## Notes

- A fictional, illustrative simulation. The laboratory, instruments, people, readings and history are invented and generated in code. The certificate and its exports are stamped as synthetic and not certified.
- The prompt names desktop and WebAssembly; the browser build is the one published here.
- Fonts: IBM Plex Serif, IBM Plex Sans Condensed and IBM Plex Mono, embedded under the SIL Open Font License, with Inter as the fallback.
