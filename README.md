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
