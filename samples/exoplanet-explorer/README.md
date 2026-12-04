# Exoplanet System Explorer

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/exoplanet-explorer/)**

![Exoplanet System Explorer](screenshot.png)

## The prompt

```text
Build an interactive exoplanet system explorer where multiple worlds orbit a central star along elliptical paths against a twinkling starfield, with distinct orbital speeds for inner and outer worlds. Hovering a planet highlights its orbit and displays a floating name badge near the pointer. Clicking a planet smoothly zooms and pans to frame it and opens a bottom inspector drawer showing stat cards (radius, orbital period, surface gravity, equilibrium temperature, distance, and discovery year) plus a concise scientific note. Support quick-jump dots along the bottom, left and right arrow keys, scroll or pinch zoom with plus and minus buttons, ring systems on ringed gas giants, and returning to the full system view on Escape or background click.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- Veyra is a fictional system, so none of its worlds are real discoveries. Orbital period, surface gravity and equilibrium temperature are calculated in code from each world's mass, radius and orbit rather than typed in.
- Orbit spacing, planet sizes and speeds are compressed so that seven worlds fit on one screen. Inner worlds still move faster than outer ones, following Kepler's third law on the compressed radii.
- The "Distance" card is the distance from the star, in AU.
- Scroll, trackpad pinch and the plus and minus buttons were checked in a browser. Two-finger pinch on a touch screen is implemented but was not tried on a real touch device.
