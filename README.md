# avalonia.oneshots

Apps built with [Avalonia](https://avaloniaui.net) from a single prompt, each running in your browser via WebAssembly.

## Every sample here was one-shotted

**The prompt you see in a sample's README is the entire prompt.** One message, sent once, and the AI built the whole app from it.

- **No follow-up prompts.** Nobody replied "now fix the layout" or "make the chart blue".
- **No clarifying questions.** The AI was not allowed to ask any, so no answers were given.
- **No hand edits.** No person has touched the code, the XAML or the assets.
- **No stitching.** A sample is the output of one run. Failed runs are thrown away whole, never patched.

If a sample looks polished, that is what one prompt produced. If it has rough edges, those are left in on purpose.

The only other thing the AI reads is [CLAUDE.md](CLAUDE.md), the ground rules for this repo. It is the same for every sample and says nothing about any individual app: it sets the Avalonia version, the tools to use and how to file the result. Read it and you have seen everything the AI saw.

## Samples

<!--
  Agents: add each new sample between the markers below, newest first.
  Keep existing entries. Entry format:

  ### [App title](samples/sample-name/)

  One line describing the app.

  [![App title](samples/sample-name/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/sample-name/)

  **[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/sample-name/)** · [Prompt and source](samples/sample-name/)
-->

<!-- samples:start -->

### [Ferro Due](samples/ferro-due/)

A two-group espresso machine console with live extraction curves, programmable drink recipes, steam wands and service controls.

[![Ferro Due barista console](samples/ferro-due/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/ferro-due/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/ferro-due/)** · [Prompt and source](samples/ferro-due/)

### [RelayDesk](samples/api-client-webhook-inspector/)

An API client and webhook inspector with editable requests, side-by-side response comparisons, a five-stage latency waterfall and replayable local deliveries.

[![RelayDesk API workspace](samples/api-client-webhook-inspector/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/api-client-webhook-inspector/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/api-client-webhook-inspector/)** · [Prompt and source](samples/api-client-webhook-inspector/)


### [Cor Vellum](samples/cardiology-analysis-studio/)

An electrophysiology studio with twelve synthetic ECG leads, electronic calipers, an animated cardiac atlas, twenty-four-hour Holter monitoring and an illustrated examination report.

[![Cor Vellum electrophysiology studio](samples/cardiology-analysis-studio/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/cardiology-analysis-studio/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cardiology-analysis-studio/)** · [Prompt and source](samples/cardiology-analysis-studio/)


### [Sõnarada](samples/sonarada/)

An Estonian study journal with spaced-repetition flashcards, draggable sentence exercises, fourteen grammatical cases and locally bundled pronunciation audio.

[![Sõnarada Estonian study journal](samples/sonarada/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/sonarada/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/sonarada/)** · [Prompt and source](samples/sonarada/)

### [Astrarium](samples/astrarium/)

An orbital observatory for four fictional spacecraft, with a rotatable Earth, synchronised ground tracks and telemetry, exploded spacecraft assemblies, and a mission journal that replays eclipses and ground contacts.

[![Astrarium orbital observatory](samples/astrarium/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/astrarium/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/astrarium/)** · [Prompt and source](samples/astrarium/)

### [Lumenscope](samples/pathology-viewer/)

A digital pathology atlas in parchment, plum, mauve and rose gold, working on seven procedurally generated tissue sections: inertial pan, zoom and rotation with 2–40× objectives, a navigator, a stain lab with H&E, trichrome, PAS and IHC-inspired stains, a focus knob, annotations measured in micrometres, a bench journal, split and four-pane stain comparison, nuclear morphometry with a heatmap and charts, a full-screen mode with an edge palette, guided tours and a printable report. An illustrative simulation, not for clinical use.

[![Lumenscope](samples/pathology-viewer/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/pathology-viewer/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/pathology-viewer/)** · [Prompt and source](samples/pathology-viewer/)

### [Kōrin Optical Lab](samples/korin-optical-lab/)

A synthetic optometry workstation for 16 fictional patients, with linked retinal viewers, visual-field simulation, OCT scans, a rotary phoropter, slit-lamp imaging and illustrated examination reports.

[![Kōrin Optical Lab](samples/korin-optical-lab/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/korin-optical-lab/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/korin-optical-lab/)** · [Prompt and source](samples/korin-optical-lab/)

### [Linden Hill Theatre Operations](samples/surgical-theatre-ops/)

A surgical theatre operations dashboard set like a Swiss transport timetable in chalk white, cobalt, cornflower and apricot: a 12-theatre scheduling board with speciality colours, phase blocks, a live now-line, drag-to-move, resize and reassignment, theatre, equipment and team clash highlighting and animated undo and redo, an occupancy floor plan with a cutaway of the selected theatre, an equipment availability matrix with device illustrations, staff timelines synced with the board, a procedure drawer with a preparation progression, turnaround analysis with period and speciality comparison, a live feed that jumps to what it reports, an auto-cycling wallboard, five scenarios and historical playback. All patients are fictional.

[![Linden Hill Theatre Operations](samples/surgical-theatre-ops/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/surgical-theatre-ops/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/surgical-theatre-ops/)** · [Prompt and source](samples/surgical-theatre-ops/)

### [Atrium · St Aurelia General Bed & Patient Flow](samples/hospital-bed-twin/)

A hospital bed management digital twin drawn like an architectural scale model in ivory, ink blue, butter yellow and departmental pastels: an isometric cutaway of a seven-storey, 309-bed fictional hospital with an exploded floor view, plan view, rotation and illustrated beds in six animated states, a building-directory floor navigator, a transfer workspace with drag-and-drop reservations and dotted routes through lifts and corridors, a room inspector, a bed turnover track, an arrivals and departures board, a grouped TreeDataGrid bed table, a patient-flow Sankey that lights up the model, six weeks of occupancy history with a shared cursor, a cycling wallboard cross-section and five live scenarios. All patients are fictional.

[![Atrium](samples/hospital-bed-twin/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/hospital-bed-twin/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/hospital-bed-twin/)** · [Prompt and source](samples/hospital-bed-twin/)

### [Etalon CW-6 Sensor Calibration Workstation](samples/calibration-workstation/)

A sensor calibration workstation styled as a Swiss metrology report in mint grey, warm white, burgundy and graphite: an interactive calibration graph with linear, polynomial and piecewise fits, draggable points, crosshairs and a loupe, a synchronised residual plot with tolerance bands, an illustrated instrument bench with rotary knobs and simulated noise, lag, drift and hysteresis, a guided capture worksheet, an editable, multi-sorted measurement table, an uncertainty workspace with convolved distributions, a draggable coverage interval and a budget ledger, an animated hysteresis loop, six instruments compared on one sheet, a calibration history with drift projection, and a typeset certificate exported as PNG, HTML or CSV, all marked synthetic.

[![Etalon CW-6 Sensor Calibration Workstation](samples/calibration-workstation/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/calibration-workstation/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/calibration-workstation/)** · [Prompt and source](samples/calibration-workstation/)

### [Nordvik & Hallé Process Studio](samples/chemical-process-simulator/)

A chemical process simulator drawn as a living blueprint in Prussian blue, ivory and turquoise: a zoomable process flow diagram with cutaway vessels, animated agitators, bubbles and flow pulses, floating T/P/F/V annotations, semantic zoom, layers and a minimap, a drag-and-drop editor with orthogonal pipe routing, snapping and undo, a vessel cross-section with gauges, a thermal field with probes and a compare divider, an analysis workspace you drag instrument tags onto, an animated Sankey material balance that traces streams on the drawing, four demonstration processes and a scrubbable scenario timeline. Illustrative only.

[![Nordvik & Hallé Process Studio](samples/chemical-process-simulator/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/chemical-process-simulator/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/chemical-process-simulator/)** · [Prompt and source](samples/chemical-process-simulator/)

### [Linnea Dental Atelier](samples/dental-workstation/)

A fictional dental practice workstation in porcelain white, sage and copper: an anatomical chart of all 32 teeth with arch, odontogram and single-tooth views, surface-level charting with drawn overlays and a per-tooth timeline, a periodontal workspace with editable markers and a draggable before-and-after divider, synthetic radiographs and photographs with zoom, annotations and side-by-side comparison, a visual treatment plan, a drag-and-drop diary by practitioner and room, a searchable clinical journal and a patient-facing consultation mode, over 160 invented patients kept in local storage.

[![Linnea Dental Atelier](samples/dental-workstation/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/dental-workstation/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/dental-workstation/)** · [Prompt and source](samples/dental-workstation/)

### [Taktwerk TX-500 CNC Machining Simulator](samples/cnc-machining-hmi/)

A machine-tool HMI in graphite, satin aluminium and safety orange: a software-rendered 3D machining workspace with orbit, pan, zoom and five camera views, live material removal with completed, upcoming and rapid tool paths, a syntax-highlighted G-code explorer with single-step, a rotating tool magazine with animated tool changes, synchronised analysis charts with a shared cursor, a scrubbable operation timeline, an inspection mode with deviation maps and toleranced features, four demonstration jobs and fault scenarios for tool wear, vibration and interrupted machining.

[![Taktwerk TX-500 CNC Machining Simulator](samples/cnc-machining-hmi/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/cnc-machining-hmi/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cnc-machining-hmi/)** · [Prompt and source](samples/cnc-machining-hmi/)

### [Quartermaster LCS-7 Logistics Workstation](samples/quartermaster/)

A logistics and equipment-management workstation styled as a field manual in desert sand, olive drab and burnt orange: an illustrated catalogue, dense table and condition matrix over 260 fictional assets, technical dossiers with component diagrams, a drag-to-reschedule maintenance board, an inspection bay with cutaway and exploded views, an isometric stores hall, waffle-chart availability, typeset purchase requests, synchronised history charts and a printed-report preview, all persisted locally.

[![Quartermaster LCS-7 Logistics Workstation](samples/quartermaster/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/quartermaster/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/quartermaster/)** · [Prompt and source](samples/quartermaster/)

### [Tessel Point Refinery Console](samples/refinery-console/)

A SCADA-style refinery console in mineral grey, ivory and charcoal: a zoomable process synoptic with animated flow pulses, level-of-detail labels and a minimap, an isometric site overview, a cutaway tank farm, a multi-pane historian with draggable cursors and drag-in tags, an alarm annunciator and console, an animated Sankey of material and energy flow, and five replayable simulation scenarios.

[![Tessel Point Refinery Console](samples/refinery-console/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/refinery-console/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/refinery-console/)** · [Prompt and source](samples/refinery-console/)

### [Fauve · Personal Banking](samples/fauve-bank/)

A challenger-bank app in lavender, aubergine and chartreuse with Swiss-poster typography: an oversized balance with a draggable history cursor, account cards that refocus the whole workspace, a searchable transaction ledger with typeset receipts, a spending wheel and calendar heatmap, illustrated savings goals, a three-step transfer with an animated finish, card controls, a 45-day recurring-payments calendar and an editorial monthly review, over fourteen months of synthetic data that persists locally.

[![Fauve · Personal Banking](samples/fauve-bank/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/fauve-bank/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/fauve-bank/)** · [Prompt and source](samples/fauve-bank/)

### [Aubera S9 Ultrasound Workstation](samples/ultrasound-workstation/)

A portable ultrasound simulator in aubergine, lavender-grey and coral: procedurally synthesised B-mode, colour Doppler, M-mode and spectral Doppler imagery that follows a draggable probe over five anatomical presets and three transducers, with rotary controls, a TGC bank, calipers and annotations, a cine filmstrip and a lightbox review workspace. Illustrative and non-clinical.

[![Aubera S9 Ultrasound Workstation](samples/ultrasound-workstation/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/ultrasound-workstation/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/ultrasound-workstation/)** · [Prompt and source](samples/ultrasound-workstation/)

### [Volthavn · EV Charging Kiosk](samples/ev-charging-kiosk/)

A public charging kiosk in ultramarine, cream and acid green: an animated welcome with an illustrated two-connector station, a guided journey from connector to simulated payment, a live charging screen with a battery ring around a top-down vehicle, energy particles and a tappable charging curve, plus tariff, station and session-history screens and a demo panel with four vehicles and fault injection.

[![Volthavn · EV Charging Kiosk](samples/ev-charging-kiosk/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/ev-charging-kiosk/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/ev-charging-kiosk/)** · [Prompt and source](samples/ev-charging-kiosk/)

### [Bottega Olivastro · Point of Sale](samples/deli-pos/)

A point-of-sale terminal for a fictional Italian delicatessen in limestone, olive and terracotta: an illustrated catalogue of 82 products, a simulated scale for by-weight items, a paper-receipt basket with discounts and tax, a full-screen checkout with card, cash, voucher and split payments, loyalty rewards, held tickets, refunds, an end-of-day report and a customer-facing display. No real payments.

[![Bottega Olivastro · Point of Sale](samples/deli-pos/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/deli-pos/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/deli-pos/)** · [Prompt and source](samples/deli-pos/)

### [Valmere ACC · Airspace Workstation](samples/atc-simulator/)

An en-route air traffic control simulator over a fictional airspace: a custom-drawn radar with moving traffic, data blocks, trails and draggable labels, animated weather with a timeline, a paper-style flight strip board, vertical profile and sector charts, four scenarios with playback, and an airport surface view. Illustrative only.

[![Valmere ACC · Airspace Workstation](samples/atc-simulator/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/atc-simulator/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/atc-simulator/)** · [Prompt and source](samples/atc-simulator/)

### [Halcyon HX-900 Glass Cockpit](samples/glass-cockpit/)

A business-jet glass cockpit in a champagne-grey enclosure: a custom-drawn primary flight display with synthetic vision, a moving terrain map with flight planning and a vertical profile, engine gauges and animated systems diagrams, rotary encoders driving a simulated autopilot, five flight scenarios, display reversion and night lighting. Illustrative only.

[![Halcyon HX-900 Glass Cockpit](samples/glass-cockpit/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/glass-cockpit/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/glass-cockpit/)** · [Prompt and source](samples/glass-cockpit/)

### [Nightscope LA-16 Logic Analyser](samples/logic-analyser/)

A sixteen-channel logic analyser in midnight blue: a custom-drawn waveform timeline with wheel zoom from seconds to nanoseconds, SPI, I²C and UART decoding derived from the synthetic signals, snapping timing cursors with pulse measurements, buses, bookmarks, a movable trigger, an overview navigator and a sortable transaction table linked to the traces.

[![Nightscope LA-16 Logic Analyser](samples/logic-analyser/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/logic-analyser/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/logic-analyser/)** · [Prompt and source](samples/logic-analyser/)

### [Aurea IP-2 Infusion Pump Simulator](samples/infusion-pump-simulator/)

A two-channel medical infusion pump simulator in an ivory enclosure: animated reservoirs and tubing, a profile editor with a keypad and draggable stage timeline, synchronised rate, volume and pressure history with scrubbing, fault scenarios that raise alarms with perimeter lighting, and an illustrated equipment overview. Non-clinical.

[![Aurea IP-2 Infusion Pump Simulator](samples/infusion-pump-simulator/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/infusion-pump-simulator/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/infusion-pump-simulator/)** · [Prompt and source](samples/infusion-pump-simulator/)

### [Isotherm](samples/pcb-thermal-workstation/)

A PCB thermal analysis workstation in brushed aluminium and slate: three custom-drawn boards under a live synthetic heat simulation, with thermal palettes and a draggable scale, probes, regions and gradients, a component explorer and inspector with a cross-section heat path, an A/B comparison split and a scrubbable timeline.

[![Isotherm](samples/pcb-thermal-workstation/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/pcb-thermal-workstation/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/pcb-thermal-workstation/)** · [Prompt and source](samples/pcb-thermal-workstation/)

### [Bedside Monitor](samples/bedside-monitor/)

An intensive-care style vital signs monitor on a pure black screen: sweeping ECG, pleth, arterial pressure and respiration waveforms beside oversized readings, with patient scenarios, alarms with audio pause and history, freeze-frame review and synchronised trend charts with inspection cursors.

[![Bedside Monitor](samples/bedside-monitor/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/bedside-monitor/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/bedside-monitor/)** · [Prompt and source](samples/bedside-monitor/)

### [Graphite RV](samples/radiology-workstation/)

A radiology reading workstation on a synthetic CT volume: linked axial, sagittal and coronal viewports with crosshairs, window/level, measurements and annotations, a histogram with draggable window bounds, a study browser and cine playback.

[![Graphite RV](samples/radiology-workstation/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/radiology-workstation/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/radiology-workstation/)** · [Prompt and source](samples/radiology-workstation/)

### [Fairweather](samples/forecast-planner/)

A Fluent forecast and daily planner on acrylic cards with pointer reveal highlights: hourly and ten-day trend charts, animated weather icons, city search with autocomplete, and a day plan that rates each task against the weather at its time.

[![Fairweather](samples/forecast-planner/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/forecast-planner/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/forecast-planner/)** · [Prompt and source](samples/forecast-planner/)

### [Deepfield](samples/spatial-gallery/)

An infinite 3D photo and moodboard gallery: drag, scroll or pinch to fly with momentum through endless clusters of photographs, with a frosted-glass overlay for search, colour-mood collections, jumping between clusters and resetting the camera.

[![Deepfield](samples/spatial-gallery/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/spatial-gallery/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/spatial-gallery/)** · [Prompt and source](samples/spatial-gallery/)

### [Trail Crew](samples/trail-crew/)

A running club and trail challenge app with a weekly run schedule and status badges, event RSVP tallies, live group chat, a volunteer and hydration-station duty rota and a club distance challenge, in English, Spanish and French over a simulated real-time cloud.

[![Trail Crew](samples/trail-crew/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/trail-crew/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/trail-crew/)** · [Prompt and source](samples/trail-crew/)

### [Harbor Radar](samples/harbor-radar/)

A retro phosphor radar scope for a harbour: a rotating sweep paints fourteen simulated vessels on a custom polar canvas in green or amber, and tapping a blip shows its speed, course, distance and recent track.

[![Harbor Radar](samples/harbor-radar/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/harbor-radar/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/harbor-radar/)** · [Prompt and source](samples/harbor-radar/)

### [Exoplanet System Explorer](samples/exoplanet-explorer/)

An interactive planetary system where seven worlds orbit a star on elliptical paths over a twinkling starfield; click a world to fly to it and open a drawer of stat cards and a short scientific note.

[![Exoplanet System Explorer](samples/exoplanet-explorer/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/exoplanet-explorer/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/exoplanet-explorer/)** · [Prompt and source](samples/exoplanet-explorer/)

### [Cold Storage Monitor](samples/cold-storage-monitor/)

A cold-storage warehouse monitoring dashboard with live zone temperatures, compressor health, dock doors, batch expiry and rack occupancy, where out-of-range excursions raise P1 to P3 alerts on a simulated telemetry stream.

[![Cold Storage Monitor](samples/cold-storage-monitor/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/cold-storage-monitor/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/cold-storage-monitor/)** · [Prompt and source](samples/cold-storage-monitor/)

### [Windowsill](samples/houseplant-care/)

A houseplant care companion that turns local weather, daylight and your last watering into a plain care tier for today, with swaying reminder tags and seven flippable day cards.

[![Windowsill](samples/houseplant-care/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/houseplant-care/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/houseplant-care/)** · [Prompt and source](samples/houseplant-care/)

### [Meridian Dispatch](samples/flight-dispatch/)

A flight dispatch and gate operations dashboard with a live departure ticker, turnaround charts, per-flight timelines and a slide-over dispatch drawer.

[![Meridian Dispatch](samples/flight-dispatch/screenshot.png)](https://avaloniaui.github.io/avalonia.oneshots/flight-dispatch/)

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/flight-dispatch/)** · [Prompt and source](samples/flight-dispatch/)

*Not a pure one-shot: built from one prompt, then patched once to make the layout responsive. [What changed](samples/flight-dispatch/README.md#patched-after-the-run).*

<!-- samples:end -->

## How a sample is made

1. Someone writes a prompt describing an app.
2. An AI coding agent builds it in one run with Avalonia and the [Avalonia MCP servers](https://docs.avaloniaui.net/tools/ai-tools/), following [CLAUDE.md](CLAUDE.md).
3. The agent saves the prompt word for word, takes a screenshot of the running app and adds the sample to this page.
4. The WebAssembly build is published so you can try it without installing anything.

Samples that need charts, a PDF viewer, a rich text editor, a data grid or Markdown rendering use the [Avalonia Pro](https://avaloniaui.net/pricing) components.

## Run a sample locally

You need the [.NET SDK](https://dotnet.microsoft.com/download) the sample targets. Samples that use Avalonia Pro components also need a licence key in the `AVALONIA_LICENSE_KEY` environment variable.

The browser build needs the `wasm-tools` workload. Without it the app builds but never gets past its splash screen.

```bash
dotnet workload install wasm-tools
```

```bash
dotnet run --project samples/<sample-name>/<AppName>.Browser
```

```bash
dotnet run --project samples/<sample-name>/<AppName>.Desktop
```

## Licence

[MIT](LICENSE)
