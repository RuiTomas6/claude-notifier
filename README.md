# PopAI

**A Dynamic-Island-style notifier for AI coding agents on Windows: Claude Code, OpenAI Codex and Google Antigravity.**

A small ball at the top of the screen that opens into a card when your agent needs you: approve a command with
a real **Allow / Deny**, answer its question, or see what it finished, without switching windows.

<p align="center"><img src="docs/demo.gif" width="640" alt="PopAI: working, permission request, done, Codex and Antigravity"></p>

> Unofficial community project, not affiliated with or endorsed by Anthropic, OpenAI or Google.
> "Claude", "Codex" and "Antigravity" are trademarks of their owners and are used only to say what PopAI works with.

<p>
  <img src="docs/working.png" width="49%" alt="Working: current action, task and progress">
  <img src="docs/permission.png" width="49%" alt="Permission request with Allow / Deny">
  <img src="docs/done.png" width="49%" alt="Done: summary and suggested replies">
  <img src="docs/reply.png" width="49%" alt="Quick reply field">
</p>

## Features

| State | Hook | What the card shows |
|---|---|---|
| Working | `UserPromptSubmit`, `PreToolUse`, `PostToolUse` | what Claude is doing right now ("Editing CheckoutService.java"), the task, step *x* of *n* with a progress bar, elapsed time |
| Permission | `PermissionRequest` | the tool and command, **Allow / Deny / In the app**, a countdown |
| Needs you | `Notification`, `PreToolUse(AskUserQuestion, ExitPlanMode)` | the question and its options |
| Done | `Stop` | Claude's summary, its closing question and suggested replies |
| Error | `StopFailure` | short description, full details on demand |

- **Allow / Deny are real decisions.** They are returned to Claude Code through the official
  `PermissionRequest` hook. "In the app" (or no answer before the timeout) leaves the normal prompt in Claude.
- **Replies from the card.** Suggested-reply buttons, and the ✎ field on *Done* / *Needs you* cards, type the
  text into the conversation's message box in the Claude desktop app. It is **sent only when the window shows
  that same conversation** (window title = conversation title); otherwise it is only copied and you are told
  which conversation to open. Auto-send can be turned off in the menu.
- **Several conversations.** Flip between them with ‹ › on the card, which shows *2/3*.
- **Do not disturb.** The ball hides while a full-screen app, game or presentation is in front.
- **Google Antigravity too.** Turn it on in the settings window: its conversations show with their own colour
  and symbol. Antigravity has no "permission requested" hook, so by default the card only warns when a terminal
  command seems to be waiting for you; with *Approve Antigravity commands here* on, every terminal command waits
  for Allow / Deny on the card (answered through its official `PreToolUse` hook).
- **OpenAI Codex too.** Its hooks match Claude Code's, so it gets the full set: working, done, errors and real
  Allow / Deny through its `PermissionRequest` hook. Codex runs a new hook only after you trust it once
  (`/hooks` in the CLI, *Settings › Hooks* in the app).
- A settings window (right-click → *Settings…*) shows which agents are connected and every option.
- Drag the ball anywhere; right-click it (or the tray icon) for settings; double-click the card to close it.
- Frosted-glass card, "ink in water" state transitions, a breathing status dot, a short original chime
  (default volume 18%, can be muted).
- Portuguese and English (follows Windows, or set `Language`).

## Install

Requirements: Windows 10/11 and at least one of Claude Code, Codex or Antigravity. Nothing else: PopAI is a
single C# file compiled on the fly by the .NET Framework compiler that ships with Windows.

```powershell
git clone https://github.com/RuiTomas6/PopAI.git
cd PopAI
powershell -ExecutionPolicy Bypass -File .\PopAI.ps1 -Install
```

On the first install a settings window opens with the agents found on your PC already ticked.
`-Install` compiles the app, adds its hooks (Claude Code: `~/.claude/settings.json`, Codex: `~/.codex/hooks.json`,
Antigravity: `~/.gemini/config/hooks.json`; a backup of each is kept next to it), adds a
desktop and Start-menu shortcut, starts it with Windows and launches it. **Conversations that were already open
keep their old hooks: start a new one (or restart Claude) to see them in PopAI.**

To remove it: right-click the ball → **Uninstall…** (removes the hooks, shortcuts and autostart).

### Why PowerShell and not an .exe?

Windows *Smart App Control* blocks unsigned executables. The launcher compiles `PopAI.cs` with `csc`
(signed by Microsoft) and loads the result in memory inside a hidden `powershell.exe`, so nothing unsigned is
ever executed from disk. Expect about 120 MB of RAM and ~1–3% CPU while the card is animating, ~0% otherwise.

## How it works

Claude Code posts hook events over **HTTP hooks** to `127.0.0.1:47321` (loopback only, with a random token), so
no process is started per event; Codex and Antigravity hooks forward their events there with `curl`. The app keeps one state per `session_id`, so several conversations never mix.

## Settings

`~/.claude/notifier/config.json` (reloaded automatically when saved):

| Key | Default | |
|---|---|---|
| `Language` | `auto` | `auto`, `pt`, `en` |
| `Theme` | `dark` | `dark`, `light`, `auto` |
| `Glass`, `GlassTint` | `true`, `66` | frosted glass and its opacity (0–100) |
| `Logo` | `island` | `island` (the app's mark) or `spark` |
| `AutoSend` | `true` | send replies when the right conversation is open |
| `QuietFullscreen` | `true` | hide during full-screen apps |
| `ShowIsland` | `true` | show the ball (the tray icon always stays) |
| `SoundVolume` | `18` | 0 mutes |
| `PermissionTimeoutSec` | `45` | then the request goes to the normal prompt |
| `DoneCollapseSec`, `ErrorCollapseSec` | `8`, `20` | auto-close delays |
| `Width`, `TopOffset`, `OffX`, `OffY` | | size and position |
| `HideFromCapture` | `true` | needed by the glass effect; turn off to screen-record the card |

## Limitations

- Windows only.
- Antigravity and Codex: replies are copied to the clipboard (there is no safe way to know which of their
  conversations is open).
- Replies are typed into the Claude **desktop app**; for the CLI in a terminal they are copied to the clipboard.
- Hooks cannot inject a free-text reply into a finished turn, so replies go through the app's message box.
- The card is excluded from screenshots/recordings while the glass effect is on (`HideFromCapture`).

## Português

Uma "ilha" minimalista para agentes de IA no Windows (Claude Code, Codex e Antigravity): uma bola no topo do ecrã
que se abre num cartão quando o agente precisa de ti (autorizar, responder, ver o que terminou). Instala com
`powershell -ExecutionPolicy Bypass -File .\PopAI.ps1 -Install`; remove com **Desinstalar…** no menu.
A interface segue o idioma do Windows (ou `"Language": "pt"`).

## License

MIT, see [LICENSE](LICENSE).
