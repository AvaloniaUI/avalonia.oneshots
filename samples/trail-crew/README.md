# Trail Crew

> **One-shotted.** Everything in this folder came from the single prompt below. One message, no follow-ups, no hand edits.

**[Try it in your browser](https://avaloniaui.github.io/avalonia.oneshots/trail-crew/)**

![Trail Crew](screenshot.png)

## The prompt

```text
Build a cross-platform running club and trail challenge app for desktop and mobile backed by a cloud database and real-time messaging, including weekly run schedules, event RSVP tracking, group chat, volunteer or hydration-station duty rotation, and localized strings. Style the app with a high-energy dark athletic theme using electric teal and warm amber accents, responsive lists, and clear status indicators for upcoming runs.
```

## Details

| | |
|---|---|
| Built by | Claude Code (Claude Fable 5.2) |
| Date | 2026-12-04 |
| Avalonia | 12.2.1 |
| Pro components | none |

## Notes

- The prompt names mobile. No mobile head was built; this repo ships the browser build, and its phone-sized layout (down to 360 px) covers mobile.
- There is no server. The cloud database and the real-time channel sit behind one interface, `IClubCloud`, and the app ships a simulated implementation that runs inside the page: writes take a moment to "sync", and other members' messages, RSVPs, duty confirmations and trail distances arrive as pushed events. Nothing is saved or shared between visitors, and a reload starts from the same seed data.
- The interface is in English, Spanish and French. It picks the browser's language at startup and can be switched with the EN / ES / FR control. Club content such as run titles and chat messages is not translated.
