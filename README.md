# HyperNova

*Talk to your computer, not the cloud.*

**Website:** [hypernova-app.pages.dev](https://hypernova-app.pages.dev) (a tour of the app, with a scripted demo).

**Nova** is voice typing for Windows. Hold one button, talk, and your words are typed where the
cursor is. When you want to, switch to Nova Mode by voice and run the computer instead.
Speech is recognised **on your own computer**: no account, no servers, no word limits.

(HyperNova is the name of this repository. The app itself and its spoken word are "Nova".)

## Install

Requires Windows 10/11 (64-bit), a microphone, about 2.5 GB of disk and 8 GB of memory. .NET is
included.

1. Download **`Nova-Setup-<version>.exe`** from the
   [latest release](https://github.com/acharlot-SFS/HyperNova/releases/latest).
2. Run it and press **Install**. Nova is installed for your account only, to
   `%LOCALAPPDATA%\Programs\HyperNova`, with a Start menu entry. No administrator is needed.

**To update,** download the newer setup and run it: it offers **Update**, closes Nova, replaces it
and opens it again. Your settings, history and models are kept.

**To uninstall,** open Windows **Settings → Apps**, find **Nova** and press **Uninstall**. Settings,
history and models are kept unless you switch on the option to delete them.

The build is not code-signed, so Windows may warn that the publisher is unknown; see
[Smart App Control](#smart-app-control-read-this-before-running). The optional language models also
need Microsoft's [Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe),
which many PCs already have.

### Building it yourself

With the .NET 10 SDK, quit Nova first, then from this folder:

```powershell
dotnet publish src\Nova.App -c Release -r win-x64 --self-contained true -o dist\Nova
```

```powershell
.\dist\Nova\Nova.exe
```

If you do not have the code yet, first run
`git clone https://github.com/acharlot-SFS/HyperNova.git` and `cd HyperNova`.

`scripts\publish.ps1`, `install.ps1` and `uninstall.ps1` automate this, and `scripts\release.ps1`
builds the setup file a release offers. PowerShell's default `Restricted` policy refuses to run
scripts; whether to allow them is your choice, and the two commands above need none of them.

Setup itself downloads the speech detector and the standard speech model (about 461 MB, once,
checked against their published fingerprints), so Nova is ready when it first opens. A short welcome guide then has you check your
button, test your microphone by saying a sentence, try typing, and practise Nova Mode in a box that
cannot reach the rest of your computer. Pressing things by name and starting with Windows are on for
a new install; switch either off under Settings. **Nothing else is ever downloaded unless you press Download for it.**

## Using it

| To | Do this |
| --- | --- |
| Type with your voice | Hold **Windows + Alt**, talk, let go |
| Go hands-free | Tap it twice; tap once more, or click the **×** on the marker, to stop |
| Switch to Nova Mode | Hold it and say just “**Nova**”, then pause |
| Type something without leaving Nova Mode | Say “**type** see you at three” |
| Switch back to typing | Say “**scribe**” on its own |

The microphone is open only while the button is held, or hands-free. Pressing some other key while
holding it cancels.

**Hands-free** keeps listening with nothing held: words are typed, or commands run, at each pause.
It switches itself off after two minutes with nothing said, and when the screen locks.

Opening a microphone that has been idle can take most of a second. Until sound is arriving, the
marker’s outline is broken into dashes and its insides are grey: wait for it to turn solid before
you talk.

You can also **click and hold the logo** on the Home page. It does what the button does, in
whichever mode is set, and leaves the keyboard in the app you were using, so the words go there.
If Nova itself was the app in front, dictated words go into the “Try it here” box.

**A switch word only counts when it is said by itself**, followed by a pause or by letting go.
“Nova, open Chrome” said in one breath is typed like any other sentence, and “okay, scribe” does
not switch back.

**Scribe Mode** only types: nothing you say is obeyed, apart from “Nova” by itself as the first
thing in a press.

**Programs running as administrator**, such as Task Manager, are closed to ordinary programs:
Windows does not let Nova read, press or type anything in them. Nova says so, and keeps dictated
words ready to paste.

**Nova Mode** carries out each command when you pause, so you can keep holding and say the
next one. The mode stays until you switch back. Nova always starts in Scribe Mode.

- “Type …” types the words at your pause and does **not** press Enter; say “send it” for that.
  Anything after that pause is a command again.
- “Type” on its own makes your next sentence the words.
- Before something hard to undo, Nova asks. Hold the button and say “yes” or “no”.
- **Follow-ups:** after “switch to the orders tab”, “close it” closes that tab; “bring it back”
  reopens it; “do that again” repeats the last command. Closing a whole window this way asks
  first. Nova forgets what “it” was after a minute, when you press a key or click, or when another
  window comes forward. This works with or without a language model and is never saved.

You can also flip **Nova Mode** with the switch at the top of the window or from the
notification-area icon. That only changes the mode; nothing happens until you hold the button.

The button and both switching words are yours to choose, under Settings → Talking: press
**Change**, then the keys you want. A button can be a single key, a
combination of up to four, or a middle or side mouse button. In a combination, other apps may see
the keys pressed before the last one, so press modifiers (Ctrl, Shift, Alt, Win) first.

### Things to say in Nova Mode

| Say | What happens |
| --- | --- |
| “open Chrome”, “open youtube dot com” | Opens or switches to an app or site |
| “new tab”, “close tab”, “reopen tab”, “go back” | Works the browser |
| “go to the Gmail tab” | Finds a tab you have open |
| “click Reply”, “open the first result” | Presses something on screen |
| “on the screen, click plugins” | Looks only at what is on screen |
| “search for pizza near me” | Searches in the tab you are on |
| “scroll down”, “scroll to the top” | Moves the page |
| “send it”, “new line”, “press control shift t” | Presses keys |
| “select all”, “delete the last word”, “scratch that” | Edits text |
| “volume down”, “mute”, “next song” | Sound and music |
| “minimize this”, “show desktop”, “lock screen”, “take a screenshot” | Runs the computer |
| “new tab and then reload” | Two at once |

The **Commands** page lists them all, and saying “what can I say” opens it. Buttons, links and tabs can be **described** rather than
named exactly (“click the gear icon”): a clear word match is pressed at once, otherwise the
on-device language model chooses from what is on screen, or presses nothing. With **Press things
by name** on (off by default), the name alone is enough.

**“On the screen, …”** says a request is about what you can see, so it is never taken for a
command. Name the thing (“on the screen, click plugins”) or say what you are after (“on the screen,
let me pay”). With a language model on, it picks by meaning; without one, your words are matched
against the labels.

## The marker on screen

A small marker above the taskbar appears while the button is held.

| You see | It means |
| --- | --- |
| Logo and moving lines, blue | Your words will be typed |
| Logo and moving lines, coral | Your words will be obeyed |
| Spinning ring, same colour | Still working (shown only after a quarter of a second) |
| A short message | The result, or a question |
| A warning triangle | Something went wrong |
| A small coloured dot on the logo | A language model is on or being asked; its colour says which |

While a model works, the marker reads “Asking …” with its nickname or name. Both mode colours and
each model’s dot colour can be changed. The marker never takes the keyboard from the app you are in.

## The window

- **Home:** what Nova is doing and how to use it, your last 100 dictations in a scrolling list
  (Copy, and Show more for long ones), and a practice box. The logo pulses as you talk. On the
  planet below it: words dictated today, roughly the time that saved (typing at 40 words a minute
  against speaking at 150), and the microphone in use, by name.
- **Commands:** *Built in* lists everything you can say in Nova Mode. *Yours* builds your own
  commands: a phrase and one or more steps, each opening an app or website, pressing keys, typing
  text or running a built-in command. They come before the built-in ones.
- **Words:** spellings for names and jargon in Scribe Mode, a separate list of corrections for what
  is heard in Nova Mode, and text shortcuts that expand while you type.
- **Settings:**
  - *Talking:* the button, both switching words, microphone, how much to tidy your words, longer
    pauses.
  - *Models:* the speech model; the optional language models, each with a nickname and a dot
    colour; whether to use the graphics card, which one, and an optional NVIDIA speed-up.
  - *Look:* mode colours, light, dark or match Windows (the default), the marker, sounds.
  - *General:* asking before risky actions, pressing by name, start with Windows, history, data
    folder, setup.

Text on the pages can be highlighted and copied.

## Dictation cleanup

Typed text is tidied by rules on your computer: filler words are removed, changes of mind are
followed (“meet at three, no, four” becomes “meet at four”), numbers and lists are written out
properly, and terminals get terminal-friendly text. Choose Full, Lightly or Not at all.

It works from what the speech model writes, including its punctuation, so results depend a little
on how you speak:

- A bare “no”, “actually” or “sorry” only counts as a change of mind when it is heard as an aside,
  set off by pauses.
- **Hands-free cleans each phrase on its own.** A change of mind, a list or an email layout that
  spans a pause is not followed. Hold the button to say it all in one go.
- Terminals get no final full stop, and shell commands are written as commands.

## Speech models

Pick one under **Settings → Models**. All run on your computer.

| Model | Download | Languages | Licence |
| --- | --- | --- | --- |
| Parakeet 110M (light) | 103 MB | English | CC BY 4.0 |
| Canary 180M Flash (medium) | 147 MB | English | CC BY 4.0 |
| **Parakeet 0.6B v2 (standard, default)** | 460 MB | English | CC BY 4.0 |
| Parakeet 0.6B v3 | 465 MB | 25 European | CC BY 4.0 |

The two 0.6B models are downloaded from [a copy on Nova's releases page](https://github.com/acharlot-SFS/HyperNova/releases/tag/models-v1),
so the file Nova checks for does not change underneath it. The others come from their publishers.

Measured with two of Windows' synthetic voices, with and without added static. Expect different
numbers with a real voice in a real room. Memory is for the speech recognizer only.

| | Standard | Medium | Light |
| --- | --- | --- | --- |
| RAM, just loaded | 690 MB | 260 MB | 180 MB |
| RAM after long dictation | 1,240 MB | 640 MB | 470 MB |
| Words wrong, clean | 0.3% | 1.0% | 1.2% |
| Words wrong, some noise | 0.2% | 2.9% | 1.2% |
| Words wrong, loud noise | 2.2% | 3.9% | 6.4% |
| 10 seconds of speech takes | 0.37 s | 0.64 s | 0.14 s |

- **Light** punctuates less, so spoken changes of mind are not always applied.
- **Medium** can invent words from noise alone. Nova passes it only what sounds like speech, which
  stopped that in tests with static; a television or other people talking can still get through.
  In one spoken check it misheard “new tab”.
- The 25-language model has not been measured. Commands and cleanup rules are English only.

**RAM.** The recognizer's working memory grows with long dictation. Recordings over 15 seconds
are transcribed in pieces, cut at pauses, and after 30 quiet seconds Nova reloads the model to
give the RAM back (about a second and a half; a press made meanwhile is still recorded). With
the standard model the whole app runs at about 1 GB, sometimes more. **Settings → Models** shows an
estimate for whichever models you have chosen.

## Saying it your own way (optional)

With a language model, you don't need the exact command in Nova Mode: “it's way too loud in
here” turns the volume down. It runs inside Nova, with no server and no network call, on your
graphics card where there is one that supports Vulkan and otherwise on the processor. Speech
recognition always runs on the processor.
Download one under **Settings → Models**; pressing **Use** turns the feature on. The bin
beside any model you are not using uninstalls it, deleting its files.

| Model | Download | RAM | Licence |
| --- | --- | --- | --- |
| Qwen2.5 1.5B (light) | 1.1 GB | adds about 1.2 GB | Apache 2.0 |
| Qwen3.5 4B (medium) | 2.7 GB | adds about 2.9 GB | Apache 2.0 |
| Gemma 4 E4B (largest) | 4.6 GB | adds about 5.3 GB | Apache 2.0 |

The first comes from its maker. The other two are packaged for llama.cpp by
[Unsloth](https://huggingface.co/unsloth) and the [llama.cpp project](https://huggingface.co/ggml-org).
Every download is pinned to one published file and checked against its fingerprint.

- Exact commands and your own phrases never touch the model, so they stay instant.
- Dictation never reaches it.
- The model can only reply with Nova's own commands (a grammar enforces it), and replies the words
  do not support are thrown away.
- Anything it guesses that would send, delete, close or quit asks first.
- **Nothing it works out is remembered.** To make a phrase always do something, add it under
  Commands → Yours.

### Nicknames

Give a downloaded model a nickname under **Settings → Models** (none is set to begin with), and you
can hand it requests in Nova Mode, even with “Say commands your own way” off:

| Say | What happens |
| --- | --- |
| “*nickname*, it’s way too loud” | That one request goes to that model |
| “*nickname*” on its own | It stays on until you let go of the button or end hands-free |
| “Nova” on its own | Lets it go again |

A model other than your everyday one takes a few seconds to start the first time, and is put away
after five minutes unused. Pick ordinary words that are easy to hear.

**How the three compare.** Typed test requests on a Ryzen AI 9 465 laptop, **on the processor
alone**. The sets are small, and the instructions were written with the 1.5B model, so read them as
a rough guide.

| | 1.5B | Qwen3.5 4B | Gemma 4 E4B |
| --- | --- | --- | --- |
| Everyday requests right (99) | 88 | 94 | 96 |
| Of those, acted wrongly without asking | 4 | 1 | 2 |
| Finds the thing on screen you describe (30) | 20 | 27 | 30 |
| Typical time for a request | 0.3 s | 0.7 s | 0.8 s |
| Typical time to find something on screen | 1 s | 4 s | 3.5 s |
| Time to load | 4 s | 14 s | 14 s |

**With the graphics card.** One later run on the same laptop’s built-in Radeon 880M
(`nova-cli bench`; a shorter test than the table above, so compare within it only):

| Processor → graphics | 1.5B | Qwen3.5 4B | Gemma 4 E4B |
| --- | --- | --- | --- |
| Time to load | 3.2 → 1.6 s | 8.1 → 3.6 s | 8.4 → 4.8 s |
| A request | 0.33 → 0.23 s | 0.81 → 0.51 s | 0.96 → 0.58 s |
| Finding something on screen | 0.6 → 0.5 s | 2.9 → 1.1 s | 2.2 → 1.0 s |

If answers misbehave, switch off **Use the graphics card**.

### Choosing the graphics card

**Settings → Models → Graphics card** says which card the models are on and lets you pick another.
*Automatic* leaves it to the library: every separate card, or the built-in one if that is all there
is. Naming the built-in one is the only way to use it in a computer that also has a separate card.
A change applies the next time a model loads.

### NVIDIA speed-up (optional, experimental)

Nova reaches every make of card through Vulkan. For an NVIDIA card it can use NVIDIA's CUDA
instead, which is usually quicker. The row appears under **Graphics card** when an NVIDIA card is
the one in use. It is a large download, so nothing is fetched until you press **Download**:

| Part | From | Size |
| --- | --- | --- |
| LLamaSharp's CUDA 12 build of llama.cpp | nuget.org | 228 MB |
| NVIDIA's CUDA 12.8 runtime (cudart, cuBLAS) | developer.download.nvidia.com | 540 MB |

That is about 770 MB to download and 1.3 GB on disk, kept with the models. Each part is checked
against its published fingerprint. It needs an NVIDIA driver that supports CUDA 12, and Nova
restarts once to start using it. The row has a switch to turn it off and a button to remove it.

If it cannot start (an old driver, say), Nova carries on with Vulkan, then the processor, and the
row says so. The error log, `%APPDATA%\HyperNova\nova.log`, records which libraries were loaded.
**This has not yet been run on an NVIDIA card.** Vulkan on NVIDIA and Intel graphics has not been
tried either.

Qwen2.5 3B and 7B and Qwen3.5 2B were tried too and are not offered: the 3B did no better than
the 1.5B and is not licensed for business, the 7B was matched by the 4B in far more memory, and
the 2B did no better than the 1.5B.

The test requests are in `tools\Nova.Cli\eval`. Write a report with
`nova-cli report <out.md> <file.tsv>...`, or try your own wording with
`nova-cli think "make it quieter"`. Set `NOVA_REASONER` to `reasoner-qwen35-4b` or
`reasoner-gemma4-e4b` to try a larger model with these.

## Your data

Everything stays on the computer. Your voice is turned into text in memory and not kept.

| What | Where |
| --- | --- |
| Downloaded models | `%LOCALAPPDATA%\HyperNova\models` |
| Settings | `%APPDATA%\HyperNova\settings.json` |
| History, your commands, words and shortcuts (encrypted for your Windows account) | `%APPDATA%\HyperNova` |
| Log (kinds of error, and which graphics libraries loaded; never what was said) | `%APPDATA%\HyperNova\nova.log` |

History can be switched off or erased under **Settings → General**. The only network use is
downloading a model when you ask for it.

## Smart App Control: read this before running

If Windows 11's **Smart App Control** is on, it can refuse to load programs it does not
recognise, including ones you built yourself (“An Application Control policy has blocked this
file”). With it enforced, verdicts during development were unpredictable: some builds ran, some
were blocked, and at least one blocked build ran a few hours later. A blocked app closes
immediately without a window.

The dependable answer is to **code-sign the build** with a certificate from a trusted authority
(for example Azure Artifact Signing). Sign `Nova.exe` and the `Nova*.dll` files, and any other
file Windows still reports. It is needed anyway to hand a built copy of Nova to anyone else.

Nova and its scripts never change this setting, and the project does not try to get around it. We
do not recommend turning it off for Nova: it protects the whole PC, and may not be possible to turn
back on without resetting Windows. To see what was blocked: Event Viewer → Applications and
Services Logs → Microsoft → Windows → CodeIntegrity → Operational, event 3077.

## Known limits

- Windows blocks input into apps running as administrator.
- Windows + Alt is the button unless you choose another. In a combination, other apps may see the
  first key go down before the last one does.
- With “type …” in Nova Mode, a pause ends the typing; what follows is taken as a command.
- Pressing by name depends on apps exposing their controls to Windows accessibility; some draw
  their own and cannot be read.
- One press records at most six minutes.
- Everyday language is English only.
- Not tested on ARM PCs.

## Development

```
src/Nova.Core     cleanup, command parsing, typing/Nova Modes, storage (no Windows code)
src/Nova.Engine   microphone, speech models, the button, typing, UI Automation, orchestration
src/Nova.App      WPF app: window, on-screen marker, tray, setup
tools/Nova.Cli    diagnostics and end-to-end checks
tests/            unit tests for Nova.Core
website/          static landing page; its pictures come from Nova.exe --screenshots
```

```powershell
dotnet test tests\Nova.Core.Tests
```

Checks that need real audio or a real desktop:

```powershell
dotnet build tools\Nova.Cli
.\scripts\make-test-audio.ps1  # makes recordings with Windows' voices (needs scripts allowed)
$cli = ".\tools\Nova.Cli\bin\Debug\net10.0-windows\win-x64\nova-cli.exe"
& $cli models install all      # speech detector and standard model
& $cli models install reasoner # the smallest language model
& $cli doctor                  # read-only: mic, apps, volume, UI Automation, hooks
& $cli live test-audio         # the whole engine on recordings; types nothing
& $cli e2e                     # really types and clicks, inside its own test window only
```

`e2e` needs an unlocked desktop. Leave the keyboard and mouse alone while it runs.

`Nova.exe --screenshots <folder>` renders every page to PNG with sample data.

## Credits

[sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) ·
NVIDIA Parakeet TDT 0.6B and 110M and Canary 180M Flash (CC BY 4.0) · Silero VAD (MIT) ·
[Qwen2.5 and Qwen3.5](https://huggingface.co/Qwen) (Apache 2.0) ·
[Gemma 4](https://huggingface.co/google) (Apache 2.0) ·
[llama.cpp](https://github.com/ggml-org/llama.cpp) and
[LLamaSharp](https://github.com/SciSharp/LLamaSharp) (MIT) ·
[NAudio](https://github.com/naudio/NAudio) (MIT)

## Licence

Nova's code is under the [MIT licence](LICENSE). The libraries it is built with and the models it
downloads have their own, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
