# Changelog

What changed in each version of OpenIsland. Installed copies update themselves, so you normally get these without doing anything.

Versions 0.1.0 and 0.2.0 are from [Island](https://github.com/UsoguiH/dynamic-island-windows), the project OpenIsland was built from.

## 0.3.0

First release of OpenIsland: Island slimmed down to what is used every day, with an installer.

**New**
- **Portuguese and English:** the whole app, in the language of Windows or the one you choose.
- **Music:** what is playing in Spotify, a browser or another player, through the Windows media controls and with no account.
- **Approve from the island:** answer Claude's permission requests, questions and plans there. Off by default.
- **OpenCode, Copilot and Antigravity:** their conversations show beside Claude Code's, read-only.
- **Alerts that stay:** when an agent needs you the pill turns orange and does not fold until you answer (right click: not now). There is an optional sound.
- **Settings page:** when the app opens, how it behaves, alerts, language, screen, colors and size.
- Clicking an agent's avatar goes to its conversation, in the Claude app or in the terminal window.

**Changed**
- Plan limits are only checked when you click, so the app never spends your quota by itself.
- The opening animation plays on the first run and after an update only.

**Removed**
- The tab builder, the new-agent form, the extra dashboard tabs and every global keyboard shortcut (Ctrl+Alt is AltGr on ABNT2 keyboards).

## 0.2.0

**Install and update**
- A real installer: `Setup.exe` installs without admin rights, updates itself in the background and uninstalls cleanly. A portable zip is still there if you prefer it.

**New**
- **Describe a tab:** say what you want to keep an eye on ("bitcoin price with a chart", "today's Premier League matches") and Bloub builds a live tab for it, with pictures, charts or score rows.
- **Change it by asking:** on a tab you just described, say what should be different and the same tab comes back changed.
- **New agent form:** the task comes first in a box that wraps, the chosen project shows its full path, and the button says where the agent will run.
- **Tab library:** 17 tabs to pin, unpin and reorder, including Servers (every dev server on localhost) and Battery.
- A new intro, a new app icon, and Bloub says hello when you come back.
- The limits check shows its progress in a small toast.

**Smoother and lighter**
- The island redraws only what changed: about 20× less CPU and GPU when nothing moves, 2.5–4× less while animating.
- Network sampling and file writes moved off the drawing thread; text layouts are cached.
- Folded over a window, only the line itself opens the island.
- The island no longer hides when Start, Search or the notification centre open.

**Removed**
- The list view of the agent team (the grid and each agent's own screen do the same job).

## 0.1.0

First public release: the island and its spring motion, Bloub, the Claude Code agent team (live activity, plan, changed files, side questions), agents launched from the island with Allow / Deny, usage and plan limits, the "done" celebration, the tray icon, auto-retract and the demo mode (`--showcase`).
