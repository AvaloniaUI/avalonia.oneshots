# Fairweather

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/forecast-planner/)**

![Fairweather](screenshot.png)

## The prompt

```text
Build a modern cross-platform forecast and daily planning app using Fluent Design principles in Avalonia, incorporating translucent acrylic surfaces, pointer-driven reveal highlights on cards, hierarchical NavigationView navigation, animated weather and status icons, hourly and multi-day trend charts built with a charting library, and location search with autocomplete. Ensure smooth transitions and responsive layout states across desktop and browser targets.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia.Controls.Charts 12.3.1 |

## Notes

- The forecast is simulated. Each city's weather is generated in the app from its climate and the date, so there is no weather service and no API key. Location search autocompletes against a built-in list of cities.
- Local times use each city's standard UTC offset, with no daylight saving.
- Avalonia has no control named `NavigationView`. The two-level navigation is a `DrawerPage` pane holding a navigation tree that drives a `NavigationPage`.
- Avalonia cannot blur what is behind a control inside a view, so the acrylic surfaces are a translucent tint, film grain and a light edge over a soft sky gradient.
- Plans, saved places and settings last for the session; nothing is kept between visits.
