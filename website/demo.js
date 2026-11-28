"use strict";

const $ = (id) => document.getElementById(id);

/* ---------- theme ---------- */
const root = document.documentElement;
function applyTheme(theme) {
  root.dataset.theme = theme;
}
let storedTheme = null;
try { storedTheme = localStorage.getItem("nova-theme"); } catch { /* storage may be blocked */ }
applyTheme(storedTheme || (matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark"));
$("theme").addEventListener("click", () => {
  const next = root.dataset.theme === "light" ? "dark" : "light";
  applyTheme(next);
  try { localStorage.setItem("nova-theme", next); } catch { /* ignore */ }
});

/* ---------- scripted hands-free demo ---------- */
let run = 0; // bumping this cancels the running script

const sleep = (ms, token) =>
  new Promise((resolve, reject) => setTimeout(() => (token === run ? resolve() : reject(new Error("stopped"))), ms));

function focusWindow(id) {
  document.querySelectorAll(".win").forEach((w) => w.classList.toggle("focus", w.id === id));
}

function pill(text, kind) {
  const el = $("pill");
  el.hidden = !text;
  el.classList.toggle("ask", kind === "ask");
  el.querySelector("span").textContent = text || "";
}

async function say(words, token) {
  document.body.classList.add("listening");
  pill("Listening");
  const said = $("said");
  said.textContent = "";
  for (const word of words.split(" ")) {
    said.textContent += (said.textContent ? " " : "") + word;
    await sleep(140, token);
  }
  await sleep(300, token);
  document.body.classList.remove("listening");
}

async function typeInto(fieldId, text, token) {
  const span = document.querySelector(`#${fieldId} span`);
  for (const ch of text) {
    span.textContent += ch;
    await sleep(18, token);
  }
}

function addLine(container, html, className) {
  const line = document.createElement("div");
  line.className = className;
  line.textContent = html;
  $(container).appendChild(line);
}

function send(fieldId, logId, who, className) {
  const span = document.querySelector(`#${fieldId} span`);
  addLine(logId, (who ? who + ": " : "› ") + span.textContent, className);
  span.textContent = "";
}

const script = [
  async (t) => {
    $("corner").hidden = false;
    pill("Hands-free on");
    $("said").textContent = "(double-tap Left Ctrl)";
    await sleep(1300, t);
  },
  async (t) => {
    await say("Open team chat.", t);
    focusWindow("win-chat");
    pill("Switched to Team chat");
    await sleep(900, t);
  },
  async (t) => {
    await say("Type yes, uh, Friday at 4, no, 5 PM.", t);
    pill("Typed");
    await typeInto("chat-field", "Yes, Friday at 5 PM.", t);
    await sleep(700, t);
  },
  async (t) => {
    await say("Send it.", t);
    send("chat-field", "chat-log", "You", "msg");
    pill("Sent");
    await sleep(1100, t);
  },
  async (t) => {
    await say("Open Terminal.", t);
    focusWindow("win-term");
    pill("Switched to Terminal");
    await sleep(800, t);
  },
  async (t) => {
    await say("Type fix the failing checkout tests. Send it.", t);
    await typeInto("term-field", "Fix the failing checkout tests.", t);
    await sleep(400, t);
    send("term-field", "term-log", "", "dim");
    pill("Sent");
    addLine("term-log", "Working…", "dim");
    await sleep(1200, t);
  },
  async (t) => {
    await say("Open Wikipedia and search for black holes.", t);
    focusWindow("win-web");
    $("web-title").textContent = "Wikipedia";
    $("web-address").textContent = "wikipedia.org/search?black+holes";
    $("web-body").textContent = "";
    for (const title of ["Black hole", "Supermassive black hole", "Event horizon"]) addLine("web-body", title, "result");
    pill("Opened Wikipedia");
    await sleep(1200, t);
  },
  async (t) => {
    await say("Nova, open the second result.", t);
    $("web-body").children[1].classList.add("picked");
    $("web-title").textContent = "Supermassive black hole";
    pill("Opened result 2");
    await sleep(1400, t);
  },
  async (t) => {
    await say("Nova, empty trash.", t);
    pill("Empty the Recycle Bin for good? Say “yes” or “no”.", "ask");
    await sleep(2000, t);
  },
  async (t) => {
    await say("No.", t);
    pill("Cancelled");
    await sleep(1100, t);
  },
  async (t) => {
    await say("Nova, stop listening.", t);
    $("corner").hidden = true;
    pill("Hands-free off");
    await sleep(1600, t);
    pill("");
  },
];

function reset() {
  document.body.classList.remove("listening");
  focusWindow("");
  pill("");
  $("corner").hidden = true;
  $("chat-log").textContent = "";
  $("term-log").textContent = "";
  $("web-body").textContent = "";
  $("web-title").textContent = "New tab";
  $("web-address").textContent = "Search or enter address";
  document.querySelectorAll(".field span").forEach((s) => (s.textContent = ""));
}

async function play() {
  const token = ++run;
  reset();
  $("play").disabled = true;
  $("stop").disabled = false;
  try {
    for (const step of script) await step(token);
    $("said").textContent = "That's the whole loop.";
  } catch (error) {
    if (error.message !== "stopped") throw error;
    return; // a newer run, or Stop, owns the screen now
  }
  $("play").disabled = false;
  $("stop").disabled = true;
  $("play").textContent = "Play again";
}

function stop() {
  run++;
  reset();
  $("said").textContent = "Press play to start.";
  $("play").disabled = false;
  $("stop").disabled = true;
}

$("play").addEventListener("click", play);
$("stop").addEventListener("click", stop);
$("play-key").addEventListener("click", () => {
  const key = $("play-key");
  key.classList.add("pressed");
  setTimeout(() => key.classList.remove("pressed"), 140);
  $("demo").scrollIntoView();
  play();
});

/* ---------- tabs ---------- */
function tabs(containerId, names, show) {
  const container = $(containerId);
  names.forEach((name, index) => {
    const button = document.createElement("button");
    button.type = "button";
    button.role = "tab";
    button.textContent = name;
    button.addEventListener("click", () => {
      [...container.children].forEach((c) => c.setAttribute("aria-selected", String(c === button)));
      show(index);
    });
    button.setAttribute("aria-selected", String(index === 0));
    container.appendChild(button);
  });
  show(0);
}

/* These pairs are covered by the app's own tests (tests/Nova.Core.Tests/CleanupTests.cs). */
const examples = [
  ["Change of mind", "uh hey sam so um the demo is friday at 4 pm, no, 5 pm", "Hey Sam, the demo is Friday at 5 PM."],
  ["Fillers", "Okay so, um, hmm, the plan is to, uh, finish the design first and then, like, start coding.", "The plan is to finish the design first and then start coding."],
  ["Punctuation", "Hi team comma quick update period the build is green exclamation mark", "Hi team, quick update. The build is green!"],
  ["Lists", "Three things I need from you: one, the logo files, two, the brand colors, and three, the final homepage copy.", "Three things I need from you:\n1. The logo files\n2. The brand colors\n3. The final homepage copy"],
  ["Email address", "my email is john dot smith at gmail dot com", "My email is john.smith@gmail.com"],
  ["Terminal", "git commit dash m quote fix the bug quote", "git commit -m \"fix the bug\""],
];
tabs("cleanup-tabs", examples.map((e) => e[0]), (i) => {
  $("before").textContent = examples[i][1];
  $("after").textContent = examples[i][2];
});

const commands = {
  "Any time": [
    ["“type …”", "Types the words after “type”"],
    ["“send it” or “enter”", "Presses Enter"],
    ["“open Slack”, “open Gmail”", "Opens or switches to an app or site"],
    ["“Nova”", "Wakes it for one command"],
  ],
  "Typing": [
    ["Nova, new line / new paragraph", "Without sending"],
    ["Nova, scratch that", "Removes what was just typed"],
    ["Nova, select all / delete the last word", "Editing keys"],
    ["Nova, press control shift t", "Any shortcut"],
    ["Nova, make this shorter", "Rewrites the selection (needs a local AI model server)"],
  ],
  "Browser": [
    ["Nova, new tab / close tab / next tab", ""],
    ["Nova, go back / reload / scroll down", ""],
    ["Nova, search invoices", "Searches the site you are on"],
    ["Nova, go to the Figma tab", ""],
    ["Nova, open the first result", "Up to the tenth"],
  ],
  "Computer": [
    ["Nova, volume 50 / mute", ""],
    ["Nova, next song / pause the music", ""],
    ["Nova, dark mode / lock screen / take a screenshot", ""],
    ["Nova, minimize this / switch windows", ""],
    ["Nova, empty trash / quit this", "Asks first"],
  ],
  "Press by name": [
    ["Nova, click Sign in", "Any button or link you can see"],
    ["Nova, Reply", "With Remote on, no “click” needed"],
    ["Nova, second one", "Picks from a list"],
  ],
};
const groups = Object.keys(commands);
tabs("command-tabs", groups, (i) => {
  const body = $("command-body");
  body.textContent = "";
  for (const [phrase, note] of commands[groups[i]]) {
    const row = body.insertRow();
    row.insertCell().textContent = phrase;
    row.insertCell().textContent = note;
  }
});
