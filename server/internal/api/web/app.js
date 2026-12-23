"use strict";

const $ = selector => document.querySelector(selector);
const form = $("form");
const groups = $("#group");
const key = "sked.profile.v1";
let profile;
let days = [];
let selected;
let request;

function readProfile() {
  try {
    const p = JSON.parse(localStorage.getItem(key));
    if (p && typeof p.name === "string" && p.name.trim() &&
        typeof p.group === "string" && p.group && [0, 1, 2].includes(p.sub)) return p;
  } catch {
    // Storage may be disabled or contain a damaged record.
  }
}

async function getJSON(url) {
  request?.abort();
  const controller = new AbortController();
  request = controller;
  const timer = setTimeout(() => controller.abort(), 15000);
  try {
    const response = await fetch(url, { signal: controller.signal });
    if (!response.ok) throw new Error();
    return await response.json();
  } catch {
    if (request === controller) return null;
  } finally {
    clearTimeout(timer);
  }
}

async function loadGroups() {
  $("#retry").hidden = true;
  groups.replaceChildren(new Option("Загрузка…", ""));
  if (profile) groups.add(new Option(profile.group, profile.group, true, true));
  const result = await getJSON("/groups");
  if (result === undefined) return;
  if (!result?.groups.length) {
    groups.options[0].text = "Группы недоступны";
    $("#retry").hidden = false;
    return;
  }
  groups.replaceChildren(new Option("Выберите группу", ""));
  for (const { name } of result.groups) groups.add(new Option(name, name));
  if (profile) {
    if (!result.groups.some(g => g.name === profile.group)) groups.add(new Option(profile.group, profile.group));
    groups.value = profile.group;
  }
}

function showEditor() {
  $("section").hidden = $("#edit").hidden = true;
  form.hidden = false;
  $("#error").textContent = "";
  $("#actions").hidden = !profile;
  $("#save").textContent = profile ? "Сохранить" : "Открыть расписание";
  $("#fullname").value = profile?.name ?? "";
  form.elements.sub.value = String(profile?.sub ?? 0);
  loadGroups();
}

form.onsubmit = event => {
  event.preventDefault();
  const next = {
    name: $("#fullname").value.trim(),
    group: groups.value,
    sub: Number(form.elements.sub.value)
  };
  try {
    localStorage.setItem(key, JSON.stringify(next));
  } catch {
    $("#error").textContent = "Не удалось сохранить профиль. Разрешите сайту хранить данные в браузере.";
    return;
  }
  profile = next;
  showSchedule();
};

$("#reset").onclick = () => {
  if (!confirm("Удалить профиль Sked из этого браузера?")) return;
  try {
    localStorage.removeItem(key);
  } catch {
    $("#error").textContent = "Не удалось удалить профиль.";
    return;
  }
  location.reload();
};
$("#edit").onclick = showEditor;
$("#retry").onclick = loadGroups;
$("#cancel").onclick = showSchedule;
window.addEventListener("storage", event => {
  if (event.key === key || event.key === null) location.reload();
});

const moscow = new Intl.DateTimeFormat("sv-SE", { timeZone: "Europe/Moscow" });
const today = () => moscow.format(new Date());
const formatDate = (date, options) => new Date(date).toLocaleDateString("ru-RU", { ...options, timeZone: "UTC" });

function showSchedule() {
  form.hidden = true;
  $("section").hidden = $("#edit").hidden = false;
  $("#error").textContent = "";
  $("#student").textContent = profile.name;
  $("#details").textContent = profile.group + " · " + (profile.sub ? profile.sub + "-я подгруппа" : "Все подгруппы");
  days = [];
  selected = today();
  $("nav").replaceChildren();
  $("#date").textContent = "";
  $("#list").replaceChildren();
  refresh();
}

async function refresh() {
  $("#refresh").disabled = true;
  $("#status").textContent = days.length ? "" : "Загрузка расписания…";
  const result = await getJSON("/schedule?group=" + encodeURIComponent(profile.group));
  if (result === undefined) return;
  $("#refresh").disabled = false;
  if (!result) {
    $("#status").textContent = "Не удалось обновить расписание. Попробуйте ещё раз.";
    return;
  }
  $("#status").textContent = "";
  days = result.days;
  const dates = [...new Set([today(), ...days.map(day => day.date)])].sort();
  if (!dates.includes(selected)) selected = today();
  const nav = $("nav");
  if (Array.from(nav.children, button => button.dataset.date).join() === dates.join() &&
      nav.querySelector('[aria-pressed="true"]')?.dataset.date === selected) {
    renderDay();
    return;
  }
  nav.replaceChildren();
  for (const date of dates) {
    const button = document.createElement("button");
    button.dataset.date = date;
    button.textContent = formatDate(date, { weekday: "short" });
    button.setAttribute("aria-label", formatDate(date, { weekday: "long", day: "numeric", month: "long" }));
    button.append(element("b", date.slice(-2)));
    button.onclick = () => selectDay(date);
    nav.append(button);
  }
  selectDay(selected);
}

function element(tag, text) {
  const node = document.createElement(tag);
  node.textContent = text;
  return node;
}

function selectDay(date) {
  selected = date;
  for (const button of $("nav").children) {
    const active = button.dataset.date === date;
    button.setAttribute("aria-pressed", active);
    if (active) {
      const nav = button.parentElement;
      nav.scrollLeft += button.getBoundingClientRect().left - nav.getBoundingClientRect().left
        + (button.offsetWidth - nav.clientWidth) / 2;
    }
  }
  renderDay();
}

function visible(item) {
  return !profile.sub || !item.subgroup || item.subgroup === profile.sub;
}

function renderDay() {
  const day = days.find(d => d.date === selected);
  const group = day?.groups?.find(g => g.group === profile.group);
  const lessons = (group?.lessons ?? []).filter(visible).sort((a, b) => a.pair - b.pair);
  const list = $("#list");
  list.replaceChildren();
  $("#date").textContent = formatDate(selected, { weekday: "long", day: "numeric", month: "long" });
  const first = lessons.find(l => !l.isRemote && l.start);
  const notes = new Set();
  for (const note of (group?.notes ?? []).filter(visible)) {
    if (note.kind === "startsAt") {
      if (first && note.time && first.start !== note.time) notes.add("Занятия начинаются с " + note.time);
    } else if (note.kind === "lunch" && note.time) {
      notes.add("Обед " + [note.time, note.endTime].filter(Boolean).join("–"));
    } else if (note.text) notes.add(note.text);
  }
  for (const note of notes) list.append(element("p", note));
  if (!lessons.length) {
    list.append(element("p", day ? "На этот день пар нет." : "Расписание на этот день пока не опубликовано."));
  }
  const now = Date.now();
  let next = true;
  for (const lesson of lessons) {
    const card = document.createElement("article");
    const time = document.createElement("div");
    time.append(element("b", lesson.start || "—"), lesson.end || "");
    const info = document.createElement("div");
    const timestamp = t => Date.parse(selected + "T" + t + ":00+03:00");
    const start = timestamp(lesson.start);
    const end = lesson.end ? timestamp(lesson.end) : start + 90 * 60000;
    let label = lesson.pairTo ? "Пары " + lesson.pair + "–" + lesson.pairTo : "Пара " + lesson.pair;
    if (lesson.subgroup) label += " · " + lesson.subgroup + "-я подгруппа";
    if (selected === today() && next && now < end) {
      label += now >= start ? " · Сейчас" : " · Следующая";
      card.className = "current";
      next = false;
    }
    info.append(element("small", label), element("b", lesson.subject));
    const place = lesson.isRemote ? "Дистанционно" : ["Корпус " + lesson.building, lesson.room].filter(Boolean).join(" · ");
    info.append(element("p", [lesson.teacher, place, lesson.note].filter(Boolean).join(" · ")));
    card.append(time, info);
    list.append(card);
  }
}

$("#refresh").onclick = refresh;
$("#today").onclick = () => selectDay(today());
let lastDate = today();
setInterval(() => {
  if (!form.hidden || document.hidden) return;
  if (lastDate !== today()) {
    selected = lastDate = today();
    refresh();
  } else if (days.length) renderDay();
}, 30000);
setInterval(() => {
  if (form.hidden && !document.hidden && !$("#refresh").disabled) refresh();
}, 120000);

profile = readProfile();
if (profile) showSchedule();
else showEditor();
