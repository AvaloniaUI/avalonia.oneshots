# Meridian Dispatch

> **One prompt, then one patch.** The app was built in a single run from the prompt below. It was patched once afterwards to make the layout responsive, so it is not a pure one-shot. [What the patch changed](#patched-after-the-run) is listed below.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/flight-dispatch/)**

![Meridian Dispatch](screenshot.png)

## The prompt

```text
Build an aviation flight dispatch and gate operations desktop dashboard using a warm parchment background, crisp white cards with rounded corners, and a subtle surface grain texture without a dark theme. Use three font families: a classic serif for large departure counts and hero headlines, a monospace font for tail numbers, UTC timestamps, and gate codes, and a clean sans-serif for labels and navigation. Use a strict semantic color palette with one color for on-time departures, one for delays or cancellations, and one warm accent for priority actions, keeping all other chrome in neutral grays. Include a top header bar with an italic serif title and a live UTC clock in monospace, a horizontal flight status ticker strip, a hero section with an animated counter for active flights and a pulsing live-feed indicator, and a two-column layout with a flexible left panel and a fixed right sidebar. In the left panel, build a turnaround-time area chart with timeframe toggles and interactive tooltips, paired with a clickable flight list that swaps the main chart to that specific flight's milestone timeline and includes a back button to return to the overview. Below that, place two side-by-side cards: a fleet utilization list with animated progress bars and a delay-cause donut chart with hover-expanded slices alongside a bar breakdown. In the right sidebar, add a search box with a warm accent focus ring, an expandable watchlist of monitored flights showing mini sparklines and revealing route, altitude, and action controls when clicked, and a categorized ops bulletin feed. Add a slide-over flight action drawer with spring easing when a dispatch action is triggered, containing a hold/release toggle, delay-minute stepper with quick-select buttons, reason selector, live impact summary, and an auto-closing confirmation state. Animate card entrances on load with staggered spring overshoot and add subtle hover elevation, row slides, and button scale feedback.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-03 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |
| Patched | 2026-12-03, responsive layout |

## Patched after the run

The one-shot run produced a desktop layout that scrolled sideways below about 1240 px wide. After the run, this repo gained a rule that every sample must work from 360 px wide, and the repo owner asked the same agent to patch this sample to meet it, as a one-time exception to the no-patching rule. The request said only to patch it; the agent chose the changes.

The patch touched layout only. The features, the data and the visual style are as the run left them, and the wide layout looks the same as before.

- The page reflows with container queries. Below 1200 px the two columns fold into one, through a small `SplitPanel` added for that.
- The search field moved from the sidebar to the page so it comes first when the columns fold.
- The header, hero figures, insight cards, watchlist and bulletins restack as they narrow.
- The flight list drops columns as it narrows, and the milestone timeline scrolls sideways inside its own card.
- The dispatch drawer fills the view on a phone.
- With the columns folded, picking a flight scrolls to its timeline.
- The desktop window's minimum size went from 960 to 360 px wide.
- The screenshot was retaken from the patched build.

## Notes

- Every flight, tail number and bulletin is fictional and generated in code. Nothing is fetched from a network.
- The run paused once, before any app code existed, while the machine was set up (the `wasm-tools` workload and the Charts MCP tool). The prompt was not changed or added to.
- The same agent session had written this repo's `CLAUDE.md` earlier that day, so it knew those rules from more than the file.
