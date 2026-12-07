# Fauve · Personal Banking

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/fauve-bank/)**

![Fauve · Personal Banking](screenshot.png)

## The prompt

```text
Build a premium personal banking application using Avalonia, targeting desktop and WebAssembly. Create a distinctive visual identity inspired by Swiss modernist graphic design and contemporary European challenger banks. Use a pale lavender background, deep aubergine typography, vivid chartreuse accents and occasional blocks of saturated violet. Combine oversized, expressive grotesque typography with precise tabular numerals and small uppercase labels. Use asymmetrical compositions, strong alignment, generous negative space and thin editorial dividers. Avoid generic blue banking interfaces, excessive rounded cards, gradients and conventional administrative dashboard layouts.

Create an elegant account overview dominated by an enormous typographic representation of the customer's total available balance, accompanied by a beautifully rendered interactive balance history chart. Allow users to switch between daily, weekly, monthly and annual views, with a draggable inspection cursor revealing historical balances and significant financial events. Include a privacy toggle that elegantly obscures all monetary values.

Present current accounts, savings accounts and credit accounts as a horizontally arranged collection of distinctive virtual banking cards. Give each account its own visual identity, using abstract geometric compositions, carefully considered typography and unique colour combinations. Selecting an account should smoothly transform the surrounding workspace to reveal its balance, recent activity and account-specific financial insights.

Build a sophisticated transaction explorer with merchant illustrations, transaction categories, payment methods, locations and amounts. Group transactions chronologically using oversized date typography and subtle horizontal separators. Include instant search, category filters, amount ranges and selectable account filters. Selecting a transaction should open an animated detail panel containing merchant information, payment details, editable categorisation, personal notes and a beautifully typeset digital receipt.

Create a visually expressive spending analysis experience centred around a large interactive radial visualisation, with spending categories represented by coloured arcs of varying sizes. Selecting a category should expand its segment and reveal a detailed breakdown of merchants, individual purchases and historical spending patterns. Include monthly comparisons, recurring expenditure detection and an interactive calendar heatmap showing daily spending activity.

Design a savings experience that represents individual financial goals as beautifully illustrated, interactive objects rather than conventional progress bars. Include goals for travel, a new home, emergency savings and personal purchases. Allow users to create new goals, allocate simulated funds and explore projected completion dates through an interactive contribution slider. Animate each goal's visual representation as its savings balance increases.

Build a guided money transfer experience with searchable fictional recipients, account selection, oversized numerical input, payment references and a clear confirmation screen. Include transfers between personal accounts, simulated payments to existing recipients and scheduled future payments. Create a distinctive completion animation using expanding geometric shapes and animated typography.

Include a dedicated card management experience featuring large, interactive representations of physical and virtual debit cards. Allow users to freeze and unfreeze cards, adjust simulated spending limits, toggle contactless payments and inspect recent card activity. Reflect changes visually on the card itself through subtle animations and status indicators.

Create a subscriptions and recurring payments screen featuring a horizontal financial calendar that visualises upcoming bills, subscription renewals and salary payments. Allow users to explore future cash flow and see how recurring commitments influence their projected account balance.

Add a monthly financial review presented as an immersive, editorial-style experience, combining oversized statistics, animated charts and personalised spending summaries. Allow users to navigate through previous months and compare spending habits, savings contributions and income.

Populate the application with at least twelve months of coherent synthetic financial activity, including salary payments, everyday purchases, international travel, subscriptions, household expenses and savings contributions. Generate fictional merchant identities with distinctive logos and category illustrations.

Use expressive but purposeful animations throughout, including rolling balance counters, morphing chart geometry, sliding transaction details, smooth account transitions and tactile interaction feedback. Ensure the application adapts elegantly between spacious desktop layouts and compact, touch-friendly interfaces.

Maintain a coherent local financial model so that transfers, account balances, spending analysis, savings goals and transaction histories remain consistent. Persist changes locally between sessions where supported. Bundle all visual assets and generate all financial information locally without external services, real banking connections or payment processing. Ensure every visible control is functional.

The finished application should resemble the flagship digital banking experience of an ambitious, design-led European financial institution, demonstrating Avalonia's ability to deliver visually exceptional consumer financial software with sophisticated data visualisation and fluid interactions.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- Fauve is a fictional bank. Every account, merchant, recipient and transaction is synthetic and generated in code; no money moves and nothing leaves the browser.
- Changes you make (transfers, goals, card settings, categories, notes) are kept in the browser's local storage, so they survive a reload. Clearing site data restores the original ledger.
- Checked with a mouse in Chrome at 390, 768 and 1440 px wide. Touch input was not exercised on a real device.
