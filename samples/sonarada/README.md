# Sõnarada

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/sonarada/)**

![Sõnarada Estonian study journal](screenshot.png)

## The prompt

```text
Build a beautiful Estonian language learning application using Avalonia, designed for English-speaking adults learning Estonian from beginner to intermediate level.

Create a comprehensive learning environment featuring spaced-repetition flashcards, interactive sentence-building exercises with draggable word tiles, vocabulary collections, grammatical case tables and pronunciation exercises with interactive audio waveforms.

Include a personalised study dashboard with daily streak rings, vocabulary retention charts, learning milestones, weekly activity and mastery indicators. Provide dedicated lessons for Estonian’s grammatical cases, vowel pronunciation and everyday conversational phrases.

Populate the application with authentic Estonian vocabulary, accurate translations and realistic exercises covering everyday life, shopping, restaurants, work and social situations. Pay particular attention to the correct rendering of Estonian characters, including õ, ä, ö, ü, š and ž.

Design a genuinely responsive interface. On desktop, use a spacious multi-column study workspace with persistent sidebar navigation and contextual grammar references. On mobile, adapt to focused, touch-friendly exercises with bottom navigation and vertically arranged content.

Make flashcards, answer validation, sentence construction, progress tracking and lesson navigation fully functional. Include locally bundled pronunciation recordings where possible.

Draw visual inspiration from contemporary Nordic editorial design, combining forest greens, Baltic blues, warm ivory backgrounds, refined typography and subtle illustrations inspired by Estonian nature and architecture.

Avoid cartoon mascots, excessive gamification, generic dashboard styling and unnecessary visual clutter. The experience should feel calm, intellectually rewarding and distinctly Estonian.

Ensure the application runs in the browser using Avalonia WebAssembly, with locally bundled learning content and no external service dependencies.
```

## Details

| | |
|---|---|
| Built by | OpenAI Codex (GPT-6) |
| Date | 2026-12-07 |
| Avalonia | 12.2.1 |
| Pro components | Charts, TreeDataGrid, MediaPlayer (desktop audio) |

## Notes

The browser opens Alex’s example journal. Choose the learner profile to start a personal journal. The browser saves reviews and lesson progress in local storage. The phone layout runs in WebAssembly. There is no separate mobile head.

The 21 bundled pronunciation clips use the Mari synthetic Estonian voice from the University of Tartu. The waveforms are calculated from those audio samples. [TartuNLP speech synthesis](https://github.com/TartuNLP/text-to-speech-api)
