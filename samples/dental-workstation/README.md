# Linnea Dental Atelier

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/dental-workstation/)**

![Linnea Dental Atelier](screenshot.png)

## The prompt

```text
Build a premium dental practice workstation using Avalonia, targeting desktop and WebAssembly. Establish a refined visual identity inspired by contemporary Scandinavian dental clinics, anatomical textbooks and sophisticated healthcare branding. Use warm porcelain-white backgrounds, muted sage-green surfaces, deep forest-green typography and subtle copper accents. Combine an elegant humanist serif font for patient names and section headings with a highly legible sans-serif for clinical information and controls. Use generous spacing, delicate dividers, beautifully drawn anatomical illustrations and subtle paper-like textures. Avoid generic hospital software styling, conventional dashboard cards and excessive visual clutter.

Create a slim vertical navigation rail with custom illustrated icons for patients, dental examinations, appointments, treatment records, imaging and practice management. Include a beautifully composed patient header displaying fictional patient information, appointment history, relevant clinical notes and a small illustrated patient portrait.

Make an interactive anatomical dental chart the centrepiece of the patient examination workspace. Render all 32 permanent teeth with detailed, individually recognisable anatomical shapes, subtle enamel shading, realistic contours and clearly labelled FDI tooth numbers. Arrange the teeth in natural upper and lower dental arches rather than a simple rectangular grid. Include selectable anatomical, conventional odontogram and individual tooth views.

Allow users to select individual teeth or multiple teeth, with elegant animated selection outlines. Selecting a tooth should reveal an enlarged anatomical illustration with separately selectable mesial, distal, occlusal, buccal and lingual surfaces. Implement an interactive charting system that allows users to record illustrative findings, existing restorations, missing teeth, crowns, implants and historical treatments. Represent each condition using distinctive graphical overlays, colours and patterns directly on the anatomical illustrations.

Build a contextual tooth inspection panel containing recorded findings, historical observations, associated imagery and treatment records. Include an interactive chronological timeline that allows users to explore how the condition and appearance of an individual tooth have changed across previous appointments.

Create a dedicated periodontal charting workspace displaying detailed illustrations of teeth and surrounding gum tissue, with interactive measurement markers, editable fictional observations and graphical representations of historical changes. Allow users to compare synthetic examination records using a draggable before-and-after divider.

Include a dental imaging workspace with realistic-looking synthetic panoramic radiographs, bitewing images and intraoral photographs. Provide smooth zooming, panning, brightness and contrast adjustment, image annotations and side-by-side comparisons. Synchronise image selections with the anatomical dental chart, highlighting the corresponding teeth when relevant.

Design a treatment planning workspace featuring a visual sequence of proposed, scheduled and completed fictional procedures. Allow users to associate procedures with specific teeth, arrange appointments, record estimated costs and track completion. Display treatment progress directly on the anatomical chart, with selectable overlays distinguishing historical records from illustrative future plans.

Build a sophisticated appointment management experience centred around an interactive weekly calendar. Organise appointments into vertical columns representing individual practitioners and treatment rooms. Use muted botanical colours to distinguish appointment types, with compact patient information and contextual status indicators. Support drag-and-drop rescheduling, adjustable appointment durations, practitioner filtering and animated transitions between daily, weekly and monthly views.

Create a patient history experience resembling a beautifully organised clinical journal, combining chronological examination notes, treatment records, annotated imagery, appointment summaries and fictional correspondence. Include searchable entries, expandable records and filtering by tooth, practitioner or appointment type.

Add a patient-facing consultation mode that transforms the clinical interface into a simplified, visually engaging presentation. Use enlarged anatomical illustrations, gentle animations and accessible language to communicate recorded findings and illustrate proposed treatments. Allow practitioners to navigate through the consultation as a sequence of interactive presentation screens.

Populate the application with at least twenty fictional patients, multiple practitioners, several weeks of appointments and coherent historical examination records. Give each patient a distinctive dental chart, treatment history and collection of synthetic imaging assets.

Use purposeful animations throughout, including smooth anatomical zooming, transitions between examination views, animated chart overlays, calendar interactions and elegantly expanding inspection panels. Prioritise visual clarity, precise interaction and a calm, reassuring atmosphere. Ensure the interface works comfortably with mouse, keyboard and touchscreen input.

Generate all patient information, dental illustrations, imaging assets, appointment records and treatment histories locally. Maintain a coherent data model so that chart annotations, patient histories, appointments and treatment records remain synchronised. Persist changes locally where supported. Ensure every visible control is functional and the application runs without external services. Clearly identify it as a fictional demonstration, with no diagnostic capabilities, clinical recommendations or real patient information.

The finished application should resemble a bespoke clinical workstation commissioned by a luxury private dental practice, demonstrating Avalonia's ability to combine sophisticated anatomical visualisation, complex interactive charting, scheduling and beautifully considered healthcare software design.
```

## Details

| | |
|---|---|
| Built by | Claude Code, Claude Fable 5.2 |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts |

## Notes

- A fictional demonstration. Every patient, practitioner, image, letter and record is invented and generated in code; nothing here diagnoses, recommends or advises.
- The prompt names desktop and WebAssembly. This repo ships the browser build with a desktop head for tooling; no mobile head was built.
- Changes are kept in the browser's local storage (a local file on desktop). "Reset the demonstration" under Practice restores the generated data.
- Fonts: Spectral and Inter, both embedded under the SIL Open Font License.
