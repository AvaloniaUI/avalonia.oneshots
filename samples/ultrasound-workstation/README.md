# Aubera S9 Ultrasound Workstation

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/ultrasound-workstation/)**

![Aubera S9 Ultrasound Workstation](screenshot.png)

## The prompt

```text
Build a sophisticated medical ultrasound imaging workstation using Avalonia, targeting desktop and WebAssembly. Draw inspiration from next-generation portable diagnostic equipment and premium industrial product design. Establish a distinctive visual identity using deep aubergine instrument surfaces, soft lavender-grey controls, warm white typography and restrained coral accents. Contrast the softly sculpted physical-style controls with a deep black, precisely rendered imaging workspace. Use a contemporary humanist sans-serif font for interface controls and a compact monospace font for imaging parameters and measurements. Avoid conventional dashboard layouts, navigation sidebars and collections of cards. The application should feel like the integrated interface of a beautifully engineered medical imaging device.

Make a large, continuously animated ultrasound viewport the centrepiece of the application. Generate realistic-looking synthetic ultrasound imagery featuring anatomical structures, tissue boundaries, fluid-filled regions, acoustic shadows and characteristic ultrasound speckle. Render the imagery using procedural textures and layered anatomical geometry rather than simple geometric placeholders or static photographs. Include both sector-shaped and rectangular imaging fields, depending on the selected virtual transducer.

Create an interactive anatomical reference illustration alongside the imaging viewport, showing the position and orientation of a virtual ultrasound probe on a synthetic anatomical model. Allow users to drag, rotate and tilt the probe, with the ultrasound imagery responding coherently to its position and orientation. Include smooth transitions between neighbouring anatomical cross-sections, subtle tissue movement and changing acoustic patterns.

Implement several selectable imaging modes, including conventional greyscale B-mode, colour Doppler, M-mode and an illustrative spectral Doppler view. In colour Doppler mode, overlay animated red and blue flow visualisations within synthetic blood vessels, with an adjustable colour scale and independently configurable overlay opacity. In M-mode, display a continuously evolving representation of tissue movement over time. Include a split-screen mode for comparing different imaging representations simultaneously.

Build a beautifully designed touch control surface beneath the imaging display, inspired by physical ultrasound consoles. Include large rotary controls for gain, imaging depth, frequency, dynamic range and focal position. Make each adjustment visibly influence the generated imagery. Incorporate illuminated mode-selection buttons, recessed sliders and an oversized, tactile freeze-frame control.

Add an interactive time-gain compensation interface featuring a vertical bank of eight independently adjustable sliders corresponding to different imaging depths. Display a smooth compensation curve alongside the sliders and update the brightness distribution of the ultrasound imagery immediately as adjustments are made.

Create a compact imaging preset selector with distinctive anatomical illustrations for cardiac, abdominal, vascular, musculoskeletal and thyroid examinations. Each preset should load a unique synthetic anatomical environment, virtual transducer configuration and imaging presentation. Give each examination its own characteristic movement, tissue appearance and visual structure.

Implement precision measurement tools for distance, circumference, area and angle measurements. Allow users to place and reposition calipers, draw elliptical regions, trace freehand boundaries and attach text annotations directly to the imaging viewport. Include draggable measurement handles, fine dotted leader lines, calibrated demonstration rulers and dynamically updated numerical labels.

Build a cine playback interface that continuously retains recent simulated imaging frames. Freezing the live scan should reveal an interactive filmstrip with thumbnail previews, frame-by-frame navigation, variable playback speeds and a draggable timeline scrubber. Allow individual frames and short simulated imaging sequences to be captured into the current examination record.

Create an examination review workspace resembling an illuminated medical imaging lightbox. Arrange captured images into a flexible contact sheet, with examination metadata, measurement overlays and annotations. Support side-by-side comparisons, image magnification, annotation editing and an examination summary containing selected imagery and recorded illustrative measurements.

Include a virtual transducer selection interface featuring beautifully rendered illustrations of linear, convex and phased-array probes. Selecting a transducer should change the imaging field geometry, synthetic image characteristics and available demonstration presets. Animate the transition between transducers and provide clear visual feedback when a new probe becomes active.

Use custom drawing extensively for ultrasound rendering, procedural tissue textures, measurement overlays, anatomical illustrations and instrument controls. Include subtle acoustic interference patterns, continuously evolving speckle, smooth anatomical motion, responsive rotary controls and refined illumination effects. Prioritise visual authenticity and immediate interaction feedback over decorative animation.

Ensure the interface adapts between a landscape workstation configuration and a compact tablet-style portable ultrasound device. In compact mode, transform the physical-style control surface into a retractable touchscreen panel without compromising the imaging workspace.

Generate all anatomical geometry, ultrasound imagery, examination records and physiological movement locally. Bundle all required assets and ensure the application runs without external services or physical medical equipment. Maintain a coherent simulation model so that probe movement, imaging adjustments, captured frames and annotations remain consistent. Ensure every visible control is functional and clearly identify the application as an illustrative, non-clinical simulation without diagnostic capabilities.

The finished application should resemble a flagship portable ultrasound system commissioned by a world-class medical equipment manufacturer, demonstrating Avalonia's capabilities in real-time image processing, sophisticated custom rendering, precision interactions and premium embedded touchscreen experiences.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- An illustrative, non-clinical simulation. Every image is synthesised in code from a simplified anatomical model; nothing here is patient data and nothing is suitable for diagnosis or training.
- The exam record lives in memory only and is cleared when the page reloads.
