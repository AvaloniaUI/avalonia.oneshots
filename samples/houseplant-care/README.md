# Windowsill

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/houseplant-care/)**

![Windowsill](screenshot.png)

## The prompt

```text
Build a houseplant care and watering companion app that avoids raw humidity percentages or complex horticultural charts in favor of clear visual cues and daily care guidance. Design a single-page vertical scroll experience for Android, web, and desktop. Fetch location-based weather and seasonal daylight data automatically, while supporting city search. Map indoor light, season, and recent care into care tiers such as "Thirsty Now," "Check Soil," "Mist Only," and "Rest Easy," each backed by rotating editorial headlines, plant-friendly care checklists with necessity tags, and soil or watering notes. Structure the layout with a brand header and location pill at the top, a hero card with an animated rotating headline and collapsible care summary, a horizontal strip of upcoming care reminders styled like hanging plant tags that sway gently, a seasonal alert banner for sudden temperature swings, seven flippable day cards for the week ahead, and a compact footer. Use a warm terracotta and cream palette paired with serif display headings and a casual handwritten accent font for tips, randomizing headlines and tips from curated pools on each visit.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-03 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- The run paused once, before any app code existed, because the prompt names Android and the machine has no Android workload. During that pause this repo's rule on mobile targets was changed: no sample builds a mobile head. The prompt was not changed or added to.
- No mobile head was built. The phone-sized layout of the browser build covers Android.
- State is immutable records held in small `State` and `Feed` types, and the theme is Material 3 colour roles, shapes and elevation as control themes.
- Weather, daylight and city search come from [Open-Meteo](https://open-meteo.com/). Your rough location comes from a public IP lookup, not the browser's location prompt, so it can be a town or two out. If the forecast cannot be reached, the app shows a typical week for your latitude and says so.
- The display and handwritten fonts are DM Serif Display and Patrick Hand, both under the SIL Open Font License. Their licence files are in `Windowsill/Assets/Fonts`. Body text is Inter, from the `Avalonia.Fonts.Inter` package.
