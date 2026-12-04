# Deepfield

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/spatial-gallery/)**

![Deepfield](screenshot.png)

## The prompt

```text
Build an infinite 3D spatial photo and moodboard gallery for desktop and WebAssembly where users pan and fly through a deep space of images using chunked loading or caching, perspective projection, and smooth momentum physics at 60 frames per second. Use a dark backdrop with a clean glassmorphic overlay for search or collection filters, cluster selection, and resetting the camera view.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- The photos stream from [Lorem Picsum](https://picsum.photos), which serves Unsplash photographs. Offline, or before a photo arrives, each tile shows a gradient built from that photo's own colours.
- The catalogue of 991 photos, their colour palettes and the nine colour-mood collections is embedded in the app. Search matches photographer, collection, colour, tone and orientation.
- Avalonia has no backdrop blur for content drawn inside the app, so each glass panel repaints the part of the gallery behind it and blurs that copy.
