# Quartermaster LCS-7 Logistics Workstation

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/quartermaster/)**

![Quartermaster LCS-7 Logistics Workstation](screenshot.png)

## The prompt

```text
Build a sophisticated military logistics and equipment management workstation using Avalonia, targeting desktop and WebAssembly. Establish a distinctive visual identity inspired by military field manuals, vintage equipment identification plates and contemporary defence engineering software. Use desert-sand backgrounds, olive-drab structural elements, deep charcoal typography and restrained burnt-orange accents. Incorporate subtle paper textures, stencilled equipment identifiers, technical illustrations and finely ruled engineering grids. Combine bold condensed typography for section headings with a military-inspired monospace font for serial numbers, inventory codes and timestamps. Avoid conventional dashboard cards, excessive rounded corners, camouflage patterns and cinematic command centre styling. The application should feel authoritative, utilitarian and meticulously engineered.

Create a prominent header resembling an equipment identification plate, displaying a fictional logistics organisation, facility designation, inventory reporting period and synchronisation status. Include a horizontal navigation strip for equipment inventory, maintenance, warehousing, procurement and personnel administration.

Make the equipment inventory workspace a visually striking collection of illustrated asset profiles. Include detailed side-profile technical illustrations of transport trucks, utility vehicles, engineering equipment, mobile generators, field ambulances, communications equipment and portable infrastructure. Render each equipment type with consistent proportions, subtle dimensional shading and fine technical annotations. Display individual asset identifiers, equipment condition, service history and administrative availability directly alongside the illustrations.

Allow users to switch between an illustrated equipment catalogue, a dense inventory table and a visual equipment condition matrix. Include instant search, multi-column sorting, advanced filtering, configurable grouping and bulk selection. Selecting an asset should open an expansive technical dossier featuring an enlarged equipment illustration, component diagrams, fictional specifications, inspection records and maintenance history.

Create an interactive maintenance workspace centred around a large horizontal scheduling board. Arrange equipment assets vertically and calendar dates horizontally, with colour-coded maintenance periods, inspection appointments and service milestones. Support drag-and-drop rescheduling, adjustable appointment durations and filtering by equipment category, maintenance facility and assigned technician. Include expandable maintenance records with parts requirements, historical servicing information and administrative completion checklists.

Build a beautifully illustrated equipment inspection experience. Display individual equipment assets in an exploded-view or cutaway technical illustration, with selectable mechanical subsystems and numbered component references. Selecting a subsystem should reveal fictional inspection observations, service records and replacement part information. Allow users to record illustrative inspection findings and attach annotations directly to equipment diagrams.

Create an interactive warehouse management workspace featuring an isometric illustration of a fictional storage facility, complete with shelving, storage containers, equipment bays and loading areas. Use subtle graphical overlays to represent occupancy, inventory categories and storage conditions. Selecting a storage location should reveal its contents, available capacity and historical inventory movements. Include a searchable spare-parts catalogue with technical illustrations, stock quantities and simulated replenishment records.

Design an equipment availability overview using large, precisely arranged waffle charts and equipment silhouettes rather than conventional metric cards. Represent individual assets as miniature graphical units, grouped by equipment category and coloured according to their administrative condition: available, undergoing inspection, scheduled for maintenance or awaiting replacement parts. Make every graphical unit selectable, providing immediate access to its corresponding equipment dossier.

Include a procurement and supply administration workspace featuring purchase requests, supplier records, outstanding deliveries and historical expenditure. Present individual procurement records as beautifully typeset administrative documents with interactive approval states, expandable line items and delivery progress timelines.

Add a historical analysis workspace with interactive equipment lifecycle charts, maintenance expenditure trends, inventory turnover visualisations and service completion statistics. Include synchronised time ranges, draggable inspection cursors and comparisons between equipment categories.

Create a dedicated reporting experience inspired by printed military administrative documents. Combine large stencilled headings, carefully arranged tables, equipment illustrations and formal document numbering. Allow users to configure report contents, preview generated documents and export fictional inventory and maintenance summaries.

Populate the application with at least 250 fictional equipment assets across multiple maintenance and storage facilities, alongside spare-parts inventories, supplier records and twelve months of synthetic maintenance history. Give each equipment category a distinctive visual identity and ensure individual assets have coherent, interconnected records.

Use custom drawing extensively for equipment silhouettes, technical illustrations, warehouse visualisations, condition matrices and scheduling interfaces. Include smooth transitions between equipment profiles, animated technical annotations, tactile selection feedback and responsive panel resizing. Prioritise information density, precision and operational clarity over decorative animation.

Generate all equipment illustrations, inventory records, maintenance schedules and administrative information locally. Maintain a coherent data model so that inventory movements, equipment condition, maintenance records and procurement activity remain synchronised. Persist changes locally where supported. Use entirely fictional organisations, facilities and equipment records, with no operational military data, tactical planning, weapons management or external service dependencies. Ensure every visible control is functional within the demonstration.

The finished application should resemble a bespoke equipment lifecycle and logistics management system commissioned by a major European defence engineering company, demonstrating Avalonia's ability to deliver sophisticated asset management software, complex technical visualisations and information-dense enterprise interfaces.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1), TreeDataGrid (`Avalonia.Controls.TreeDataGrid` 12.3.3) |

## Notes

- Every organisation, asset, part, supplier and record is fictional and generated in code from fixed seeds; nothing is fetched. The reporting date is fixed at 7 December 2026 so the twelve months of history stay coherent.
- Changes are kept in the browser's local storage (a file under the user profile on desktop). RESTORE in the header returns to the baseline register.
- Dragging on the maintenance board, the analysis range strip and the panel dividers needs a pointer; on a touch screen the MOVE and DURATION keys, the range presets and the stacked layout cover the same actions.
