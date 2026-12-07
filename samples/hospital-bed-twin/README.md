# Atrium

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/hospital-bed-twin/)**

![Atrium](screenshot.png)

## The prompt

```text
Build a sophisticated hospital bed management and patient flow application using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by architectural scale models, contemporary hospital wayfinding and beautifully illustrated city maps. Use warm ivory backgrounds, deep ink-blue typography, pale butter-yellow structural surfaces and carefully coordinated pastel colours to distinguish hospital departments. Use expressive geometric typography for ward names and floor numbers, a humanist sans-serif for administrative information and tabular numerals for occupancy statistics. Incorporate subtle architectural shadows, fine technical linework and generous negative space. Avoid conventional dashboard cards, dark themes and generic healthcare administration software styling.

Make an expansive, interactive isometric architectural model of a fictional seven-storey hospital the centrepiece of the application. Render each floor as a detailed architectural cutaway, revealing individual patient rooms, nursing stations, corridors, lifts, reception areas and shared facilities. Include beautifully illustrated hospital beds, furniture, medical equipment and miniature environmental details. Give each department a distinctive architectural colour identity while maintaining a consistent visual language throughout the building.

Create an interactive exploded-building view in which individual floors appear suspended above one another. Allow users to select a floor, causing the surrounding floors to gently separate while the selected floor enlarges into the primary workspace. Support smooth zooming, panning, rotation and transitions between isometric and orthographic floor plan views.

Represent every hospital bed as an individually interactive graphical object within its corresponding room. Communicate bed status through coloured bedding, illuminated bedside markers and small graphical symbols rather than overwhelming the architectural model with coloured rectangles. Distinguish occupied, available, reserved, awaiting cleaning, undergoing maintenance and temporarily unavailable beds. Include subtle animations as individual bed states change.

Create a beautifully composed vertical floor navigator resembling an architectural building directory. Display each floor's department names, total capacity and occupancy using miniature floor silhouettes and segmented graphical indicators. Allow users to navigate instantly between intensive care, general medicine, orthopaedics, maternity, paediatrics, surgical recovery and other fictional hospital departments.

Build an interactive patient transfer workspace that allows users to select fictional patients and explore available destination beds. Support drag-and-drop administrative bed assignments, transfer reservations and simulated patient movements between wards. Visualise transfers using animated dotted paths travelling through hospital corridors, lifts and connecting floors. Include a transfer confirmation interface displaying the origin, destination, reservation status and administrative handover information.

Create a dedicated patient flow visualisation using a large interactive Sankey diagram showing synthetic patient movements between admissions, hospital departments and discharge destinations. Animate the width of connecting streams as patient volumes change. Selecting a department or flow should highlight the corresponding area of the architectural hospital model.

Build a contextual room inspection panel that appears when a patient room or bed is selected. Include an enlarged architectural illustration of the room, its individual beds, fictional equipment inventory, occupancy history and current administrative status. Allow users to inspect fictional patient records, update bed availability, reserve beds and record illustrative housekeeping or maintenance activities.

Design a sophisticated bed turnover workspace featuring a horizontal operational timeline that illustrates the progression from occupied bed to discharge, cleaning, inspection and renewed availability. Represent individual beds as miniature illustrated objects travelling through these administrative stages. Include estimated availability times, housekeeping assignments and timestamped status changes.

Create a dedicated admissions and discharge workspace organised as an interactive arrivals and departures board. Display fictional patient identifiers, scheduled arrival times, assigned departments, administrative admission status and anticipated discharge times. Allow users to filter, search and manage records while maintaining synchronisation with the architectural hospital model.

Include an alternative high-density bed management view for hospital administrators who prefer tabular information. Arrange beds into expandable department and ward groups, with sortable columns, configurable filters, inline status editing and graphical occupancy indicators. Selecting a bed within the table should navigate directly to its physical location within the hospital model.

Build a historical capacity analysis workspace featuring beautifully composed occupancy heatmaps, stacked area charts, departmental utilisation comparisons and animated patient flow visualisations. Include interactive time ranges, shared inspection cursors and comparisons between different simulated operating periods. Allow users to explore historical occupancy patterns by individual ward, floor or department.

Create a full-screen hospital coordination wallboard designed for large displays. Present the entire hospital as a spectacular architectural cross-section, surrounded by oversized occupancy figures, available bed counts and compact administrative activity indicators. Include automatic cycling between floors and smooth transitions as hospital capacity changes.

Provide several selectable demonstration scenarios, including routine morning admissions, high hospital occupancy, afternoon discharge activity, temporary ward closure and overnight operations. Include a retractable simulation control panel with adjustable arrival frequency, discharge activity, housekeeping duration, simulation speed, pause and reset controls.

Populate the hospital with at least 300 individually identifiable beds, seven distinct floors, multiple departments and several weeks of coherent synthetic occupancy history. Give rooms varied architectural layouts, including private rooms, shared rooms, open wards and specialist accommodation. Ensure every bed, room and department has a consistent physical location and interconnected administrative records.

Use custom drawing extensively for the isometric architecture, detailed room interiors, animated patient movements, floor transitions and analytical visualisations. Employ viewport-aware rendering and appropriate levels of detail to maintain excellent performance in WebAssembly. Include subtle environmental animations, smoothly expanding architectural views, precise selection feedback and responsive drag-and-drop interactions.

Generate all architectural geometry, patient information, occupancy records and operational activity locally. Maintain a coherent simulation model so that bed reservations, patient transfers, admissions, discharges and departmental occupancy remain synchronised. Persist administrative changes locally where supported. Bundle everything required to run without external services and ensure every visible control is functional. Use entirely fictional patient information, with no clinical recommendations, medical triage algorithms or automated clinical placement decisions.

The finished application should resemble a beautifully designed interactive digital twin commissioned by a leading European hospital group, demonstrating Avalonia's ability to combine sophisticated architectural visualisation, complex administrative workflows, real-time data rendering and exceptionally intuitive healthcare management software.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Opus 5.5) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1), TreeDataGrid (`Avalonia.Controls.TreeDataGrid` 12.3.3) |

## Notes

- Every patient, bed, record and history entry is fictional and generated in code. The simulation runs entirely in the page; the session is kept in the browser's local storage (a file on the desktop) and Reset in the simulation panel starts it again.
- The optional "bed bureau" in the simulation panel places waiting patients in a random free bed of their department to keep the simulation moving. It is not a placement recommendation, and every assignment a user makes is chosen by hand.
- Full screen on the wallboard uses the browser's Fullscreen API, which some embedded browsers refuse.
