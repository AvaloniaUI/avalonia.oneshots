# Harbor Radar

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/harbor-radar/)**

![Harbor Radar](screenshot.png)

## The prompt

```text
Build a maritime harbor and vessel radar tracker for desktop, Android, and iOS styled like a retro naval sonar display with a custom polar canvas, rotating sweep line, range rings, real-time position updates, backend persistence, animated vessel blips with heading and status behaviors, pull-to-refresh, and switchable monochrome phosphor green or amber theming. Allow users to tap a blip to inspect vessel speed, course, distance, and recent track history.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- The prompt names Android and iOS. No mobile head was built; this repo ships the browser build, and its phone-sized layout (down to 360 px) covers mobile.
- There is no server. The "backend" is a simulated harbour feed inside the app that saves the plot, the track histories and the theme and range settings to the browser's `localStorage`, so a reload picks up where it left off. The desktop head keeps them in memory only.
- The traffic is simulated and runs at ten times real speed so that movement shows on the scope.
- Pull-to-refresh is a touch gesture that starts at the top of the contact list. The `SYNC` button does the same thing for a mouse.
