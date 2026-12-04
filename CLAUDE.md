# avalonia.oneshots

A public collection of Avalonia apps, each built by an AI agent from **one prompt**. The repo exists to show what a single prompt can produce, so the one-shot claim has to stay literally true. These rules are the only standing context an agent gets besides the prompt.

## 1. Two kinds of request

- **Sample run.** The user describes an app. That message is *the prompt*. Follow sections 2 to 9 and deliver a finished sample in the same turn.
- **Repo maintenance.** Anything about the repo itself (these rules, CI, the root README). The one-shot protocol does not apply.

## 2. One-shot protocol

1. Save the user's message **verbatim** before doing anything else: same wording, typos and formatting. It goes into the sample README unedited.
2. **Do not ask the user questions.** An answer would be a second prompt. Make the design decisions yourself.
3. Finish everything in one run: scaffold, build, verify, screenshot, sample README, root README.
4. You may stop only for an environment blocker (a required MCP server not connected, a missing licence key, a missing SDK or `wasm-tools` workload). Check for these before scaffolding. Report a blocker and write no app code. Fixing the environment is not a prompt; describing the app further is.
5. A run that fails is deleted and re-run from an empty folder with the same prompt. Never patch a sample by hand, and never merge pieces of two runs.
6. If the user later asks for a change to a finished sample's app, say that it breaks the one-shot claim and offer a new sample from a revised prompt instead. Only non-app upkeep (deployment config, a broken link) may touch a finished sample, and it is listed under a `Maintenance` heading in that sample's README.
7. Never describe a sample as one-shot if any of the above was broken. Say what happened instead.

## 3. Layout

```
CLAUDE.md  README.md
Directory.Build.props       licence key for every sample (section 7)
nuget.config                nuget.org only; do not add sources
.mcp.json                   the MCP servers in section 5
.github/workflows/deploy.yml   publishes every sample to GitHub Pages
samples/
  <sample-name>/            kebab-case, e.g. stock-dashboard
    README.md               prompt, screenshot, live link
    screenshot.png
    <AppName>.slnx
    Directory.Packages.props   this sample's pinned versions
    <AppName>/              shared UI and view models
    <AppName>.Browser/      WASM head (primary target)
    <AppName>.Desktop/      desktop head (DevTools MCP, Parcel)
```

Each sample is self-contained in its own directory. Samples never reference each other and never share code.

## 4. Creating a sample

```bash
dotnet new avalonia.xplat -n <AppName> -o samples/<sample-name> -rvl
```

- `-rvl` drops the template's reflection-based `ViewLocator`, which is not trimming-safe and raises `IL2026` on a WASM publish. Create views directly, or write a locator that maps types explicitly.

- Use **Avalonia 12.2.1**, or the latest stable release if nuget.org has a newer one (pass `-av <version>`). Never a prerelease. All `Avalonia.*` core packages in a sample share one version.
- Keep the template defaults: Central Package Management, CommunityToolkit.Mvvm, compiled bindings. **Do not pass `-cpm false`** and do not add a `Directory.Build.props` inside a sample. Either one hides the root `Directory.Build.props` and the licence key with it.
- Delete the `.Android` and `.iOS` projects, their `.slnx` entries and their `PackageVersion` lines, **even when the prompt names Android, iOS or mobile**. This repo ships the browser build, with the desktop head for tooling. No sample builds a mobile head, and a missing mobile workload is never a blocker. When a prompt names a mobile target, cover it with the phone-sized layout of the browser build (section 8) and say in the sample README's `Notes` that no mobile head was built.
- Delete the template's own `.gitignore`; the root one covers the repo.

## 5. Required MCP servers

Configured in `.mcp.json`. Use them; do not work from memory where a server can answer.

| Server | Use it for | When |
|---|---|---|
| **Build MCP** (`avalonia-docs`) | Call `get_avalonia_expert_rules` before writing any code. Use `search_avalonia_docs` and `lookup_avalonia_api` for any control, property or API you have not just confirmed. | Every sample |
| **DevTools MCP** (`avalonia-devtools`) | Run the Desktop head in Debug, `attach-to-app`, then inspect the tree, check styles, drive the UI with `input`/`action`, and look at `screenshot` output. Fix what you find. The template already wires `AttachDeveloperTools()` and `AvaloniaUI.DiagnosticsSupport` for Debug. | Every sample |
| **Charts MCP** (`avalonia_charts`) | Read `charts://catalog` and `charts://data-formats`, pick the chart type, render it with the matching `avalonia_*` tool, and build on the C#/XAML it returns. | Any chart, gauge, sparkline or KPI visual |
| **Parcel MCP** (`parcel`) | `create-project` beside the Desktop `.csproj`, then `pack`. Signing only through its `setup-*` tools. | Only when the prompt asks to package for Windows, macOS or Linux |

Server names can differ per machine (`avalonia_devtools` vs `avalonia-devtools`); match on the tools. If a server that a sample needs is not connected, that is an environment blocker (section 2.4). Never hand-roll installers or packaging scripts in place of Parcel.

Docs: [Build MCP](https://docs.avaloniaui.net/tools/ai-tools/build-mcp) · [Charts MCP](https://docs.avaloniaui.net/tools/ai-tools/charts-mcp) · [DevTools MCP](https://docs.avaloniaui.net/tools/developer-tools/mcp) · [Parcel MCP](https://docs.avaloniaui.net/tools/parcel/mcp)

## 6. Avalonia Pro components

When the app needs any of these, use the Pro component. Do not substitute an open-source library (LiveCharts, ScottPlot, OxyPlot, Markdown.Avalonia, AvaloniaEdit, `DataGrid` and the like) or a hand-drawn equivalent.

| Need | Package | Theme to include in `App.axaml` |
|---|---|---|
| Charts | `Avalonia.Controls.Charts` | `avares://Avalonia.Controls.Charts/Themes/Default.axaml` |
| PDF viewing | `Avalonia.Controls.PdfViewer` | `avares://Avalonia.Controls.PdfViewer/Themes/Fluent.axaml` |
| Rich text editing | `Avalonia.Controls.RichTextEditor` + `Avalonia.Controls.Documents` | `avares://Avalonia.Controls.RichTextEditor/Themes/Default.axaml` |
| Data grids, tree tables | `Avalonia.Controls.TreeDataGrid` | `avares://Avalonia.Controls.TreeDataGrid/Themes/Fluent.axaml` |
| Rendering Markdown | `Avalonia.Controls.Markdown` | `avares://Avalonia.Controls.Markdown/Themes/Default.axaml` |

- All ship on nuget.org. Use the latest stable 12.x of each and add it to the sample's `Directory.Packages.props`. Pro packages version separately from Avalonia itself.
- Confirm current setup with the Build MCP before use; this table is a pointer, not the reference. See [Installing Avalonia Pro](https://docs.avaloniaui.net/tools/installing-avalonia-pro).
- PDF Viewer on WASM needs extra setup (`AvaloniaUI.Licensing` in each head, `bblanchon.PDFium.WebAssembly`, `pdfium.wasm` copied to `wwwroot`) and cannot edit form fields or open files from disk. Read its [platform notes](https://docs.avaloniaui.net/controls/data-display/pdfviewer/platforms-and-performance) first.

## 7. Licence keys

- The root `Directory.Build.props` passes the `AVALONIA_LICENSE_KEY` environment variable to every sample as `<AvaloniaUILicenseKey>`. Samples need no licence configuration of their own.
- `AVALONIA_LICENSE_KEY` also licenses the Charts MCP. DevTools and Parcel use `AVALONIA_TOOLS_LICENSE_KEY` or a signed-in session.
- **Never write a key into any file**, including `.mcp.json`, a `.csproj`, a README or a log. Never print one. To check a key is set, test that the variable is non-empty.
- If a sample uses a Pro component and `AVALONIA_LICENSE_KEY` is empty, that is an environment blocker.

## 8. WASM is the primary target

The Browser head is what gets published and what people try. The Desktop head exists for DevTools and Parcel. Design for the browser from the start:

- **Single view.** All UI lives in `MainView`. No extra windows; dialogs and pickers are in-view overlays. `MainWindow` only hosts `MainView`.
- **Static hosting.** The app must work as plain files with no server of its own. Ship sample data as embedded resources or generate it in code. Call only public, CORS-enabled HTTP endpoints, and never put a secret or API key in the client.
- **No local file system, processes, sockets or threads.** Open and save files through `TopLevel.StorageProvider`. Use `async`/`await`; never block with `.Result` or `.Wait()`.
- **Relative URLs** in `wwwroot/index.html`, because the app is served from a sub-path.
- **Trimming-safe code.** Compiled bindings with `x:DataType`, no reflection-based lookups.
- **Keep data that a control reads by property name.** Charts take paths such as `ValuePath="Value"` and read them by reflection; any control given a property name as a string carries the same risk. If nothing else in the app calls that getter, the trimmer removes it and the control comes up empty in the published build, with no warning and no error. Put `[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(T))]` on the constructor of every such type `T`. `[DynamicallyAccessedMembers]` on the class does not keep anything.
- **Embed every font and set a fallback.** A browser has no system fonts, so a glyph missing from an embedded font (an arrow, a symbol) renders as an empty box in WASM while looking fine on desktop. Ship fonts as `AvaloniaResource` and set `FontManagerOptions.FontFallbacks` to an embedded font with wide coverage, such as Inter (`fonts:Inter#Inter`), in both heads.
- Set a real page `<title>` in `index.html`.

**Every sample must be responsive.** The live link gets opened on phones, tablets, laptops and wide monitors, in browser windows of any size.

- The layout works from 360 px wide upward: no sideways scrolling of the page, nothing clipped, nothing overlapping. A prompt that says "desktop" describes the wide layout; it does not excuse the narrow one.
- Do not put a `MinWidth` on the page, and do not use fixed widths that force it wider than the viewport. Columns collapse to one, a sidebar stacks under the main content or becomes an in-view overlay, and navigation shrinks to fit. A table or chart that needs more room may scroll inside its own container.
- Drawers, dialogs and other overlays must fit a narrow view too.
- Use container queries for breakpoints: mark the root of `MainView` with `Container.Name` and `Container.Sizing="Width"`, then switch layout in `ContainerQuery` styles. Use reflowing panels such as `WrapPanel` for card grids. Do not rely on `OnFormFactor`; it resolves once at startup from the device type, and a desktop browser window can be any width.
- Read [Responsive layouts](https://docs.avaloniaui.net/docs/layout/responsive-layouts) first and confirm the container query syntax with the Build MCP.

Verify before finishing, in this order:

```bash
dotnet build samples/<sample-name>/<AppName>.slnx
dotnet run --project samples/<sample-name>/<AppName>.Desktop     # attach DevTools MCP
dotnet run --project samples/<sample-name>/<AppName>.Browser     # open in a browser
dotnet publish samples/<sample-name>/<AppName>.Browser -c Release
```

The build and the publish must finish with no errors and no warnings, trim warnings (`IL2xxx`) included, and the app must load and work in a real browser. Published output is `<AppName>.Browser/bin/Release/net*-browser/publish/wwwroot`.

**Check the published output, not only `dotnet run`.** The Debug build is not trimmed, so it cannot show a trimming fault. After the publish, serve that `wwwroot` folder as static files from a sub-path, open it in a browser and check that every chart and grid has its data and that no text shows empty boxes.

**Check it at several widths.** In the browser, look at the app at about 390, 768 and 1440 px wide and use its main features at each. The README screenshot is the wide view.

**The `wasm-tools` workload is required.** Without it the publish still exits 0, but it prints `Publishing without optimizations` and a `NativeFileReference` warning, and the app hangs on its splash screen because SkiaSharp was never linked in. A green build proves nothing here; only the browser check does. A missing workload is an environment blocker (section 2.4): do not install workloads yourself; ask the user to run `dotnet workload install wasm-tools`.

## 9. READMEs

**Screenshot.** `samples/<sample-name>/screenshot.png`, a real capture of the running app showing its main screen with data in it, taken from the browser build where possible. Never a mock-up or generated image.

**Live link.** `https://avaloniaui.github.io/avalonia.oneshots/<sample-name>/`. On every push to `main`, `.github/workflows/deploy.yml` publishes each folder under `samples/` that has a `*.Browser` project, and the folder name becomes the URL. A sample needs no deployment files of its own; do not add workflows or edit that one during a sample run. The link goes live once the sample is pushed. Do not commit or push unless the user asks.

**Sample README**, `samples/<sample-name>/README.md`:

````markdown
# <App title>

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/<sample-name>/)**

![<App title>](screenshot.png)

## The prompt

```text
<the prompt, verbatim>
```

## Details

| | |
|---|---|
| Built by | <agent and model> |
| Date | <YYYY-MM-DD> |
| Avalonia | <version> |
| Pro components | <list, or "none"> |
````

Add nothing that reads like a second prompt (no "decisions I made" essays). A short `Notes` section is fine for a known limitation.

**Root README.** After every sample run, add the sample between the `<!-- samples:start -->` and `<!-- samples:end -->` markers in `README.md`, newest first, using the entry format shown in the comment there: title, one-line description, screenshot, link to the sample folder, live link. Keep every existing entry. Do not weaken or reword the one-shot statement at the top of that file.
