# Lumenscope

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/pathology-viewer/)**

![Lumenscope](screenshot.png)

## The prompt

```text
Build a sophisticated digital pathology viewer using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by premium optical instruments, contemporary scientific journals and beautifully curated biological specimen collections. Use warm parchment backgrounds, deep plum typography, muted mauve structural surfaces and delicate rose-gold accents. Combine an elegant scientific serif font for specimen names and section headings with a restrained sans-serif for interface controls and a precision monospace font for magnification levels, coordinates and measurements. Avoid conventional dashboard cards, dark themes and generic hospital software styling. The application should feel like a beautifully designed scientific instrument for exploring the microscopic world.

Make an expansive, high-resolution digital microscopy canvas the centrepiece of the application. Generate extraordinarily detailed synthetic histological imagery featuring individual cell nuclei, cellular membranes, connective tissue, glandular structures, blood vessels and extracellular material. Use layered procedural textures, irregular biological geometry and realistic-looking staining patterns inspired by haematoxylin and eosin staining. Avoid repetitive geometric patterns, simplistic circles and obviously artificial tissue structures. The imagery should possess the organic complexity and visual richness of genuine microscopy.

Implement seamless, continuous magnification from an entire tissue specimen down to individual cellular structures. Use a multi-resolution rendering approach that progressively reveals finer biological detail as the user zooms. Include smooth cursor-centred zooming, inertial panning, adjustable image rotation and selectable magnification presets ranging from 2× to 40×. Display a dynamically calibrated demonstration scale bar directly on the microscopy canvas.

Create a floating specimen navigator showing a miniature overview of the entire tissue section, with a draggable viewport rectangle indicating the currently visible region. Allow users to navigate instantly to different areas of the specimen by clicking or dragging within the navigator.

Build a beautifully composed specimen library resembling a physical collection of glass microscope slides. Present individual specimens as realistically illustrated glass slides with tissue samples, printed identification labels, handwritten-style annotations and accession numbers. Include synthetic specimens representing skin, liver, lung, kidney, intestinal tissue, skeletal muscle and neural tissue. Give each specimen distinctive cellular architecture, staining characteristics and microscopic textures.

Create an interactive staining laboratory allowing users to switch between simulated H&E, Masson's trichrome, PAS and immunohistochemistry-inspired visualisations. Transition smoothly between staining representations while preserving the underlying specimen geometry. Include adjustable brightness, contrast, colour balance and stain intensity controls, with immediate visual feedback.

Implement precision annotation tools for freehand outlines, polygons, elliptical regions, distance measurements, area measurements, point markers and text labels. Render annotations using delicate, translucent overlays that preserve the visibility of underlying cellular structures. Include draggable control points, editable annotation properties, colour selection and visibility toggles. Display measurements using appropriate illustrative microscopic units that remain consistent across magnification levels.

Build a specimen annotation journal containing annotated regions, captured images, fictional observations and bookmarked locations. Present each entry with a miniature tissue thumbnail, magnification level and descriptive notes. Selecting an entry should smoothly navigate the microscopy canvas to its associated region and restore the original magnification.

Create a comparative microscopy workspace supporting two or four simultaneously visible specimens. Allow users to synchronise magnification, panning and orientation between viewports. Include a draggable comparison divider for inspecting different simulated staining representations of the same tissue section.

Add an interactive focus exploration mode that simulates microscopy at different focal depths. Provide a beautifully rendered rotary focus control and a vertical focal-plane navigator, allowing users to move through synthetic tissue layers. Subtly change image sharpness, visible cellular detail and overlapping biological structures as the focal plane changes.

Build an illustrative cellular analysis workspace featuring selectable cell boundaries, synthetic nucleus density heatmaps, tissue composition visualisations and interactive measurement distributions. Allow users to toggle graphical analysis layers independently and inspect individual generated cellular features. Derive these visualisations from the synthetic tissue geometry rather than displaying unrelated hardcoded overlays. Do not implement diagnostic classification or disease detection.

Create a full-screen microscopy mode that removes nearly all interface chrome, allowing users to immerse themselves in the tissue imagery. Reveal a minimal floating tool palette when the cursor approaches the screen edges. Include an optional guided specimen tour that smoothly moves between bookmarked microscopic regions, accompanied by descriptive educational annotations.

Design a specimen report preview inspired by beautifully typeset scientific publications. Combine selected microscopy images, annotated regions, specimen information, illustrative measurements and recorded observations within an elegant printable document. Allow users to rearrange captured imagery and customise report contents.

Use efficient custom drawing, procedural image generation, multi-resolution tile rendering and viewport-aware caching to maintain excellent performance in WebAssembly. Avoid generating or retaining enormous full-resolution bitmaps unnecessarily. Include exceptionally smooth magnification transitions, subtle focus adjustments, precise annotation interactions and responsive image navigation. Prioritise the visual authenticity of the tissue imagery above decorative interface effects.

Generate all tissue imagery, specimen records, annotations and cellular geometry locally. Bundle everything required to run without external services, physical microscopy equipment or real patient information. Ensure every visible control is functional and clearly identify the application as an illustrative, non-clinical simulation without diagnostic capabilities.

The finished application should resemble a flagship digital microscopy platform commissioned by a world-class scientific optics manufacturer, demonstrating Avalonia's capabilities in high-resolution image rendering, complex graphical overlays, precision interactions and beautifully crafted scientific software.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Opus 5.5) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia Controls Charts 12.3.1 |

## Notes

Every specimen is generated procedurally on the device; no patient data is involved, and nothing in the app classifies or diagnoses. Annotations, journal entries and figures last for the current session. The report is saved as a PNG image through the browser's save dialog.
