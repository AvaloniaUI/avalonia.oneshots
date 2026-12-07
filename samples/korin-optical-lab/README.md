# Kōrin Optical Lab

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/korin-optical-lab/)**

![Kōrin Optical Lab](screenshot.png)

## The prompt

```text
Build a sophisticated optometry examination workstation using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by Japanese precision optical equipment, contemporary optical laboratories and minimalist exhibition design. Use icy blue backgrounds, satin silver surfaces, warm white plotting areas, near-black typography and vivid vermilion accents. Combine an ultra-light geometric font for prominent examination values with a compact modern sans-serif for interface controls and a precision monospace font for optical measurements. Incorporate circular optical viewports, concentric measurement scales, finely engraved markings and subtle translucent surfaces. Avoid conventional dashboard cards, generic healthcare software styling and unnecessary decorative elements.

Create a beautifully composed examination workspace organised around two enormous circular optical viewports representing the left and right eyes. Display detailed synthetic retinal imagery within each viewport, surrounded by concentric measurement markings, examination metadata and subtle optical instrument controls. Generate realistic-looking retinal textures featuring branching blood vessels, the optic disc, macula and organic variations in pigmentation. Give each fictional patient a distinctive and consistent retinal appearance.

Implement smooth retinal image magnification, panning, rotation, brightness adjustment and contrast enhancement. Include selectable full-colour, red-free and greyscale imaging modes. Allow users to synchronise navigation between both eyes, overlay historical images and inspect changes using a draggable comparison divider.

Create a sophisticated visual field analysis workspace featuring large circular sensitivity maps, greyscale field plots, colour-coded deviation maps and precisely arranged numerical measurement grids. Use delicate radial guides and beautifully rendered interpolated contours to represent synthetic visual field measurements. Allow users to select individual measurement locations, inspect historical values and compare corresponding regions between both eyes.

Build an interactive visual field examination simulator inspired by the interior of a perimeter instrument. Present a softly illuminated hemispherical field with a central fixation point and animated peripheral light stimuli. Provide a demonstration mode showing a fictional patient's simulated responses appearing progressively on the corresponding visual field map. Include adjustable simulation speed, examination progress, response history and illustrative reliability indicators. Keep the experience explicitly synthetic rather than attempting to measure the actual user's vision.

Create an optical coherence tomography workspace displaying detailed synthetic cross-sectional retinal imagery. Render recognisable retinal layers using organic curves, fine procedural textures and characteristic monochromatic imaging patterns. Include an accompanying retinal surface image with a draggable scan-position indicator that updates the corresponding cross-section. Provide interactive layer overlays, illustrative thickness measurements and a colour-coded retinal thickness map.

Build a beautifully designed refraction examination workspace featuring an interactive illustration of a modern phoropter. Render individual optical lens assemblies, rotating adjustment mechanisms and engraved measurement scales. Allow users to adjust illustrative sphere, cylinder and axis values using tactile rotary controls. Display a corresponding synthetic optical ray diagram and simulated changes in image clarity. Include a fictional visual acuity chart that responds to the demonstration settings without providing actual vision testing or prescription recommendations.

Create a dedicated anterior eye examination workspace featuring detailed synthetic close-up imagery of the iris, pupil, cornea and surrounding structures. Include adjustable slit-lamp illumination, magnification and viewing angle controls. Render a movable beam of light across the illustrated eye, with subtle reflections, translucent corneal surfaces and realistic-looking optical effects.

Implement precision annotation tools for distance measurements, elliptical regions, freehand outlines, point markers and text labels. Render annotations using delicate vermilion overlays, thin technical leader lines and draggable measurement handles. Ensure annotations remain correctly positioned as imagery is magnified, rotated or repositioned.

Design a historical examination explorer inspired by an archive of photographic contact sheets. Present previous examinations as elegantly arranged collections of retinal photographs, visual field charts, optical measurements and recorded observations. Allow users to select multiple examinations and compare them through synchronised image viewers, chronological timelines and interactive measurement trends.

Build a patient examination journal containing fictional patient information, examination histories, recorded optical measurements, imagery and administrative notes. Include instant search, examination filtering and an interactive timeline. Selecting a historical observation should restore the associated imaging view, magnification and annotation state.

Include a patient consultation mode that transforms the technical workstation into an immersive visual presentation. Use enlarged anatomical illustrations, animated optical ray diagrams and simplified comparisons between examination records. Allow users to explore illustrative eye anatomy through interactive cross-sections, selectable structures and adjustable viewing angles.

Create an exceptionally refined examination report preview inspired by premium scientific publications and optical instrument documentation. Combine retinal imagery, visual field maps, historical comparisons, annotated measurements and fictional examination notes within a beautifully typeset document. Allow users to customise the report composition and export synthetic examination summaries.

Populate the application with at least fifteen fictional patients, each possessing unique iris patterns, retinal geometry, visual field datasets, optical measurements and multiple historical examination records. Maintain consistency across all imaging modes and historical comparisons.

Use efficient custom drawing extensively for retinal imagery, optical ray diagrams, visual field visualisations, anatomical illustrations and precision measurement overlays. Include exceptionally smooth optical magnification, animated aperture transitions, rotating instrument controls, subtle lens reflections and precise cursor feedback. Prioritise visual authenticity, optical precision and responsive interactions over decorative animation.

Generate all patient information, retinal imagery, visual field measurements, anatomical geometry and examination records locally. Bundle everything required to run without external services or physical optical equipment. Ensure every visible control is functional and clearly identify the application as an illustrative, non-clinical simulation without diagnostic capabilities, real vision testing or prescription generation.

The finished application should resemble a flagship ophthalmic imaging and examination platform commissioned by a world-class Japanese optical instrumentation manufacturer, demonstrating Avalonia's capabilities in high-resolution scientific imaging, sophisticated graphical visualisation, precision instrument controls and beautifully engineered medical software.
```

## Details

| | |
|---|---|
| Built by | OpenAI Codex (GPT-6) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia Controls Charts 12.3.1 |

## Notes

The atlas contains 16 fictional patients and 64 synthetic examinations. Annotations, saved views and journal edits last for the current session. Exporting a report saves a standalone HTML document with the selected images and measurements.
