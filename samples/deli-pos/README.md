# Bottega Olivastro · Point of Sale

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/deli-pos/)**

![Bottega Olivastro · Point of Sale](screenshot.png)

## The prompt

```text
Build a premium point of sale terminal using Avalonia, targeting desktop and WebAssembly, designed for a contemporary Italian delicatessen and speciality food retailer. Establish a distinctive visual identity using warm limestone backgrounds, dark olive-green typography, terracotta accents and subtle natural paper textures. Combine an expressive editorial serif font for category headings, a contemporary sans-serif for product names and controls, and a monospace font for prices, quantities and receipt information. Draw inspiration from independent European food retailers, beautifully designed restaurant menus and luxury retail packaging. Avoid generic enterprise software styling, excessive rounded corners and conventional dashboard layouts.

Create a full-width header featuring a fictional delicatessen brand, cashier information, terminal status and a live clock. Beneath it, arrange a horizontal category selector with custom illustrations representing bakery, cheese, charcuterie, fresh produce, pantry goods, coffee and beverages. Give each category its own subtle accent colour and animated selection indicator.

Divide the main workspace into a spacious product catalogue on the left and a fixed transaction panel on the right. Present products in a visually rich, editorial grid featuring realistic product imagery or beautifully detailed custom illustrations, elegant typography, product origins, prices and subtle availability indicators. Include a mixture of fixed-price products and items sold by weight. Allow users to switch between a photographic catalogue and a compact, high-density product selection mode.

Implement instant product search, category filtering, frequently purchased items and simulated barcode scanning. Selecting a product should produce a subtle scale animation and an animated visual transition towards the transaction panel. For products sold by weight, display an interactive weighing interface with a large numerical readout, tare controls, adjustable simulated weight and dynamically calculated pricing.

Design the transaction panel to resemble an elegantly typeset paper receipt, with itemised purchases, quantities, individual prices, discounts, tax breakdowns and a prominent running total. Allow users to adjust quantities, remove products, add transaction notes and apply discounts. Animate receipt entries as products are added, with smooth transitions when totals change.

Create an immersive checkout experience that expands the transaction panel into a full-screen payment interface. Include simulated contactless card payments, cash payments, gift vouchers and split payments. Build an oversized numerical keypad for cash transactions, with suggested denominations and automatically calculated change. Include animated payment processing states and a distinctive transaction completion animation featuring a digital receipt emerging from an illustrated receipt printer.

Add a customer loyalty interface with searchable fictional customer profiles, purchase histories, loyalty balances and available rewards. Allow rewards to be applied directly to the current transaction, with immediate visual feedback.

Build a suspended transactions system that allows cashiers to place purchases on hold, begin another transaction and return to previous baskets. Present suspended transactions as small paper tickets that can be selected and restored.

Include a dedicated transaction history screen featuring searchable receipts, payment methods, cashier information and transaction totals. Allow users to inspect, reprint and simulate refunds against individual receipts. Provide a beautifully designed end-of-day summary with an hourly sales histogram, category breakdown, bestselling products and cash register reconciliation.

Create an alternative customer-facing display mode featuring oversized product names, purchase totals, promotional imagery and payment instructions. Synchronise this display with the active transaction.

Populate the application with at least 60 fictional speciality food products, complete with distinctive names, descriptions, prices, origins and visual assets. Include realistic product variants, seasonal specials and promotional bundles.

Use purposeful, polished animations throughout, including sliding category transitions, tactile button feedback, animated receipt entries, rolling price counters and expressive payment confirmation states. Optimise the interface for touchscreen operation while maintaining excellent mouse and keyboard support.

Generate all product information, customer records, transaction histories and payment interactions locally. Bundle all visual assets with the application and avoid external service dependencies. Implement a coherent transaction model so that pricing, discounts, inventory adjustments, receipts and sales reports remain consistent. Ensure every visible control is functional, with no real payment processing or financial service integration.

The finished application should resemble a bespoke retail terminal designed for a luxury European food brand, demonstrating Avalonia's ability to deliver beautiful, highly interactive commercial touchscreen experiences without sacrificing operational efficiency.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-06 |
| Avalonia | 12.2.1 |
| Pro components | Charts (`Avalonia.Controls.Charts` 12.3.1) |

## Notes

- A simulation. No payment is processed and no card, voucher or customer data is real; the shop, its products, staff, customers and the day's earlier sales are fictional and generated in code. Nothing is loaded from or sent to a network.
- Everything is held in memory, so reloading the page starts the day again.
- Product pictures are vector illustrations drawn in code, not photographs. The photographic mode is the large illustrated card layout.
- The prompt names desktop and WebAssembly. This folder ships the browser build plus a desktop head; no mobile head was built. Below 900 px wide the receipt panel becomes a sheet opened from a bar at the bottom of the till.
- Checked with mouse and keyboard. Touch input was not tested on a touch device.
