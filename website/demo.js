"use strict";

const $ = (id) => document.getElementById(id);

/* ---------- theme ---------- */
const root = document.documentElement;
let storedTheme = null;
try { storedTheme = localStorage.getItem("nova-theme"); } catch { /* storage may be blocked */ }
root.dataset.theme = storedTheme || (matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark");
$("theme").addEventListener("click", () => {
  const next = root.dataset.theme === "light" ? "dark" : "light";
  root.dataset.theme = next;
  try { localStorage.setItem("nova-theme", next); } catch { /* ignore */ }
});

/* ---------- scripted demo ---------- */
let run = 0; // bumping this cancels the running script
let inNovaMode = false;
let handsFree = false;

const sleep = (ms, token) =>
  new Promise((resolve, reject) => setTimeout(() => (token === run ? resolve() : reject(new Error("stopped"))), ms));

function focusWindow(id) {
  document.querySelectorAll(".win").forEach((w) => w.classList.toggle("focus", w.id === id));
}

/* The marker: lines while talking, otherwise a short message. */
function pill(text, kind) {
  const el = $("pill");
  el.hidden = text === null;
  el.classList.toggle("talking", kind === "talking" || kind === "waking");
  el.classList.toggle("waking", kind === "waking");
  el.classList.toggle("ask", kind === "ask");
  el.classList.toggle("nova-pill", inNovaMode);
  el.querySelector(".text").textContent = text || "";
  el.querySelector(".text").hidden = !text;
  el.querySelector(".bars").hidden = kind !== "talking" && kind !== "waking";
  el.querySelector(".close").hidden = !handsFree;
}

function mode(nova) {
  inNovaMode = nova;
  $("mode-tag").textContent = nova ? "Nova Mode" : "Scribe Mode";
  $("mode-tag").classList.toggle("on", nova);
}

function caption(who, words) {
  $("who").textContent = who;
  $("said").textContent = words;
}

async function say(words, token) {
  pill("", "talking");
  caption("You say", "");
  for (const word of words.split(" ")) {
    $("said").textContent += ($("said").textContent ? " " : "") + word;
    await sleep(160, token);
  }
  await sleep(450, token);
}

async function typeInto(fieldId, text, token) {
  const span = document.querySelector(`#${fieldId} span`);
  for (const ch of text) {
    span.textContent += ch;
    await sleep(18, token);
  }
}

function addLine(container, text, className) {
  const line = document.createElement("div");
  line.className = className;
  line.textContent = text;
  $(container).appendChild(line);
}

function send(fieldId, logId, prefix, className) {
  const span = document.querySelector(`#${fieldId} span`);
  addLine(logId, prefix + span.textContent, className);
  span.textContent = "";
}

function browserTabs(names, here) {
  const bar = $("web-tabs");
  bar.textContent = "";
  for (const name of names) {
    const tab = document.createElement("span");
    tab.textContent = name;
    tab.classList.toggle("here", name === here);
    bar.appendChild(tab);
  }
}

function page(lines) {
  $("web-body").textContent = "";
  for (const line of lines) addLine("web-body", line, "result");
}

const orders = ["Order 1042: packed", "Order 1043: waiting", "Order 1044: shipped"];
const home = ["Welcome back", "3 new orders today"];

const script = [
  async (t) => {
    focusWindow("win-chat");
    caption("You", "hold Windows + Alt");
    pill("", "waking"); // dashed until the microphone is hearing
    await sleep(900, t);
  },
  async (t) => {
    await say("uh the demo is friday at 4 pm, no, 5 pm", t);
    caption("You", "let go");
    pill(null);
    await typeInto("chat-field", "The demo is Friday at 5 PM.", t);
    await sleep(900, t);
  },
  async (t) => {
    await say("Nova.", t);
    mode(true);
    pill("Nova Mode");
    await sleep(1200, t);
  },
  async (t) => {
    await say("Send it.", t);
    send("chat-field", "chat-log", "You: ", "msg");
    pill("Pressed Enter");
    await sleep(1000, t);
  },
  async (t) => {
    await say("Open Terminal.", t);
    focusWindow("win-term");
    pill("Opened Terminal");
    await sleep(900, t);
  },
  async (t) => {
    await say("Type fix the failing checkout tests.", t);
    pill("Typed");
    await typeInto("term-field", "Fix the failing checkout tests.", t);
    await sleep(600, t);
    await say("Send it.", t);
    send("term-field", "term-log", "› ", "dim");
    addLine("term-log", "Working…", "dim");
    pill("Pressed Enter");
    await sleep(1000, t);
  },
  async (t) => {
    await say("Go to the orders tab.", t);
    focusWindow("win-web");
    browserTabs(["Shop", "Orders"], "Orders");
    page(orders);
    pill("Switched to Orders");
    await sleep(1200, t);
  },
  async (t) => {
    await say("Close it.", t);
    browserTabs(["Shop"], "Shop");
    page(home);
    pill("Closed the tab");
    await sleep(1100, t);
  },
  async (t) => {
    await say("Bring it back.", t);
    browserTabs(["Shop", "Orders"], "Orders");
    page(orders);
    pill("Reopened the tab");
    await sleep(1100, t);
  },
  async (t) => {
    await say("Empty trash.", t);
    pill("Empty the Recycle Bin for good? Say “yes” or “no”.", "ask");
    await sleep(2200, t);
    await say("No.", t);
    pill("Cancelled");
    await sleep(900, t);
  },
  async (t) => {
    await say("Scribe.", t);
    mode(false);
    pill("Scribe Mode");
    await sleep(1200, t);
  },
  async (t) => {
    focusWindow("win-chat");
    handsFree = true;
    caption("You", "double-tap Windows + Alt for hands-free");
    pill("Hands-free on");
    await sleep(1500, t);
    await say("see you all there", t);
    await typeInto("chat-field", "See you all there.", t);
    pill("", "talking");
    await sleep(900, t);
    caption("You", "tap Windows + Alt to stop");
    handsFree = false;
    pill("Hands-free off");
    await sleep(1500, t);
    pill(null);
  },
];

function reset() {
  handsFree = false;
  mode(false);
  focusWindow("");
  pill(null);
  $("chat-log").textContent = "";
  $("term-log").textContent = "";
  browserTabs(["Shop", "Orders"], "Shop");
  page(home);
  document.querySelectorAll(".field span").forEach((s) => (s.textContent = ""));
}

async function play() {
  const token = ++run;
  reset();
  $("play").disabled = true;
  $("stop").disabled = false;
  try {
    for (const step of script) await step(token);
    caption("", "That's the whole loop.");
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
  caption("You say", "Press play to start.");
  $("play").disabled = false;
  $("stop").disabled = true;
}

reset();
$("play").addEventListener("click", play);
$("stop").addEventListener("click", stop);
$("pill-close").addEventListener("click", stop);
$("play-logo").addEventListener("click", () => {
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

/* Made with: Nova.exe --screenshots <folder> */
const shots = [
  ["Home", "home", 1112, "What Nova is doing, how to use it, what you recently dictated, today's word count and your microphone."],
  ["More details", "guide", 1515, "Every way of using Nova: keys to press, words to say and what each one gets you."],
  ["Commands", "commands", 1112, "Everything you can say in Nova Mode, grouped."],
  ["Models", "settings-models", 1112, "Choose the speech and language models, and see roughly how much memory they take."],
];
tabs("shot-tabs", shots.map((s) => s[0]), (i) => {
  const [name, file, height, note] = shots[i];
  for (const theme of ["dark", "light"]) {
    const image = $("shot-" + theme);
    image.height = height;
    image.src = `shots/${theme}-${file}.png`;
    image.alt = `The ${name} page of the Nova app`;
  }
  $("shot-note").textContent = note;
});

/* What the app types when these are spoken in one hold. The rules are tested in tests/Nova.Core.Tests/CleanupTests.cs. */
const examples = [
  ["Change of mind", "uh hey sam so um the demo is friday at 4 pm, no, 5 pm", "Hey Sam, the demo is Friday at 5 PM."],
  ["Fillers", "Okay so, um, hmm, the plan is to, uh, finish the design first and then, like, start coding.", "The plan is to finish the design first and then start coding."],
  ["Punctuation", "Hi team comma quick update period the build is green exclamation mark", "Hi team, quick update. The build is green!"],
  ["Lists", "Three things I need from you: one, the logo files, two, the brand colors, and three, the final homepage copy.", "Three things I need from you:\n1. The logo files\n2. The brand colors\n3. The final homepage copy"],
  ["Email address", "my email is john dot smith at gmail dot com", "My email is john.smith@gmail.com."],
  ["Terminal", "git commit dash m quote fix the bug quote", "git commit -m \"fix the bug\""],
];
tabs("cleanup-tabs", examples.map((e) => e[0]), (i) => {
  $("before").textContent = examples[i][1];
  $("after").textContent = examples[i][2];
});

/* Kept in step with the app's Commands page (src/Nova.App/Pages/CommandsPage.cs). */
const commands = {
  "Apps and web": [
    ["“Open Chrome”", "Opens or switches to an app"],
    ["“Open YouTube Dot Com”", "Opens a website"],
    ["“New Tab”, “Close Tab”, “Reopen Tab”", "Works the browser"],
    ["“Go To The Gmail Tab”", "Finds an open tab"],
    ["“Search For pizza near me”", "Searches in this tab"],
  ],
  "On the screen": [
    ["“Click Reply”", "Presses a button or link"],
    ["“Open The First Result”", "Picks from a list"],
    ["“Click In The Text Box”", "Moves the cursor"],
    ["“Scroll Down”, “Scroll To The Top”", "Moves the page"],
  ],
  "Typing": [
    ["“Type see you at three”", "Types it, stays in Nova Mode"],
    ["“Send It”, “Press Enter”", "Enter"],
    ["“New Line”, “New Paragraph”", "Without sending"],
    ["“Scratch That”", "Removes what Nova just typed"],
    ["“Press Control Shift T”", "Any shortcut"],
  ],
  "Following on": [
    ["“Close It”", "What you just opened or switched to"],
    ["“Bring It Back”", "The tab you just closed"],
    ["“Do That Again”", "Repeats the last command"],
    ["“New Tab And Then Reload”", "Two at once"],
  ],
  "Computer": [
    ["“Minimize This”, “Switch Windows”, “Show Desktop”", "Windows"],
    ["“Quit This”, “Empty Trash”", "Asks first"],
    ["“Lock Screen”, “Dark Mode”, “Take A Screenshot”", ""],
    ["“Volume 50”, “Mute”, “Next Song”", "Sound and music"],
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
