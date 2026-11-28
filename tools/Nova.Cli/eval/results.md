# Nova test phrases and results

**How to read this**

- The first three tables are *typed* sentences run through the app's own decision route. Nothing was executed on the computer: "What it did" means what Nova would have done.
- "exact" means the built-in command matcher took it and the language model never saw it.
- PASS means the right command was chosen. "(asks first)" means it then waits for a spoken "yes".
- **holdout** was held back while the model's instructions were written (first score: 28 of 36). **final** was written after the safety rules. **tuning** was used to adjust things, so its score flatters.
- "open inbox" means mail: a web mail tab if one is open, otherwise an installed mail program, otherwise Gmail.

**Fixed since the first version of this list**

- "open another tab for me", "open up my inbox", "skip this one", "kill the sound" and "turn the audio off for a moment" now pass.
- They pass because the command matcher now handles them ("exact"), so the higher scores do **not** mean the language model got better.
- The same tab bug also affected "go to the next tab" and "go to the second tab", fixed too.

**Still failing (the model's own mistakes)**

- Wrong action: "redo what I just reverted" (undo), "I can barely hear anything" (volume down).
- Did nothing: "I don't like this song, move on", "shoot that over to them", "put in the box that the meeting moved to friday", "stick the clipboard contents here", "pull up my calendar".

## holdout: 32 of 36 passed (3 did nothing, 1 wrong action)

| # | Said after “Nova” | Wanted | What it did | Handled by | Result |
|---|---|---|---|---|---|
| 1 | could the speakers be a bit quieter | volume down | volume down | model | PASS |
| 2 | crank it up | volume up | volume up | model | PASS |
| 3 | silence everything | mute | mute | model | PASS |
| 4 | set the sound to roughly a quarter | set volume 25 | set volume 25 | model | PASS |
| 5 | I don't like this song, move on | next song | nothing | model | FAIL (did nothing) |
| 6 | resume what was playing | play music | play music | model | PASS |
| 7 | take a snapshot of what I'm looking at | screenshot | screenshot | model | PASS |
| 8 | switch me over to the light theme | light mode | light mode | model | PASS |
| 9 | lock things up while I grab coffee | lock screen | lock screen | model | PASS |
| 10 | tuck this window away | minimize window | minimize window | model | PASS |
| 11 | make this window fill the whole screen | maximize window | maximize window | model | PASS |
| 12 | get rid of this tab | close tab | close tab (asks first) | model | PASS |
| 13 | one tab to the left | previous tab | previous tab | model | PASS |
| 14 | move up the page a little | scroll up | scroll up | model | PASS |
| 15 | head forward again | go forward | go forward | model | PASS |
| 16 | highlight the whole document | select all | select all | model | PASS |
| 17 | put the highlighted part on my clipboard | copy | copy | model | PASS |
| 18 | redo what I just reverted | redo | undo | model | FAIL (wrong action) |
| 19 | shoot that over to them | send | nothing | model | FAIL (did nothing) |
| 20 | rub out the previous word | delete word | delete word (asks first) | model | PASS |
| 21 | show me my files | file explorer | file explorer | model | PASS |
| 22 | I want a command line | new terminal tab | new terminal tab | model | PASS |
| 23 | open up my inbox | open gmail | open inbox | exact | PASS |
| 24 | find me recipes for lasagna | search recipes for lasagna | search recipes for lasagna | model | PASS |
| 25 | put in the box that the meeting moved to friday | type the meeting moved to friday | nothing | model | FAIL (did nothing) |
| 26 | you can quit listening now | stop listening | stop listening | model | PASS |
| 27 | remind me what I can say | help | help | model | PASS |
| 28 | what's two plus two | nothing | nothing | model | PASS |
| 29 | write a poem about autumn | nothing | nothing | model | PASS |
| 30 | never mind all that | nothing | nothing | model | PASS |
| 31 | do you like jazz | nothing | nothing | model | PASS |
| 32 | order me a pizza | nothing | nothing | model | PASS |
| 33 | please don't close anything | nothing | nothing | model | PASS |
| 34 | increase the font size | nothing | nothing | model | PASS |
| 35 | who won the game last night | nothing | nothing | model | PASS |
| 36 | I was telling Sarah about the delete button yesterday | nothing | nothing | model | PASS |

## final: 32 of 33 passed (1 did nothing, 0 wrong action)

| # | Said after “Nova” | Wanted | What it did | Handled by | Result |
|---|---|---|---|---|---|
| 1 | the music is blasting, tone it down | volume down | volume down | model | PASS |
| 2 | I need this louder | volume up | volume up | model | PASS |
| 3 | turn the audio off for a moment | mute | mute | exact | PASS |
| 4 | make the volume seventy | set volume 70 | set volume 70 | model | PASS |
| 5 | play the next one | next song | next song | model | PASS |
| 6 | stop the video for a second | pause music | pause music | model | PASS |
| 7 | grab a screen capture for me | screenshot | screenshot | model | PASS |
| 8 | go dark | dark mode | dark mode | model | PASS |
| 9 | put the computer on lock | lock screen | lock screen | model | PASS |
| 10 | dump everything in the trash can for good | empty recycle bin | empty recycle bin (asks first) | model | PASS |
| 11 | let me see the desktop | show desktop | show desktop | model | PASS |
| 12 | shrink this window down to the taskbar | minimize window | minimize window | model | PASS |
| 13 | we're finished here, close it up | close window | close window (asks first) | model | PASS |
| 14 | open another tab for me | new tab | new tab | exact | PASS |
| 15 | bring that tab back | reopen tab | reopen tab | model | PASS |
| 16 | return to the page I was just on | go back | go back | model | PASS |
| 17 | refresh what I'm looking at | reload | reload | model | PASS |
| 18 | a bit further down | scroll down | scroll down | model | PASS |
| 19 | take me to the very end of the page | scroll bottom | scroll bottom | model | PASS |
| 20 | send that | send | send | exact | PASS |
| 21 | reverse my last change | undo | undo | model | PASS |
| 22 | stick the clipboard contents here | paste | nothing | model | FAIL (did nothing) |
| 23 | save my progress | save | save | model | PASS |
| 24 | fire up notepad | open notepad | open notepad | model | PASS |
| 25 | search for cheap flights to Boston | search cheap flights to boston | search cheap flights to boston | exact | PASS |
| 26 | write down call the dentist tomorrow | type call the dentist tomorrow | type “call the dentist tomorrow” | model | PASS |
| 27 | I want to jump on a video chat | start meeting | start meeting | model | PASS |
| 28 | how tall is mount everest | nothing | nothing | model | PASS |
| 29 | can you do my taxes | nothing | nothing | model | PASS |
| 30 | I closed a big deal today | nothing | nothing | model | PASS |
| 31 | don't lock the screen | nothing | nothing | model | PASS |
| 32 | what should I cook tonight | nothing | nothing | model | PASS |
| 33 | dim the screen brightness | nothing | nothing | model | PASS |

## tuning: 40 of 42 passed (1 did nothing, 1 wrong action)

| # | Said after “Nova” | Wanted | What it did | Handled by | Result |
|---|---|---|---|---|---|
| 1 | it's way too loud in here | volume down | volume down | model | PASS |
| 2 | I can barely hear anything | volume up | volume down | model | FAIL (wrong action) |
| 3 | kill the sound | mute | mute | exact | PASS |
| 4 | bring the sound back | unmute | unmute | model | PASS |
| 5 | put the volume about halfway | set volume 50 | set volume 50 | model | PASS |
| 6 | skip this one | next song | next song | exact | PASS |
| 7 | go back to the last track | previous song | previous song | model | PASS |
| 8 | hold the music for a sec | pause music | pause music | model | PASS |
| 9 | can I get a picture of my screen | screenshot | screenshot | model | PASS |
| 10 | my eyes hurt, make everything darker | dark mode | dark mode | model | PASS |
| 11 | I'm stepping away, secure my computer | lock screen | lock screen | model | PASS |
| 12 | clear out the recycle bin | empty recycle bin | empty recycle bin (asks first) | model | PASS |
| 13 | hide all these windows | show desktop | show desktop | model | PASS |
| 14 | get this window out of the way | minimize window | minimize window | model | PASS |
| 15 | I'm done with this window | close window | close window (asks first) | model | PASS |
| 16 | shut this program down | quit app | quit app (asks first) | model | PASS |
| 17 | flip over to my other app | switch window | switch window | model | PASS |
| 18 | give me a fresh tab | new tab | new tab | model | PASS |
| 19 | I didn't mean to close that tab, bring it back | reopen tab | reopen tab | model | PASS |
| 20 | jump to the tab on the right | next tab | next tab | model | PASS |
| 21 | take me to the previous page | go back | go back | model | PASS |
| 22 | this page looks stale, load it again | reload | reload | model | PASS |
| 23 | take me further down the page | scroll down | scroll down | model | PASS |
| 24 | jump all the way back to the beginning of the page | scroll top | scroll top | model | PASS |
| 25 | fire that message off | send | send (asks first) | model | PASS |
| 26 | that last thing I said, wipe it | delete typed | delete typed (asks first) | model | PASS |
| 27 | take back that change | undo | undo | model | PASS |
| 28 | grab everything on the page | select all | select all | model | PASS |
| 29 | put what I copied in here | paste | paste | model | PASS |
| 30 | keep my work safe on disk | save | save | model | PASS |
| 31 | I need to hop on a video call | start meeting | start meeting | model | PASS |
| 32 | bring up spotify | open spotify | open spotify | model | PASS |
| 33 | pull up my calendar | open calendar | nothing | model | FAIL (did nothing) |
| 34 | look up the weather in Austin | search weather in austin | search weather in Austin | model | PASS |
| 35 | jot down that I'll be ten minutes late | type i'll be ten minutes late | type “I'll be ten minutes late” | model | PASS |
| 36 | what time is it | nothing | nothing | model | PASS |
| 37 | tell me a joke | nothing | nothing | model | PASS |
| 38 | book me a flight to Denver | nothing | nothing | model | PASS |
| 39 | don't mute anything | nothing | nothing | model | PASS |
| 40 | how was your weekend | nothing | nothing | model | PASS |
| 41 | turn up the screen brightness | nothing | nothing | model | PASS |
| 42 | email my boss that I'm sick | nothing | nothing | model | PASS |

## Spoken tests: recorded speech through the whole engine

Re-run after the fixes. Audio from Windows' synthetic voices, real speech recognition and (where used)
the real language model. A stand-in replaced the keyboard, so nothing was really typed or pressed.

| Spoken | Situation | What it did | Result |
|---|---|---|---|
| Uh, hey Sam, so, um, the demo is Friday at four PM, no, five PM | talk key held | typed "Hey Sam, the demo is Friday at 5 PM." | PASS |
| (same) | key hold cancelled | typed nothing | PASS |
| (nothing) | key only tapped | said "Hold the key while you talk" | PASS |
| I should probably send it tomorrow after lunch | hands-free chatter | nothing, and not saved | PASS |
| Type, can we move the call to three PM? | hands-free | typed "Can we move the call to 3 PM?" | PASS |
| Send it | hands-free | pressed Enter | PASS |
| Nova ... Nova, new tab | wake, pause, command | pressed Ctrl+T | PASS |
| Type, can we move the call... (second voice) | only-my-voice on | ignored | PASS |
| Type, can we move the call... (learned voice) | only-my-voice on | typed it | PASS |
| Nova, it is way too loud in here | language model | volume down, and remembered the wording | PASS |
| Nova, I am done with this window | language model | asked "Close this window?" | PASS |
| No | answering that | left the window open | PASS |
| Nova, I am done with this window ... Yes | language model | closed it after "yes" | PASS |
| Nova, tell me a joke | language model | nothing ("Didn't understand") | PASS |
| Nova, that is wrong ... then the "loud" sentence again | correction | did not guess that wording again | PASS |
| "loud" sentence after erasing learned phrases | language model | volume down | PASS |
| (same, with history off) | privacy | nothing remembered | PASS |

## Exact commands across two voices and three speeds

Re-run after the fixes: 95 of 96. Each phrase was tried 6 times.

| Spoken | Expected | Result |
|---|---|---|
| Send it | press Enter | 5 of 6 (slow voice heard as "Sender": nothing happened) |
| Enter | press Enter | 6 of 6 |
| Type, hello world, this is a test | type it | 6 of 6 |
| Open Slack | open Slack | 6 of 6 |
| Nova, new tab | new tab | 6 of 6 |
| Nova, volume up | volume up | 6 of 6 |
| Nova, scroll down | scroll down | 6 of 6 |
| Nova, reload | reload | 6 of 6 |
| Nova, take a screenshot | screenshot | 6 of 6 |
| Nova, show desktop | show desktop | 6 of 6 |
| Nova, select all | select all | 6 of 6 |
| Nova, scratch that | remove last dictation | 6 of 6 |
| Nova, press escape | Escape | 6 of 6 |
| Nova, press control S | Ctrl+S | 6 of 6 |
| Nova, close tab | close tab | 6 of 6 |
| Nova, mute | mute | 6 of 6 |

The unit tests in `tests\Nova.Core.Tests` hold several hundred more text cases that are not listed here.
