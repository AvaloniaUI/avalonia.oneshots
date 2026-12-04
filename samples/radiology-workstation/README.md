# Graphite RV

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/radiology-workstation/)**

![Graphite RV](screenshot.png)

## The prompt

```text
Build a professional radiology imaging workstation using Avalonia, targeting desktop and WebAssembly, with a near-black graphite interface inspired by specialist clinical imaging equipment. Avoid rounded cards, gradients, decorative illustrations and conventional dashboard layouts. Instead, use thin metallic dividers, square-edged panels, compact toolbars and a tightly controlled visual hierarchy. Use a condensed sans-serif font for interface labels and a monospace font for imaging metadata, measurements and anatomical coordinates. Keep the interface almost entirely monochromatic, with electric cyan for active tools and selections, amber for measurement overlays and muted green for completed annotations.

Create a slim patient information header displaying fictional patient details, study date, accession number and imaging modality. Below it, place a horizontal toolbar with icon-based tools for selection, pan, zoom, window/level adjustment, distance measurement, angle measurement, elliptical regions of interest, text annotations, image inversion and viewport layout selection.

Build a collapsible left sidebar containing a study browser with expandable imaging series, realistic scan thumbnails, modality indicators and image counts. Make the central imaging workspace occupy most of the available screen, with selectable single, dual and quad viewport layouts. Populate the viewports with a coherent, realistic-looking synthetic CT volume showing anatomical structures, including bone, soft tissue and internal organs. Support axial, sagittal and coronal views with synchronised crosshairs, mouse-wheel slice navigation, smooth zooming and image panning. Overlay compact DICOM-style metadata, anatomical orientation markers, calibrated scale rulers, slice numbers and window/level values directly onto each viewport.

Implement interactive window and level adjustment by dragging directly on the image, alongside selectable presets for bone, lung, brain and soft tissue. Allow users to draw, select, reposition and delete measurement lines, angles, elliptical regions and text annotations, with draggable handles and dynamically updated measurement labels. Include a collapsible right-hand panel displaying imaging properties, a greyscale intensity histogram with adjustable window boundaries, and a searchable list of annotations that navigates to the corresponding image slice when selected.

At the bottom of the workspace, add a compact cine playback strip with play/pause controls, playback speed selection, frame stepping and a draggable slice scrubber with thumbnail previews. Include keyboard shortcuts, contextual tooltips, double-click viewport maximisation and a full-screen reading mode that hides surrounding interface elements.

Make interactions immediate and precise, with subtle crosshair transitions, smooth panel resizing and restrained visual feedback rather than decorative animations. Use entirely synthetic patient information and imaging data, bundle everything required to run the application without external services, and ensure all controls are functional rather than decorative. Clearly identify the application as a demonstration not intended for clinical use. The finished application should resemble sophisticated radiology software designed for experienced professionals, not a generic administrative dashboard.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- A demonstration, not a medical device. The patient, the studies and the CT volume (256 x 192 x 144 voxels) are generated in code when the app starts; nothing is real anatomy.
- Reading mode hides the surrounding interface. The desktop head also takes the window full-screen; in the browser, use the browser's own full-screen for that.
- Tuned for mouse and keyboard. There is no pinch-to-zoom, so on a touch screen use the zoom tool.
- Barlow Condensed and IBM Plex Mono are bundled under the SIL Open Font Licence; the licence texts sit beside the fonts.
