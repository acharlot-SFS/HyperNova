# Nova

Voice typing for Windows: hold one button, talk, and your words are typed where the cursor is.
When you want to, switch to command mode by voice and run the computer instead. Speech is
recognised **on your own computer**: no account, no servers, no word limits.

Nova is an original implementation inspired by dictation apps such as Infina. It shares no code,
artwork or text with them.

## Quick start

Requires Windows 10/11 (64-bit), the .NET 10 SDK, a microphone, about 2.5 GB of disk and 8 GB of
memory.

Quit Nova first if it is running (right-click its icon in the notification area). Then, from this
folder, build a self-contained copy:

```powershell
dotnet publish src\Nova.App -c Release -r win-x64 --self-contained true -o dist\Nova
```

Then start it:

```powershell
.\dist\Nova\Nova.exe
```

Right-click Nova in the taskbar to pin it, and use **Settings → Start with Windows** if you want
it always running.

`scripts\publish.ps1`, `install.ps1` and `uninstall.ps1` automate this (tests, copy to
`%LOCALAPPDATA%\Programs\NovaVoice`, Start menu entry). PowerShell's default `Restricted` policy
refuses to run scripts; whether to allow them is your choice, and nothing above needs it.

On first run, setup downloads the speech models (about 490 MB, once, verified by SHA-256), checks
your microphone and gives you a box to practise in. Models go to
`%LOCALAPPDATA%\NovaVoice\models`; settings and encrypted history to `%APPDATA%\NovaVoice`.

## Using it

| To | Do this |
| --- | --- |
| Type with your voice | Hold **Right Alt**, talk, let go |
| Switch to commands | Hold it and say “**Nova**” |
| Type something without leaving command mode | Say “**type** see you at three” |
| Switch back to typing | Say “**scribe**” on its own |

The mode stays until you switch it, and Nova starts in typing mode. The notification-area icon
and the switch at the bottom of the window show the mode and can change it too. “Type …” in
command mode types the words at your pause and does not press Enter (say “send it” for that).
Anything said after that pause is a command again. A bare “type” makes your next sentence the
words.

In **typing mode** nothing you say is obeyed. The one exception: if the first thing you say in a
press is “Nova” (or begins with it), it switches. In **command mode** each command runs when you pause,
so you can keep holding and say the next one. The microphone is only open while the button is held.

The button and both switching words are yours to choose under **Settings**. A button can be a single key,
a combination of up to four, or a middle or side mouse button. In a combination, other apps may
see the keys pressed before the last one, so press modifiers (Ctrl, Shift, Alt, Win) first.

**Phrases** lets you choose your own words for command mode: open an app or website, press
keys, type some text, or run a built-in command. They come before the built-in ones. **Words**
holds spellings and text shortcuts used while typing.

A small marker above the taskbar appears while the button is held, with lines that follow your
voice: blue when your words will be typed, coral when they will be obeyed (both can be changed
under **Settings → Look**). A spinning ring appears if Nova needs more than a quarter of a second.

Buttons, links and browser tabs can be **described** rather than named exactly (“click the gear
icon”). A clear word match is pressed at once; otherwise the on-device model chooses from what is
on screen and checks its choice, or presses nothing. With **Press things by name** on, the name
alone is enough. Before pressing anything like Send, Delete, Pay or Sign out, Nova asks.

## Saying it your own way

In command mode you don't need the exact command: “it's way too loud in here” turns the volume
down. A small language model (Qwen2.5 1.5B, q4) runs inside Nova on the CPU. There is no server
and no network call. Setting it up is under **Settings → Models** (1,066 MB, once, pinned by
SHA-256, from Qwen's repository on Hugging Face).

- Exact commands and your own phrases never touch the model, so they stay instant.
- Dictation never reaches it.
- The model can only reply with Nova's own commands (a grammar enforces it), and replies the words
  do not support are thrown away.
- Anything it guesses that would send, delete, close or quit asks for “yes” first.
- **Nothing it works out is remembered.** To make a phrase always do something, add it yourself
  under Phrases.

**Less memory.** Under **Settings → Models**, “English, light” (Parakeet TDT 110M, a 103 MB
download) loads in about 180 MB instead of 690 MB. It makes more mistakes, especially in noise, and
punctuates less, so spoken self-corrections (“four, no, five”) are not always applied.

“English, middle” (Canary 180M Flash, a 147 MB download) loads in about 260 MB and keeps
punctuation, with accuracy between the two and slower results on long dictation. It can invent words
from noise, so Nova passes it only what sounds like speech.

Long dictation makes the speech model hold more memory. After 30 quiet seconds Nova reloads the
model to give it back.

**Larger models.** Settings also offers Qwen2.5 3B (2.0 GB) and 7B (4.4 GB); pick which one to use
under **Model to use**. The 3B is under the Qwen *research* licence, **not for commercial use**; the
1.5B and 7B are Apache 2.0. Neither larger model has been run or measured yet, and all figures
below are for the 1.5B. To compare them, set `NOVA_REASONER` to `reasoner-3b` or `reasoner-7b`
before running `nova-cli eval`, `report` or `choose`.

**How often it is right.** Measured on typed requests written during development, on a Ryzen AI 9
465 laptop:

| Set | Right | Notes |
| --- | --- | --- |
| First run, held back while writing the instructions | 28 of 36 (78%) | Model alone, before any fixes. The fairest figure for the model |
| Same set now, whole route | 33 of 36 | Rules and command fixes were prompted by its failures |
| Second set now, whole route | 32 of 33 | Likewise; written by the same author as the rules |

Expect less with a real voice, where recognition mistakes add to the model's. It took about 0.3 s
per request (slowest 1.4 s), about 4 s to load, and about 1.2 GB of memory. It is weakest on
direction words (“I can barely hear anything” turned the volume *down*).

`tools\Nova.Cli\eval\results.md` lists phrases from an earlier version. Regenerate with
`nova-cli report <out.md> <file.tsv>...`, or try your own wording with
`nova-cli think "make it quieter"`.

## What's different from Infina

Nova is deliberately narrower: it is mainly for dictation, with commands as a mode you switch
into. It has no hands-free listening, wake word, accounts, billing, teams, cloud sync, automatic
updates or usage analytics. Dictation cleanup (fillers, changes of mind, punctuation, numbers,
lists) is rule-based, so expect it to miss some phrasings a trained model would catch.

## Smart App Control: read this before running

If Windows 11's **Smart App Control** is on, it can refuse to load programs it does not
recognise, including ones you built yourself (“An Application Control policy has blocked this
file”).

**It is on, in enforce mode, on the development PC.** Verdicts are unpredictable: some builds ran
and some were blocked, and at least one build that was blocked ran a few hours later. A blocked app
closes immediately without a window.

Your options:

1. **Code-sign the build** with a certificate from a trusted authority (for example Azure
   Artifact Signing). This is the dependable fix, and it is needed anyway to give Nova to anyone
   else. Sign `Nova.exe` and the `Nova*.dll` files in `dist\Nova`; sign any other file Windows
   still reports.
2. **Turn Smart App Control off** (Windows Security → App & browser control). It works, but it
   lowers the protection of the whole PC and may not be reversible without resetting Windows, so
   check that first.

Nova's scripts never change this setting, and the project does not try to get around it. The
language model's `llama.cpp` files are unsigned too; they loaded on the development PC, which is
no guarantee for the next build.

To see what was blocked: Event Viewer → Applications and Services Logs → Microsoft → Windows →
CodeIntegrity → Operational, event 3077.

## Known limits

- Windows blocks input into apps running as administrator.
- Right Alt is AltGr on many international layouts; pick another button in Settings.
- The default model is English. The multilingual model covers 25 European languages, but voice
  commands and cleanup rules are English only.
- Pressing by name depends on apps exposing their controls to Windows accessibility; some draw
  their own and cannot be read.
- Not tested on ARM PCs.
- Everyday language is English only.

## Development

```
src/Nova.Core     cleanup, command parsing, typing/command modes, storage (no Windows code)
src/Nova.Engine   microphone, speech models, the button, typing, UI Automation, orchestration
src/Nova.App      WPF app: windows, status marker, tray, setup
tools/Nova.Cli    diagnostics and end-to-end checks
tests/            unit tests for Nova.Core
website/          static landing page (describes the earlier hands-free version)
```

```powershell
dotnet test tests\Nova.Core.Tests
```

Checks that need real audio or a real desktop:

```powershell
dotnet build tools\Nova.Cli
.\scripts\make-test-audio.ps1  # makes recordings with Windows' voices (needs scripts allowed)
$cli = ".\tools\Nova.Cli\bin\Debug\net10.0-windows\win-x64\nova-cli.exe"
& $cli models install all      # same download the app does
& $cli models install reasoner # the everyday-language model
& $cli doctor                  # read-only: mic, apps, volume, UI Automation, hooks
& $cli live test-audio         # the whole engine on recordings; types nothing
& $cli e2e                     # really types and clicks, inside its own test window only
```

`e2e` needs an unlocked desktop. Leave the keyboard and mouse alone while it runs.

`Nova.exe --screenshots <folder>` renders every page to PNG with sample data.

To preview the website, serve the `website` folder, for example
`python -m http.server --directory website`.

## Credits

[sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) ·
NVIDIA Parakeet TDT 0.6B and 110M and Canary 180M Flash (CC BY 4.0) · Silero VAD (MIT) ·
[Qwen2.5 1.5B Instruct](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF) (Apache 2.0) ·
[llama.cpp](https://github.com/ggml-org/llama.cpp) and
[LLamaSharp](https://github.com/SciSharp/LLamaSharp) (MIT) ·
[NAudio](https://github.com/naudio/NAudio) (MIT)
