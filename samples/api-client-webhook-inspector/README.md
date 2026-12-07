# RelayDesk

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/api-client-webhook-inspector/)**

![RelayDesk API client with a payment response and latency waterfall](screenshot.png)

## The prompt

```text
Build a sophisticated API Client and Webhook Inspector using Avalonia, designed for developers testing, debugging and monitoring HTTP APIs.

Create a multi-pane workspace with a hierarchical request collection tree, tabbed request editors and a detailed response inspector. Support HTTP methods, query parameters, authentication, environment variables, request headers and multiple body formats.

Include syntax-highlighted JSON editors, collapsible response trees, searchable response headers, status indicators and response size measurements. Provide a visual latency waterfall showing DNS resolution, connection establishment, TLS negotiation, server processing and content transfer.

Create a dedicated webhook inspector featuring a continuously updating stream of simulated incoming requests, expandable payloads, event filtering, delivery histories and request replay functionality.

Include an environment management interface, request history, collection search, side-by-side response comparisons and configurable workspace layouts.

Populate the application with realistic API collections, including payment processing, authentication, weather services and e-commerce endpoints. Simulate realistic response times, successful requests, validation errors and server failures.

Make request configuration, simulated execution, filtering, environment switching, JSON inspection and webhook replay fully functional.

Use a refined, professional dark aesthetic with graphite surfaces, subtle borders, crisp monospace typography and carefully considered syntax highlighting. Introduce restrained amber, emerald and electric-blue accents to communicate HTTP methods, response states and network activity.

Avoid excessive rounded containers, oversized headings and generic dashboard styling. Prioritise information density, precision, keyboard accessibility and efficient developer workflows.

Ensure the application runs in the browser using Avalonia WebAssembly, with a locally simulated HTTP and webhook engine requiring no external services or backend infrastructure.
```

## Details

| | |
|---|---|
| Built by | Codex (GPT-6) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Avalonia Charts 12.3.1, TreeDataGrid 12.3.3 |

## Notes

Requests, environment edits and delivery histories live in memory for the current session. The four API collections and the webhook receiver run locally in WebAssembly.
