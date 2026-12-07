# Linden Hill Theatre Operations

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/surgical-theatre-ops/)**

![Linden Hill Theatre Operations](screenshot.png)

## The prompt

```text
Build a sophisticated surgical theatre operations dashboard using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by contemporary hospital architecture, Swiss information design and modern transport scheduling systems. Use chalk-white backgrounds, saturated cobalt-blue typography, pale cornflower-blue surfaces and subtle apricot accents. Combine oversized geometric typography for theatre numbers and operational statistics with a highly legible humanist sans-serif for patient information and scheduling details. Use strong alignment, generous spacing, coloured vertical bands and finely ruled timelines. Avoid conventional dashboard cards, dark themes, decorative gradients and generic hospital administration software styling.

Create a prominent full-width header displaying the fictional hospital identity, current date, live clock and surgical department status. Integrate a beautifully designed operational summary directly into the header, using oversized numerical typography to communicate active theatres, scheduled procedures, completed procedures and available capacity.

Make an expansive, interactive surgical scheduling board the centrepiece of the application. Arrange twelve operating theatres as horizontal lanes across a continuous timeline, with oversized theatre numbers and speciality identifiers anchored on the left. Represent scheduled procedures as carefully composed rectangular blocks containing fictional patient identifiers, procedure names, assigned surgical teams and estimated durations. Give each surgical speciality a distinctive, carefully coordinated colour identity.

Display a continuously advancing current-time indicator across the entire scheduling board. Show procedures progressing in real time, with completed portions gradually filling their corresponding schedule blocks. Visually distinguish preparation, simulated procedure activity, recovery handover, theatre cleaning and turnaround periods. Include subtle animations when procedures begin, finish or change status.

Implement drag-and-drop rescheduling, adjustable procedure durations, theatre reassignment and interactive filtering by surgical speciality, practitioner and theatre status. Highlight illustrative scheduling conflicts, unavailable equipment and overlapping team assignments immediately. Include undo and redo functionality and smoothly animated rearrangement of affected scheduling blocks.

Create a dedicated theatre occupancy workspace featuring a beautifully illustrated architectural floor plan of the surgical department. Render operating theatres, preparation rooms, recovery areas, equipment storage and connecting corridors using crisp architectural linework and subtle dimensional shading. Colour individual rooms according to their current simulated occupancy status. Animate transitions as theatres become available, enter preparation or undergo cleaning.

Selecting a theatre should reveal an enlarged architectural cutaway showing the operating table, lighting systems, anaesthesia workstation, medical equipment and staff positions through simplified technical illustrations. Display the current procedure, equipment availability, assigned personnel and estimated turnaround time alongside the illustration.

Build an interactive equipment management workspace featuring detailed, consistently styled illustrations of surgical lights, operating tables, ultrasound machines, endoscopy towers, imaging equipment and other fictional medical devices. Organise equipment into a visual availability matrix that distinguishes items currently in use, available, reserved, undergoing cleaning or scheduled for maintenance. Allow equipment to be assigned to fictional procedures and highlight conflicting reservations.

Create a sophisticated surgical team scheduling interface using vertically arranged staff profiles and horizontal availability timelines. Include fictional surgeons, anaesthetists, theatre nurses and support personnel. Allow users to inspect team assignments, availability, scheduled breaks and upcoming procedures. Synchronise all personnel assignments with the main scheduling board.

Design a procedure detail drawer that slides into view when a scheduled procedure is selected. Include fictional patient information, assigned theatre, scheduled duration, equipment reservations, personnel assignments and a chronological record of administrative milestones. Present preparation status using an elegant vertical progression diagram with clearly differentiated completed, active and pending stages.

Add a dedicated turnaround analysis workspace featuring interactive timeline comparisons between theatres, distributions of fictional procedure durations, theatre utilisation charts and historical turnaround trends. Use beautifully composed stacked horizontal bar charts, circular utilisation diagrams and annotated time-series visualisations. Allow users to explore historical periods and compare individual surgical specialities.

Include a live coordination feed displaying fictional operational events such as theatre availability changes, equipment deliveries, delayed procedures and completed cleaning activities. Selecting an event should navigate directly to the associated theatre, procedure or equipment record.

Create a visually striking full-screen wallboard mode designed for large displays in hospital coordination centres. Replace detailed controls with enormous theatre numbers, highly legible status typography, procedure progress indicators and estimated availability times. Arrange the twelve theatres into a tightly composed architectural grid that remains readable from across a room. Include smooth status transitions and optional automatic cycling between scheduling, occupancy and equipment overview screens.

Provide several selectable demonstration scenarios, including a quiet morning schedule, a fully occupied surgical department, unexpected procedure delays, temporary equipment unavailability and the end-of-day transition. Include adjustable simulation speed, pause, reset and historical playback controls.

Populate the application with twelve operating theatres, at least eighty fictional procedures, multiple surgical teams, a detailed equipment inventory and several weeks of synthetic operational history. Maintain a coherent scheduling model so that theatre occupancy, equipment reservations, personnel assignments and operational statistics remain synchronised.

Use custom drawing extensively for architectural floor plans, equipment illustrations, scheduling timelines and analytical visualisations. Include elegant transitions between workspaces, smooth timeline navigation, animated procedure progress, responsive drag-and-drop interactions and refined typographic animations. Prioritise clarity, responsiveness and calm operational communication over unnecessary visual decoration.

Generate all patient information, procedure records, personnel profiles, equipment inventories and operational events locally. Bundle all required visual assets and ensure the application runs without external services. Ensure every visible control is functional and clearly identify the application as a fictional administrative simulation without clinical decision-making capabilities or real patient information.

The finished application should resemble a bespoke surgical operations platform commissioned by a world-class private hospital, demonstrating Avalonia's ability to deliver sophisticated scheduling interfaces, interactive architectural visualisations, large-format operational displays and beautifully designed healthcare management software.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Opus 5.5) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- Linden Hill, its patients, staff, procedures, equipment and 28 days of history are invented and generated in the browser. It is an administrative scheduling simulation only.
- Keyboard: Space plays or pauses, Ctrl+Z and Ctrl+Y undo and redo, W opens the wallboard, Esc closes panels, and arrow keys move a selected case (Shift+arrows resize it).
