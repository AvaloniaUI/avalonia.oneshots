# Isotherm

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/pcb-thermal-workstation/)**

![Isotherm](screenshot.png)

## The prompt

```text
Build a professional PCB thermal analysis workstation using Avalonia, targeting desktop and WebAssembly. Use a cool off-white background, brushed aluminium-inspired surfaces, slate-blue typography and thin technical dividers. Draw inspiration from precision electronics laboratory equipment and modern CAD software. Avoid conventional dashboard cards, excessive rounded corners and decorative gradients outside of the thermal visualisations. Use a condensed sans-serif font for interface labels, a technical monospace font for component references and numerical measurements, and a bold geometric font for prominent temperature readings. Reserve vivid colours almost exclusively for thermal data, allowing the circuit board visualisation to dominate the interface.

Create a large central engineering canvas displaying a highly detailed, realistically rendered printed circuit board populated with integrated circuits, capacitors, resistors, connectors, voltage regulators, copper traces and mounting holes. Include component reference designators, solder pads and subtle surface textures. Support smooth zooming, panning and rotation, with selectable viewing modes for physical board appearance, thermal imaging, thermal overlay and component outlines.

Generate a continuously evolving synthetic thermal simulation, with heat radiating from individual components and gradually dissipating across the board. Render temperature distribution using smooth, interpolated heatmaps rather than discrete coloured circles. Include selectable thermal palettes such as Ironbow, Inferno, Rainbow and Greyscale, alongside an adjustable temperature scale and thermal overlay opacity. Add an interactive vertical temperature legend with draggable upper and lower boundaries.

Create a compact left-hand component explorer with a searchable hierarchical tree organised by component type. Display live temperature readings alongside component reference designators, using small coloured indicators to communicate thermal status. Selecting a component should smoothly centre the canvas on its location, highlight its outline and reveal its properties. Hovering over the circuit board should display local temperature, component identification and canvas coordinates.

Build a right-hand inspection panel containing detailed information about the selected component, including power dissipation, package type, current temperature, simulated thermal resistance and maximum rated temperature. Include a live temperature history chart, an illustrative thermal headroom indicator and a compact cross-sectional visualisation showing heat transfer through the component, solder joints and PCB layers.

Add interactive thermal analysis tools for placing temperature probes, drawing measurement regions, identifying hotspots and measuring temperature gradients between two points. Allow multiple probes to remain visible simultaneously, connected to floating numerical labels by thin technical leader lines. Include a comparison mode with a draggable split-view divider showing the thermal difference between two simulated operating conditions.

Along the bottom of the application, create an expandable simulation timeline with playback controls, a draggable time scrubber and temperature history graphs for monitored components. Provide adjustable simulation parameters for ambient temperature, airflow, component power load and heatsink configuration. Changes should visibly influence the synthetic temperature distribution, with smooth transitions as the board heats and cools.

Include three distinct selectable PCB designs: a compact IoT sensor board, a high-power motor controller and a densely populated computing module. Give each a unique physical layout, component inventory and simulated thermal characteristics.

Use custom drawing to produce detailed circuit boards, smooth thermal maps, technical overlays and responsive interactions. Include precise cursor feedback, animated selection outlines and smooth canvas navigation, while keeping the surrounding interface restrained and professional.

Generate all circuit board geometry, component information and thermal simulation data locally, without external services. Ensure every control is functional and clearly identify the thermal simulation as illustrative rather than an engineering-validated analysis. The finished application should resemble premium electronics engineering software used by hardware development teams, not a generic monitoring dashboard.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1), TreeDataGrid (`Avalonia.Controls.TreeDataGrid` 12.3.3) |

## Notes

- An illustrative simulation, not engineering-validated. The three boards, every part value and every temperature are synthetic and generated in code when the app starts; do not use the numbers for design decisions.
