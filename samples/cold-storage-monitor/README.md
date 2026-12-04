# Cold Storage Monitor

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cold-storage-monitor/)**

![Cold Storage Monitor](screenshot.png)

## The prompt

```text
Build an enterprise cold-storage warehouse monitoring dashboard for desktop featuring real-time zone temperature tracking, compressor health metrics, dock door status, batch expiry alerts, rack occupancy analytics, and an industrial dark theme. Integrate LiveCharts for time-series temperature and power draw charts with custom styling, multi-tab navigation across zones, alerts, and equipment, and clear priority badges for out-of-range excursions. Use MVVM with clean view models, responsive layout panels, and realistic simulated telemetry streams so operators can inspect anomalies and filter zones smoothly.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- The prompt asks for LiveCharts. This repo's rules require the Avalonia Pro chart controls instead, so every chart and sparkline here is `Avalonia.Controls.Charts`.
- The telemetry is simulated in the browser and runs faster than a real cold store, so compressor cycles, a compressor trip and a dock door held open all show up within the four-minute chart window.
- The prompt says desktop. That is the wide layout; the same build reflows down to a 360 px phone.
