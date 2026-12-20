async function startPlanner() {
  "use strict";

  const $ = id => document.getElementById(id);
  const main = $("content");
  const noteDialog = $("note-dialog");
  const bookDialog = $("book-dialog");
  const noteForm = $("note-form");
  const bookForm = $("book-form");
  const [{ colors, presets, validFoodPhoto, FOOD_PHOTO_MAX_BYTES, validWeight, sweetStreak, monthSweets, mealTypes, validMeal }, { openPlanner, legacyEntries, signIn, restoreSession, signOut, accountName }] = await Promise.all([
    import("./model.mjs"), import("./store.mjs")
  ]);
  let session;
  let restoreError="";
  try { session=await restoreSession(3); } catch(error) { restoreError=error.message||"Δεν ήταν δυνατός ο έλεγχος σύνδεσης."; }
  if (!session) {
    const login=$("login-screen"), form=$("login-form"), error=$("login-error"), submit=$("login-submit");
    login.hidden=false;
    if(restoreError){error.textContent=restoreError;error.hidden=false;}
    session=await new Promise(resolve=>{
      form.addEventListener("submit",async event=>{
        event.preventDefault(); if(submit.disabled)return;
        submit.disabled=true; error.hidden=true;
        try {
          const token=await signIn($("login-username").value,$("login-password").value,$("login-remember")?.checked!==false,3);
          $("login-password").value=""; login.hidden=true; resolve(token);
        } catch(e) { error.textContent=e.message||"Αποτυχία σύνδεσης.";error.hidden=false; }
        finally {submit.disabled=false;}
      });
    });
  }
  $("planner-shell").hidden=false;
  const accountLink = $("account-open") || $("logout");
  if(accountLink){accountLink.setAttribute("aria-label","Account");accountLink.title="Account";accountLink.addEventListener("click",event=>{event.preventDefault();location.hash="account";});}
  const username = accountName?.(session) || "markarv";
  const defaultVisibility = () => ({id:"visibility", calendar:true, food:true, miniCalendar:true});
  let visibility = defaultVisibility(), preferenceBusy = false;
  const paletteDialog = $("palette-dialog");
  const defaults = {id:"palette", background:"#002230", buttons:"#be132d"};
  let palette = defaults, paletteVersion;
  function foreground(hex) {
    const [r,g,b] = hex.slice(1).match(/../g).map(pair => {
      const c = parseInt(pair,16)/255;
      return c <= .04045 ? c/12.92 : ((c+.055)/1.055)**2.4;
    });
    return .2126*r + .7152*g + .0722*b > .179 ? "#000000" : "#ffffff";
  }
  function paint({background,buttons}) {
    const style = document.documentElement.style;
    style.setProperty("--canvas",background);
    style.setProperty("--canvas-ink",foreground(background));
    style.setProperty("--buttons",buttons);
    style.setProperty("--button-ink",foreground(buttons));
    document.querySelector('meta[name="theme-color"]').content = background;
  }
  function preview(value) {
    for (const field of ["background","buttons"]) {
      $(field+"-code").textContent = $("palette-"+field).value = value[field];
    }
    paint(value);
  }
  const selection = () => ({id:"palette",background:$("palette-background").value,buttons:$("palette-buttons").value});
  $("palette-open").onclick = () => {
    paletteVersion = versions.get("pref:palette") ?? null;
    $("palette-error").hidden = true;
    preview(palette);
    paletteDialog.showModal();
  };
  $("palette-form").oninput = () => preview(selection());
  $("palette-reset").onclick = () => preview(defaults);
  $("palette-cancel").onclick = () => paletteDialog.close();
  paletteDialog.onclose = () => paint(palette);
  paletteDialog.oncancel = event => { if ($("palette-save").disabled) event.preventDefault(); };
  $("palette-form").onsubmit = async event => {
    event.preventDefault();
    if ($("palette-save").disabled) return;
    const value = selection();
    const controls = Array.from(event.currentTarget.elements);
    controls.forEach(el => el.disabled = true);
    try {
      await write("pref","palette",value,paletteVersion);
      paletteDialog.close();
      say("Τα χρώματα αποθηκεύτηκαν στη συσκευή ✓");
    } catch (error) {
      $("palette-error").textContent = error.message;
      $("palette-error").hidden = false;
    } finally { controls.forEach(el => el.disabled = false); }
  };
  const unfiled = { id: "", name: "Χωρίς τετράδιο", color: "sky", icon: "pages" };
  const presetOrder = new Map(presets.map((book, index) => [book.id, index]));
  const presetIcons = new Map(presets.map(book => [book.id, book.icon]));
  const entities = { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" };
  const html = value => String(value ?? "").replace(/[&<>"']/g, ch => entities[ch]);
  const icon = (name, css = "") => `<svg class="${css}" aria-hidden="true"><use href="./icons.svg#${name}"/></svg>`;
  const makeId = () => crypto.randomUUID();

  const calFormat = options => new Intl.DateTimeFormat("el-GR", options);
  const monthFmt = calFormat({ month: "long", year: "numeric" });
  const dayFmt = calFormat({ weekday: "long", day: "numeric", month: "long" });
  const shortFmt = calFormat({ day: "numeric", month: "short", year: "numeric" });
  const headerFmt = calFormat({ weekday: "short", day: "numeric", month: "short" });
  const localKey = d => [String(d.getFullYear()).padStart(4, "0"), String(d.getMonth() + 1).padStart(2, "0"), String(d.getDate()).padStart(2, "0")].join("-");
  const parseDay = iso => new Date(iso + "T12:00:00");
  const validDay = iso => typeof iso === "string" && /^\d{4}-\d\d-\d\d$/.test(iso) && !iso.startsWith("0000") && localKey(parseDay(iso)) === iso;

  // Keep the native date picker, but render its mobile value independently of WebKit's intrinsic date input width.
  function displayDate(iso,optional=false){
    return validDay(iso)?shortFmt.format(parseDay(iso)):(optional?"Χωρίς ημερομηνία":"Επιλογή ημερομηνίας");
  }
  function updateDateDisplay(input){
    const text=input?.closest(".date-control")?.querySelector("[data-date-text]");
    if(text)text.textContent=displayDate(input.value,input.id==="note-date");
  }
  document.addEventListener("input",event=>{if(event.target.matches?.(".date-control input[type=date]"))updateDateDisplay(event.target)});
  document.addEventListener("change",event=>{if(event.target.matches?.(".date-control input[type=date]"))updateDateDisplay(event.target)});

  let books = [...presets];
  let notes = [], foods = [], weights = [], recipes = [];
  const recipeDialog=$("recipe-dialog"), recipeForm=$("recipe-form"), monthSweetsDialog=$("month-sweets-dialog");
  let recipeEditing=null, monthSweetsDay="";
  let sweets = new Map(), sweetBusy = false, sweetEditing = null;
  const sweetDialog=$("sweet-dialog"),sweetForm=$("sweet-form");
  const pendingEventsDialog=$("pending-events-dialog");
  let pendingEventsDay="",pendingEventsMarkup="";
  let weightEditing=null, weightStatsOpen=false, weightRange="all";
  const weightDialog=$("weight-dialog"),weightForm=$("weight-form");
  let foodDay = localKey(new Date()), foodEditing = null;
  const foodDialog = $("food-dialog"), foodForm = $("food-form");
  let foodPhoto = null, foodPhotoBusy = false, foodPhotoTicket = 0;
  let versions = new Map();
  let store, reading = 0, statusTimer;
  let storageMessage = "";
  let route = { view: "notes" };
  let selectedDay = localKey(new Date());
  let editing = null;
  let kindChosen = false;
  let toastTimer;

  async function loadData() {
    const ticket = ++reading;
    const entries = store ? await store.all() : [
      ...presets.map(value => ({ key: "book:" + value.id, value })), ...(accountName?.(session)==="markarv"?legacyEntries():[])
    ];
    if (ticket !== reading) return;
    const loadedBooks = [], loadedNotes = [], loadedFoods = [], loadedWeights = [], loadedRecipes = [], loadedSweets = new Map(), nextVersions = new Map();
    let nextVisibility = defaultVisibility(), nextPalette = defaults;
    for (const { key, value, version } of entries) {
      // Retain weight tombstone versions so a deleted day can be entered again.
      if (key.startsWith("weight:") || key.startsWith("sweet:")) nextVersions.set(key,version);
      if (!value) continue;
      nextVersions.set(key, version);
      if (key === "pref:palette") nextPalette = value;
      else if (key === "pref:visibility") nextVisibility = {...defaultVisibility(),...value};
      else if (key.startsWith("note:")) loadedNotes.push(value);
      else if (key.startsWith("food:")) loadedFoods.push(value);
      else if (key.startsWith("recipe:")) loadedRecipes.push(value);
      else if (key.startsWith("sweet:")) loadedSweets.set(value.id, value);
      else if (key.startsWith("weight:")) loadedWeights.push(value);
      else if (key.startsWith("book:")) loadedBooks.push({ ...value, icon: presetIcons.get(value.id) || "pages" });
    }
    books = loadedBooks.sort((a, b) =>
      (presetOrder.get(a.id) ?? 4) - (presetOrder.get(b.id) ?? 4) ||
      a.created - b.created || a.name.localeCompare(b.name, "el"));
    notes = loadedNotes.sort((a, b) => b.updated - a.updated || a.id.localeCompare(b.id));
    foods = loadedFoods.sort((a,b)=>a.created-b.created || a.id.localeCompare(b.id));
    weights = loadedWeights.sort((a,b)=>a.date.localeCompare(b.date));
    recipes = loadedRecipes.sort((a,b)=>b.updated-a.updated||a.id.localeCompare(b.id));
    sweets = loadedSweets;
    palette = nextPalette;
    if (!paletteDialog.open) paint(palette);
    visibility = nextVisibility;
    versions = nextVersions;
  }

  async function reload() { await loadData(); render(); }

  let localRefreshTimer;
  async function write(type, id, record, expected) {
    if (!store) throw new Error(storageMessage || "Η αποθήκευση δεν είναι ακόμη διαθέσιμη.");
    const saved = await store.save(type, id, record, expected);
    // An older cached store module may not return the committed row yet.
    if (!saved) { await loadData(); return; }
    // Show the committed record immediately, without reading the whole database.
    // Invalidate any older reload snapshot and reconcile again in the background.
    ++reading;
    const key = type + ":" + id;
    if (saved.value || type === "weight" || type === "sweet") versions.set(key, saved.version);
    else versions.delete(key);
    if (type === "pref" && id === "palette") {
      palette = saved.value || defaults;
    } else if (type === "pref") {
      visibility = {...defaultVisibility(),...saved.value};
    } else if (type === "book") {
      books = books.filter(b => b.id !== id);
      if (saved.value) books.push({...saved.value,icon:presetIcons.get(id)||"pages"});
      books.sort((a,b)=>(presetOrder.get(a.id)??4)-(presetOrder.get(b.id)??4)||a.created-b.created||a.name.localeCompare(b.name,"el"));
    } else if (type === "sweet") {
      if(saved.value)sweets.set(id, saved.value);else sweets.delete(id);
    } else if (type === "weight") {
      weights=weights.filter(x=>x.id!==id);
      if(saved.value)weights.push(saved.value);
      weights.sort((a,b)=>a.date.localeCompare(b.date));
    } else if (type === "recipe") {
      recipes=recipes.filter(r=>r.id!==id);
      if(saved.value)recipes.push(saved.value);
      recipes.sort((a,b)=>b.updated-a.updated||a.id.localeCompare(b.id));
    } else if (type === "food") {
      foods = foods.filter(f=>f.id!==id);
      if(saved.value)foods.push(saved.value);
      foods.sort((a,b)=>a.created-b.created||a.id.localeCompare(b.id));
    } else {
      notes = notes.filter(n=>n.id!==id);
      if(saved.value)notes.push(saved.value);
      notes.sort((a,b)=>b.updated-a.updated||a.id.localeCompare(b.id));
    }
    clearTimeout(localRefreshTimer);
    localRefreshTimer=setTimeout(()=>reload().catch(()=>{}),150);
  }

  function saving(form, active) {
    if(active) {
      form.dataset.saving="1";
      form.setAttribute("aria-busy","true");
    } else {
      delete form.dataset.saving;
      form.removeAttribute("aria-busy");
    }
    for(const button of form.querySelectorAll('button[type="submit"],[data-close],.delete-button')){
      if(active){
        button.dataset.wasDisabled=button.disabled?"1":"0";
        button.disabled=true;
        if(button.type==="submit"){
          button.dataset.idleLabel=button.textContent;
          button.textContent="Αποθήκευση…";
        }
      } else {
        button.disabled=button.dataset.wasDisabled==="1";
        delete button.dataset.wasDisabled;
        if(button.dataset.idleLabel!==undefined){button.textContent=button.dataset.idleLabel;delete button.dataset.idleLabel;}
      }
    }
  }

  let syncFailed = false, lastSyncNotice = null;
  const SYNC_NOTICE_INTERVAL = 10 * 60 * 1000;
  function syncStatus(state) {
    const el = $("sync-status");
    if (state === "sending") return; // A retry is not proof of reconnection.
    if (state === "pending" || state === "unavailable") {
      clearTimeout(statusTimer);
      syncFailed = true;
      el.dataset.state = "unavailable";
      el.textContent = navigator.onLine === false
        ? "Δεν υπάρχει σύνδεση στο διαδίκτυο, οι αλλαγές δεν συγχρονίζονται με το cloud"
        : "Δεν είναι διαθέσιμη η σύνδεση με το cloud. Οι αλλαγές δεν συγχρονίζονται.";
      el.classList.remove("sync-leaving");
      el.hidden = false;
      return;
    }
    if (state !== "ready" && state !== "saved") return;
    if (navigator.onLine === false) return syncStatus("unavailable");
    const now = Date.now(), recovered = syncFailed;
    // Throttle only the success banner. Keep the existing sync cadence unchanged.
    if (!recovered && lastSyncNotice !== null && now - lastSyncNotice < SYNC_NOTICE_INTERVAL) return;
    lastSyncNotice = now;
    clearTimeout(statusTimer);
    syncFailed = false;
    el.dataset.state = "ready";
    el.textContent = "Όλες οι αλλαγές συγχρονίστηκαν ✓";
    el.classList.remove("sync-leaving");
    el.hidden = false;
    statusTimer = setTimeout(() => {
      if (syncFailed) return;
      el.classList.add("sync-leaving");
      statusTimer = setTimeout(() => {
        if (!syncFailed) el.hidden = true;
      }, 320);
    }, 1700);
  }
  window.addEventListener("offline", () => syncStatus("unavailable"));
  if (navigator.onLine === false) syncStatus("unavailable");

  function say(message) {
    const el = $("toast");
    clearTimeout(toastTimer);
    el.textContent = message;
    el.hidden = false;
    toastTimer = setTimeout(() => { el.hidden = true; }, 3000);
  }

  function readRoute() {
    const hash = location.hash.slice(1);
    if (hash === "account") return {view:"account"};
    if (hash === "recipes") return {view:"recipes"};
    if (hash === "calendar" || hash.startsWith("calendar/")) {
      if (!visibility.calendar) return {view:"notes"};
      const date = hash.split("/")[1];
      if (validDay(date)) selectedDay = date;
      return { view: "calendar" };
    }
    if (hash === "food" || hash.startsWith("food/")) {
      if (!visibility.food) return {view:"notes"};
      const date = hash.split("/")[1];
      foodDay = validDay(date) ? date : localKey(new Date());
      return { view: "food" };
    }
    if (hash.startsWith("book/")) {
      const book = books.find(b => b.id === hash.slice(5));
      if (book) return { view: "book", book };
    }
    return { view: "notes" };
  }

  function bookFor(id) {
    return books.find(b => b.id === id) || unfiled;
  }

  function newNoteButton() {
    return `<button type="button" class="primary" data-new-note aria-label="Νέα σημείωση">${icon("plus")}<span>Νέα<span class="note-word"> σημείωση</span></span></button>`;
  }

  function covers() {
    return books.map(book => {
      const count = notes.filter(n => n.bookId === book.id).length;
      const total = count === 1 ? "1 σημείωση" : `${count} σημειώσεις`;
      return `<a class="book-cover color-${book.color}" href="#book/${book.id}">
        <div class="book-cover-top">${icon(book.icon, "cover-icon")}<span class="book-open-arrow">${icon("arrow")}</span></div>
        <span class="book-name">${html(book.name)}</span><span class="book-count">${total}</span></a>`;
    }).join("");
  }

  function titleOf(n) {
    if (n.title) return n.title;
    return n.kind === "list" ? "Λίστα" : n.text.split("\n")[0];
  }

  function noteCard(n, calendarEvent = false) {
    const book = bookFor(n.bookId);
    const isList = n.kind === "list";
    const stamp = n.date ? `<span class="stamp">${icon("calendar")}${shortFmt.format(parseDay(n.date))}</span>` : "";
    const preview = n.title ? n.text : n.text.split("\n").slice(1).join("\n").trim();
    let content = preview ? `<p class="excerpt">${html(preview)}</p>` : "";
    if (isList) {
      const total = n.items.length, done = n.items.filter(item => item.done).length;
      const percent = total ? Math.round(done / total * 100) : 0;
      const progress = total ? `<div class="note-progress${done === total ? " complete" : ""}"><div class="note-progress-label"><span>${done === total ? "Ολοκληρώθηκε" : "Πρόοδος λίστας"}</span><strong>${done}/${total}</strong></div><progress max="100" value="${percent}" aria-label="Ολοκληρωμένα στοιχεία: ${done} από ${total}"></progress></div>` : "";
      content = progress + `<ul class="checklist">${n.items.map((item, i) =>
        `<li><label><input type="checkbox" data-check="${n.id}" data-index="${i}" ${item.done ? "checked" : ""}><span>${html(item.label)}</span></label></li>`
      ).join("")}</ul>`;
    }
    const completed=n.completed===true;
    const completion=calendarEvent&&n.date?`<label class="event-completion${completed?" is-complete":""}"><input type="checkbox" data-event-complete="${html(n.id)}" ${completed?"checked":""}><span>${completed?"Ολοκληρώθηκε":"Ολοκλήρωση συμβάντος"}</span></label>`:"";
    return `<article class="note color-${book.color} ${isList ? "note-list-card" : "note-text-card"}${calendarEvent&&completed?" event-completed":""}" data-note-card="${n.id}">
      <div class="note-head"><span class="book-tag">${html(book.name)}</span><div class="note-meta"><span class="note-kind">${icon(isList ? "list" : "text")}${isList ? "Λίστα" : "Κείμενο"}</span>${stamp}</div></div>
      <h3><button type="button" class="open-note" data-edit="${n.id}" aria-label="Επεξεργασία: ${html(titleOf(n))}"><span>${html(titleOf(n))}</span><span class="note-edit-icon">${icon("pencil")}</span></button></h3>${content}${completion}</article>`;
  }

  function noteList(list, emptyMessage, calendarEvent=false) {
    if (list.length) return `<div class="notes-list">${list.map(n=>noteCard(n,calendarEvent)).join("")}</div>`;
    return `<div class="empty">${icon("pages")}<p>${html(emptyMessage)}</p></div>`;
  }

  function neighboringMonth(iso, step) {
    const date = parseDay(iso), day = date.getDate();
    date.setDate(1);
    date.setMonth(date.getMonth() + step);
    const last = new Date(date);
    last.setMonth(last.getMonth() + 1, 0);
    date.setDate(Math.min(day, last.getDate()));
    return localKey(date);
  }

  function pendingMonthEvents(iso, noteEntries){
    const month=iso.slice(0,7);
    return noteEntries.filter(n=>n.date&&n.date.slice(0,7)===month&&n.completed!==true)
      .sort((a,b)=>a.date.localeCompare(b.date)||a.id.localeCompare(b.id));
  }
  function refreshPendingEvents(){
    if(!pendingEventsDay)return;
    const pending=pendingMonthEvents(pendingEventsDay,notes);
    const month=monthFmt.format(parseDay(pendingEventsDay));
    $("pending-events-month").textContent=month+" · "+pending.length+(pending.length===1?" εκκρεμότητα":" εκκρεμότητες");
    const markup=pending.length?`<ul class="pending-events-list">${pending.map(n=>`<li><a class="pending-event-row" href="#calendar/${html(n.date)}" data-pending-event-link><span class="pending-event-date">${html(shortFmt.format(parseDay(n.date)))}</span><strong>${html(titleOf(n))}</strong>${icon("right")}</a></li>`).join("")}</ul>`:
      '<div class="pending-events-empty"><strong>Δεν έχεις εκκρεμή συμβάντα.</strong><p>Όλα τα συμβάντα του μήνα είναι ολοκληρωμένα ή δεν υπάρχουν καταχωρήσεις.</p></div>';
    if(markup!==pendingEventsMarkup){
      $("pending-events-list").innerHTML=markup;
      pendingEventsMarkup=markup;
    }
  }
  function openPendingEvents(day){
    if(!validDay(day)||pendingEventsDialog.open)return;
    pendingEventsDay=day;
    refreshPendingEvents();
    pendingEventsDialog.showModal();
  }
  pendingEventsDialog.addEventListener("click",event=>{
    if(event.target.closest("[data-pending-event-link]"))pendingEventsDialog.close();
  });
  pendingEventsDialog.addEventListener("close",()=>{pendingEventsDay="";});
  function refreshMonthSweets(){
    if(!monthSweetsDay)return;
    const entries=monthSweets(monthSweetsDay,sweets.values());
    $("month-sweets-month").textContent=monthFmt.format(parseDay(monthSweetsDay))+" · "+entries.length+(entries.length===1?" ημέρα":" ημέρες");
    const markup=entries.length?`<ul class="pending-events-list">${entries.map(s=>`<li><a class="pending-event-row" href="#calendar/${html(s.id)}" data-month-sweet-link><span class="pending-event-date">${html(shortFmt.format(parseDay(s.id)))}</span><strong>${html(s.description||"Χωρίς περιγραφή")}</strong>${icon("right")}</a></li>`).join("")}</ul>`:
      '<div class="pending-events-empty"><strong>Δεν έχεις καταγεγραμμένα γλυκά για αυτόν τον μήνα.</strong></div>';
    const list=$("month-sweets-list");
    if(list.dataset.markup!==markup){list.innerHTML=markup;list.dataset.markup=markup;}
  }
  function openMonthSweets(day){
    if(!validDay(day)||monthSweetsDialog.open)return;
    monthSweetsDay=day;refreshMonthSweets();monthSweetsDialog.showModal();
  }
  monthSweetsDialog.addEventListener("click",event=>{if(event.target.closest("[data-month-sweet-link]"))monthSweetsDialog.close();});
  monthSweetsDialog.addEventListener("close",()=>{monthSweetsDay="";});
  function monthSummary(iso, sweetEntries, noteEntries){
    const month=iso.slice(0,7);
    const sweetDays=new Set(monthSweets(iso,sweetEntries).map(s=>s.id)).size;
    const events=noteEntries.filter(n=>n.date&&n.date.slice(0,7)===month);
    return {sweetDays,total:events.length,completed:events.filter(n=>n.completed===true).length};
  }
  function calendarGrid(iso, mini = false) {
    const selected = parseDay(iso);
    const day = new Date(selected);
    day.setDate(1);
    const offset = (day.getDay() + 6) % 7;
    const last = new Date(day);
    last.setMonth(last.getMonth() + 1, 0);
    const cells = Math.ceil((offset + last.getDate()) / 7) * 7;
    day.setDate(1 - offset);
    const today = localKey(new Date());
    const dated = new Map();
    for (const n of notes) {
      if (!n.date) continue;
      if (!dated.has(n.date)) dated.set(n.date, []);
      dated.get(n.date).push(n);
    }
    const foodDates = new Set(visibility.food ? [...foods.map(f=>f.date),...[...sweets.values()].filter(x=>x.ate).map(x=>x.id)] : []);
    const days = [];
    for (let i = 0; i < cells; i++, day.setDate(day.getDate() + 1)) {
      const date = localKey(day);
      if (!validDay(date)) { days.push("<span></span>"); continue; }
      const list = dated.get(date) || [];
      const dots = [...new Set(list.map(n => bookFor(n.bookId).color))].slice(0, 3);
      const isToday = date === today;
      const classes = ["day", day.getMonth() !== selected.getMonth() ? "outside" : "", isToday ? "today" : "", !mini && date === iso ? "selected" : ""].filter(Boolean).join(" ");
      const hasFood = foodDates.has(date), hadSweet=visibility.food&&sweets.get(date)?.ate===true, allDone=list.length>0&&list.every(n=>n.completed===true);
      const label = shortFmt.format(day) + (isToday ? ", σήμερα" : "") + (list.length ? `, ${list.length} ${list.length === 1 ? "σημείωση" : "σημειώσεις"}` : "") + (hasFood ? ", φαγητό" : "") + (hadSweet?", γλυκό":"") + (allDone?", όλα τα συμβάντα ολοκληρώθηκαν":"");
      days.push(`<a class="${classes}" href="#calendar/${date}" aria-label="${label}" ${isToday ? 'aria-current="date"' : ""}>${day.getDate()}${!mini&&allDone?`<span class="calendar-done-mark" aria-hidden="true">${icon("check")}</span>`:""}<span class="dots" aria-hidden="true">${dots.map(c => `<i class="color-${c}"></i>`).join("")}${hasFood ? '<i class="food-dot"></i>' : ""}${!mini&&hadSweet?'<i class="sweet-dot"></i>':""}</span></a>`);
    }
    function arrow(step) {
      const dir = step < 0 ? "left" : "right";
      const target = neighboringMonth(iso, step);
      const label = step < 0 ? "Προηγούμενος μήνας" : "Επόμενος μήνας";
      return validDay(target) ? `<a class="icon-button" href="#calendar/${target}" aria-label="${label}">${icon(dir)}</a>` : "";
    }
    const summary=mini?null:monthSummary(iso,sweets.values(),notes);
    const monthly=summary?`<div class="calendar-month-summary">
      ${visibility.food?`<button type="button" class="calendar-month-stat sweets" data-month-sweets="${iso}" aria-haspopup="dialog" aria-label="Ημέρες με γλυκό ${summary.sweetDays}. Προβολή γλυκών του μήνα"><span>Ημέρες με γλυκό</span><strong>${summary.sweetDays}</strong><small class="calendar-pending-hint">Γλυκά του μήνα ${icon("right")}</small></button>`:""}
      <button type="button" class="calendar-month-stat events" data-pending-events="${iso}" aria-haspopup="dialog" aria-label="Ολοκληρωμένα συμβάντα ${summary.completed} από ${summary.total}. Προβολή ${summary.total-summary.completed} εκκρεμών συμβάντων"><span>Ολοκληρωμένα συμβάντα</span><strong>${summary.completed}<small> / ${summary.total}</small></strong><small class="calendar-pending-hint">${summary.total-summary.completed} ${summary.total-summary.completed===1?"εκκρεμότητα":"εκκρεμότητες"} ${icon("right")}</small></button>
    </div>`:"";
    return `<section class="calendar-panel" aria-label="Μηνιαίο ημερολόγιο">
      <div class="calendar-top"><h2>${monthFmt.format(selected)}</h2><div class="month-buttons">${arrow(-1)}${arrow(1)}</div></div>
      <div class="weekdays" aria-hidden="true">${["Δε", "Τρ", "Τε", "Πε", "Πα", "Σα", "Κυ"].map(d => `<span>${d}</span>`).join("")}</div>
      <div class="days">${days.join("")}</div>${!mini && visibility.food ? '<p class="food-legend"><i></i> Φαγητό <i class="sweet-legend-dot"></i> Γλυκό</p>' : ""}${monthly}</section>`;
  }

  function mealGroups(list){
    const groups=Object.entries(mealTypes).map(([key,title])=>({key,title,entries:list.filter(f=>f.meal===key)}));
    const legacy=list.filter(f=>!validMeal(f.meal));
    if(legacy.length)groups.push({key:"",title:"Χωρίς κατηγορία",entries:legacy});
    return groups;
  }
  function foodEntry(entry){
    const name=html(entry.name);
    const hasPhoto=Boolean(entry.photo && validFoodPhoto(entry.photo));
    const media=hasPhoto
      ? `<span class="meal-entry-media"><img class="meal-entry-photo" src="${html(entry.photo)}" alt="" loading="lazy" decoding="async"></span>`
      : '';
    return `<li class="meal-entry${hasPhoto?" has-photo":""}">
      <button type="button" class="meal-entry-button" data-food-edit="${html(entry.id)}" aria-label="Επεξεργασία: ${name}">
        ${media}<strong class="meal-entry-name">${name}</strong><span class="meal-entry-edit" aria-hidden="true">${icon("pencil")}</span>
      </button>
    </li>`;
  }
  function foodList(day, compact = false) {
    const list = foods.filter(f=>f.date===day);
    const groups=mealGroups(list);
    return `<section class="food-panel">
      <div class="section-head"><h2>${icon("food")} Τι τρώω</h2><button class="text-action" type="button" data-food-add="${day}">${icon("plus")} Προσθήκη</button></div>
      <div class="meal-groups">${groups.map(group=>{
        const entries = group.entries.length
          ? `<ul class="food-list" role="list">${group.entries.map(foodEntry).join("")}</ul>`
          : '<p class="meal-empty">Δεν υπάρχει καταχώρηση.</p>';
        return `<section class="meal-group" data-meal-group="${group.key || "legacy"}">
          <div class="meal-group-head"><div class="meal-heading"><span class="meal-heading-mark" aria-hidden="true"></span><h3 class="meal-group-title">${group.title}</h3>${group.entries.length?`<span class="meal-count" aria-label="${group.entries.length} καταχωρήσεις">${group.entries.length}</span>`:""}</div></div>
          ${entries}
        </section>`;
      }).join("")}</div>
      ${compact ? `<a class="text-action" href="#food/${day}">Άνοιγμα ημερολογίου φαγητού ${icon("arrow")}</a>` : ""}
    </section>`;
  }
  function shiftDay(iso,step) {
    const d=parseDay(iso);d.setDate(d.getDate()+step);return localKey(d);
  }
  function renderFood(today) {
    const before=shiftDay(foodDay,-1), after=shiftDay(foodDay,1);
    return `<div class="page-head food-page-head"><div class="page-title-stack"><h1>Τι τρώω</h1><p>${foodDay===today?"Σήμερα":dayFmt.format(parseDay(foodDay))}</p></div></div>
      <div class="food-layout"><div class="food-date-bar"><a class="icon-button" href="#food/${validDay(before)?before:foodDay}" aria-label="Προηγούμενη ημέρα">${icon("left")}</a>
        <label class="field date-nav-field"><span class="sr-only">Ημερομηνία φαγητού</span><span class="date-control"><input id="food-day" type="date" min="0001-01-01" max="9999-12-31" value="${foodDay}" aria-label="Ημερομηνία φαγητού"><span class="date-control-display" aria-hidden="true">${icon("calendar")}<span data-date-text>${html(displayDate(foodDay))}</span></span></span></label>
        <a class="icon-button" href="#food/${validDay(after)?after:foodDay}" aria-label="Επόμενη ημέρα">${icon("right")}</a></div>
        ${foodDay!==today||visibility.calendar?`<div class="food-links">${foodDay!==today?`<a class="text-action" href="#food/${today}">Σήμερα</a>`:""}${visibility.calendar ? `<a class="text-action food-calendar-link" href="#calendar/${foodDay}">${icon("calendar")} Στο ημερολόγιο</a>` : ""}</div>`:""}
        <div class="food-day-overview">${weightCard(foodDay)}${sweetCard(foodDay, today)}</div>${foodList(foodDay)}${renderWeightStats()}</div>`;
  }


  const kgFmt=new Intl.NumberFormat("el-GR",{minimumFractionDigits:0,maximumFractionDigits:1});
  function sweetCard(day, today) {
    const count=sweetStreak(sweets.values(),today),value=sweets.get(day),disabled=sweetBusy||day>today;
    return `<section class="sweet-day-card" aria-label="Ημερήσια καταγραφή γλυκού">
      <div class="sweet-card-copy" aria-live="polite"><span>Σερί χωρίς γλυκό</span><strong>${count===null?"—":count} <small>${count===1?"μέρα":"μέρες"}</small></strong></div>
      <label class="sweet-check daily-sweet-check"><input type="checkbox" data-sweet-day="${day}" ${value?.ate?"checked":""} ${disabled?"disabled":""}> <span>Έφαγα γλυκό</span></label>
      ${value?.ate?`<button type="button" class="sweet-detail-button" data-sweet-edit="${day}" ${disabled?"disabled":""} aria-label="Επεξεργασία γλυκού"><span>${html(value.description||"Προσθήκη γλυκού")}</span>${icon("pencil")}</button>`:""}
      ${count===null&&day<=today?`<button class="text-action sweet-start" type="button" data-sweet-start="${day}" ${disabled?"disabled":""}>Έναρξη μέτρησης</button>`:""}
    </section>`;
  }
  function openSweetEditor(day){
    if(sweetBusy||sweetDialog.open||!validDay(day)||day>localKey(new Date()))return;
    const value=sweets.get(day);
    sweetEditing={day,version:versions.get("sweet:"+day)??null};
    sweetForm.reset();
    $("sweet-date-label").textContent=shortFmt.format(parseDay(day));
    $("sweet-name").value=value?.description||"";
    formError("sweet-error");
    sweetDialog.showModal();
  }
  sweetDialog.addEventListener("close",()=>{sweetEditing=null;});
  sweetForm.addEventListener("submit",async event=>{
    event.preventDefault();
    if(!sweetEditing||sweetBusy||sweetForm.dataset.saving)return;
    const {day,version}=sweetEditing;
    const description=$("sweet-name").value.trim();
    if(description.length>300){formError("sweet-error","Μέχρι 300 χαρακτήρες.");return;}
    sweetBusy=true;formError("sweet-error");saving(sweetForm,true);
    try{
      await write("sweet",day,{id:day,ate:true,description,updated:Date.now()},version);
      sweetDialog.close();
      say("Το γλυκό καταχωρήθηκε ✓");
    }catch(error){formError("sweet-error",error.message);await loadData().catch(()=>{});}
    finally{sweetBusy=false;saving(sweetForm,false);renderedMarkup="";render();}
  });
  async function saveSweet(day,ate){
    if(sweetBusy||!validDay(day)||day>localKey(new Date()))return;
    const value=sweets.get(day);
    if(value&&value.ate===ate)return;
    const expected=versions.get("sweet:"+day)??null;
    sweetBusy=true;render();
    try{
      await write("sweet",day,{id:day,ate,description:ate?(value?.description||""):"",updated:Date.now()},expected);
    }catch(error){say(error.message);await loadData().catch(()=>{});}
    finally{sweetBusy=false;renderedMarkup="";render();}
  }

  function weightCard(day){
    const value=weights.find(w=>w.date===day);
    return `<section class="weight-day-card"><div class="weight-card-copy"><span>Βάρος ημέρας</span><strong>${value?kgFmt.format(value.kg)+' <small>kg</small>':'— <small>kg</small>'}</strong></div><button type="button" class="weight-edit-button" data-weight-edit="${day}">${value?'Επεξεργασία':'+ Καταγραφή'}</button></section>`;
  }
  function openWeightEditor(day){
    if(!validDay(day))return;
    const value=weights.find(w=>w.date===day);
    weightEditing={day,version:versions.get("weight:"+day)??null,existing:!!value};
    weightForm.reset();
    $("weight-date-label").textContent=shortFmt.format(parseDay(day));
    $("weight-kg").value=value?kgFmt.format(value.kg):"";
    $("delete-weight").hidden=!value;
    formError("weight-error");weightDialog.showModal();
  }
  function parseWeightInput(raw){
    const str=raw.trim().replace(",",".");
    if(!/^\d{1,3}(?:\.\d)?$/.test(str))return null;
    const kg=Number(str);return validWeight(kg)?kg:null;
  }
  weightForm.addEventListener("submit",async event=>{
    event.preventDefault();
    if(!weightEditing||weightForm.dataset.saving)return;
    const kg=parseWeightInput($("weight-kg").value);
    if(kg===null){formError("weight-error","Βάλε έγκυρο βάρος σε kg, με έως ένα δεκαδικό.");return}
    const {day,version}=weightEditing;
    formError("weight-error");saving(weightForm,true);
    try{await write("weight",day,{id:day,date:day,kg,updated:Date.now()},version);weightDialog.close();render();say("Το βάρος αποθηκεύτηκε στη συσκευή ✓")}
    catch(error){formError("weight-error",error.message)}
    finally{saving(weightForm,false)}
  });
  $("delete-weight").addEventListener("click",async()=>{
    if(!weightEditing?.existing||weightForm.dataset.saving||!window.confirm("Να διαγραφεί το βάρος της ημέρας;"))return;
    const {day,version}=weightEditing;
    formError("weight-error");saving(weightForm,true);
    try{await write("weight",day,null,version);weightDialog.close();render();say("Η μέτρηση διαγράφηκε.")}
    catch(error){formError("weight-error",error.message)}
    finally{saving(weightForm,false)}
  });
  function weightSeries(entries,range,today){
    const limit=range==="all"?null:shiftDay(today,1-Number(range));
    return entries.filter(w=>!limit||(w.date>=limit&&w.date<=today)).sort((a,b)=>a.date.localeCompare(b.date));
  }
  function weightChart(rows){
    if(!rows.length)return '<p class="weight-empty">Δεν υπάρχουν μετρήσεις για αυτό το διάστημα.</p>';
    const W=360,H=190,L=46,R=13,T=16,B=36,values=rows.map(w=>w.kg);
    const min=Math.min(...values),max=Math.max(...values),pad=Math.max(.5,(max-min)*.12),lo=min-pad,hi=max+pad;
    const dates=rows.map(w=>Date.parse(w.date)),start=dates[0],end=dates.at(-1),span=end-start;
    const x=i=>span?L+(dates[i]-start)/span*(W-L-R):(L+W-R)/2;
    const y=v=>T+(hi-v)/(hi-lo)*(H-T-B);
    const line=rows.map((w,i)=>x(i).toFixed(2)+","+y(w.kg).toFixed(2)).join(" ");
    const ticks=Array.from({length:5},(_,i)=>hi-(hi-lo)*i/4);
    const labels=ticks.map(v=>`<line x1="${L}" y1="${y(v)}" x2="${W-R}" y2="${y(v)}" class="weight-grid-line"/><text x="${L-6}" y="${y(v)+4}" text-anchor="end">${kgFmt.format(v)}</text>`).join("");
    const pts=rows.map((w,i)=>`<circle cx="${x(i)}" cy="${y(w.kg)}" r="${rows.length>90?1.5:3}" class="weight-point"><title>${w.date}: ${kgFmt.format(w.kg)} kg</title></circle>`).join("");
    const dateLabel=w=>w.date.slice(8,10)+"/"+w.date.slice(5,7)+"/"+w.date.slice(2,4);
    const datesMarkup=rows.length===1?`<text x="${x(0)}" y="${H-12}" text-anchor="middle">${dateLabel(rows[0])}</text>`:`<text x="${L}" y="${H-12}">${dateLabel(rows[0])}</text><text x="${W-R}" y="${H-12}" text-anchor="end">${dateLabel(rows.at(-1))}</text>`;
    return `<svg class="weight-chart" viewBox="0 0 ${W} ${H}" role="img" aria-label="Γράφημα βάρους σε κιλά από ${rows[0].date} έως ${rows.at(-1).date}">${labels}<polyline points="${line}" class="weight-trend-line"/>${pts}${datesMarkup}</svg>`;
  }
  function animateWeightChart(){
    if(reducedMotion())return;
    const line=main.querySelector(".weight-trend-line"),chart=main.querySelector(".weight-chart");
    if(!line||!chart)return;
    chart.animate?.([{opacity:.55,transform:"translateY(4px)"},{opacity:1,transform:"translateY(0)"}],{duration:240,easing:"ease-out"});
    try{const length=line.getTotalLength();if(length>0&&Number.isFinite(length))line.animate?.([{strokeDasharray:length+" "+length,strokeDashoffset:length},{strokeDasharray:length+" "+length,strokeDashoffset:0}],{duration:460,easing:"cubic-bezier(.2,.8,.2,1)"});}catch{}
  }
  function renderWeightStats(){
    if(!weightStatsOpen)return '<section class="account-panel weight-stats-panel"><button type="button" data-weight-stats class="weight-stats-toggle" aria-expanded="false"><span>Στατιστικά βάρους<small>Γράφημα και ιστορικό μετρήσεων</small></span><span aria-hidden="true">⌄</span></button></section>';
    const rows=weightSeries(weights,weightRange,localKey(new Date())),latest=rows.at(-1),first=rows[0],delta=latest&&first?Math.round((latest.kg-first.kg)*10)/10:null;
    return `<section class="account-panel weight-stats-panel"><button type="button" data-weight-stats class="weight-stats-toggle" aria-expanded="true"><span>Στατιστικά βάρους<small>Γράφημα και ιστορικό μετρήσεων</small></span><span aria-hidden="true">⌃</span></button>
      <div class="weight-ranges" aria-label="Διάστημα">${[["30","30 ημέρες"],["90","90 ημέρες"],["all","Όλα"]].map(([key,label])=>`<button type="button" data-weight-range="${key}" aria-pressed="${weightRange===key}">${label}</button>`).join("")}</div>
      <div class="weight-summary"><div><small>Τελευταία μέτρηση</small><strong>${latest?kgFmt.format(latest.kg)+" kg":"—"}</strong></div><div><small>Μεταβολή διαστήματος</small><strong>${delta===null||rows.length<2?"—":(delta>0?"+":"")+kgFmt.format(delta)+" kg"}</strong></div><div><small>Μετρήσεις</small><strong>${rows.length}</strong></div></div>
      ${weightChart(rows)}
      ${rows.length?`<details class="weight-history"><summary>Ιστορικό μετρήσεων (${rows.length})</summary><div>${rows.slice().reverse().map(w=>`<button type="button" data-weight-edit="${w.date}"><span>${shortFmt.format(parseDay(w.date))}</span><strong>${kgFmt.format(w.kg)} kg</strong><small>Αλλαγή</small></button>`).join("")}</div></details>`:""}
    </section>`;
  }

  function photoBytes(value) {
    if (!value) return 0;
    const encoded=value.slice(23);
    return encoded.length*3/4-(encoded.endsWith("==")?2:encoded.endsWith("=")?1:0);
  }
  function showFoodPhoto() {
    const present=!!foodPhoto;
    $("food-photo-preview").hidden=!present;
    if(present){$("food-photo-image").src=foodPhoto;$("food-photo-size").textContent=(photoBytes(foodPhoto)/1024).toFixed(1)+" KB";}
    else{$("food-photo-image").removeAttribute("src");$("food-photo-size").textContent="";}
  }
  function foodPhotoLoading(busy) {
    foodPhotoBusy=busy;
    for(const id of ["food-camera-button","food-gallery-button","food-photo-remove"])$(id).disabled=busy;
    if(!foodForm.dataset.saving)foodForm.querySelector('button[type="submit"]').disabled=busy;
  }
  async function compressFoodPhoto(file) {
    if(!file || file.size>30*1024*1024)throw new Error("Διάλεξε φωτογραφία έως 30 MB.");
    const url=URL.createObjectURL(file),img=new Image();
    try {
      await new Promise((resolve,reject)=>{img.onload=resolve;img.onerror=()=>reject(new Error("Δεν διαβάζεται η φωτογραφία. Δοκίμασε JPG ή PNG."));img.src=url;});
      if(!img.naturalWidth||!img.naturalHeight)throw new Error("Μη έγκυρη φωτογραφία.");
      const canvas=document.createElement("canvas"),ctx=canvas.getContext("2d",{alpha:false});
      if(!ctx)throw new Error("Δεν υποστηρίζεται η συμπίεση φωτογραφίας.");
      for(const size of [240,200,160,120,96,64]){
        const scale=Math.min(1,size/Math.max(img.naturalWidth,img.naturalHeight));
        canvas.width=Math.max(1,Math.round(img.naturalWidth*scale));
        canvas.height=Math.max(1,Math.round(img.naturalHeight*scale));
        ctx.fillStyle="#fff";ctx.fillRect(0,0,canvas.width,canvas.height);ctx.drawImage(img,0,0,canvas.width,canvas.height);
        for(const quality of [.28,.19,.12,.08]){
          const encoded=canvas.toDataURL("image/jpeg",quality);
          if(validFoodPhoto(encoded)&&photoBytes(encoded)<=FOOD_PHOTO_MAX_BYTES)return encoded;
        }
      }
      throw new Error("Δεν ήταν δυνατή η συμπίεση της φωτογραφίας.");
    }finally{URL.revokeObjectURL(url);}
  }
  async function selectFoodPhoto(event) {
    const input=event.currentTarget,file=input.files?.[0];input.value="";
    if(!file||foodForm.dataset.saving||!foodDialog.open)return;
    const ticket=++foodPhotoTicket;
    foodPhotoLoading(true);$("food-photo-status").textContent="Συμπίεση φωτογραφίας…";
    try{
      const photo=await compressFoodPhoto(file);
      if(ticket!==foodPhotoTicket||!foodDialog.open)return;
      foodPhoto=photo;showFoodPhoto();$("food-photo-status").textContent="";
    }catch(error){if(ticket===foodPhotoTicket&&foodDialog.open)$("food-photo-status").textContent=error.message||"Η φωτογραφία δεν φορτώθηκε.";}
    finally{if(ticket===foodPhotoTicket)foodPhotoLoading(false);}
  }
  $("food-camera-button").onclick=()=>{if(!foodPhotoBusy&&!foodForm.dataset.saving)$("food-camera").click();};
  $("food-gallery-button").onclick=()=>{if(!foodPhotoBusy&&!foodForm.dataset.saving)$("food-gallery").click();};
  $("food-camera").addEventListener("change",selectFoodPhoto);
  $("food-gallery").addEventListener("change",selectFoodPhoto);
  $("food-photo-remove").onclick=()=>{if(foodForm.dataset.saving)return;foodPhotoTicket++;foodPhoto=null;foodPhotoLoading(false);showFoodPhoto();$("food-photo-status").textContent="";};
  foodDialog.addEventListener("close",()=>{if(foodDialog.open)return;foodPhotoTicket++;foodPhotoLoading(false);foodPhoto=null;showFoodPhoto();});

  function openFoodEditor(day,id,meal="") {
    if (!visibility.food || !foodDialog || !foodForm) return;
    const existing=id ? foods.find(f=>f.id===id) : null;
    if(id&&!existing)return;
    foodEditing=existing ? {id,version:versions.get("food:"+id),created:existing.created,calories:existing.calories??null} : null;
    foodForm.reset();
    foodPhotoTicket++;foodPhoto=existing?.photo&&validFoodPhoto(existing.photo)?existing.photo:null;foodPhotoLoading(false);showFoodPhoto();$("food-photo-status").textContent="";
    $("food-heading").textContent=existing?"Επεξεργασία φαγητού":"Νέα καταχώρηση φαγητού";
    $("food-meal").value=validMeal(existing?.meal)?existing.meal:validMeal(meal)?meal:"";
    $("food-name").value=existing?.name??"";
    $("food-date").value=existing?.date??day;
    updateDateDisplay($("food-date"));
    $("delete-food").hidden=!existing;
    formError("food-error");foodDialog.showModal();
  }
  foodForm?.addEventListener("submit",async event=>{
    event.preventDefault();
    if(foodForm.dataset.saving||foodPhotoBusy)return;
    const name=$("food-name").value.trim(),day=$("food-date").value;
    const meal=$("food-meal").value;
    if(!name||!validMeal(meal)||!validDay(day)){
      formError("food-error","Συμπλήρωσε κατηγορία, φαγητό και έγκυρη ημερομηνία.");return;
    }
    formError("food-error"); saving(foodForm,true);
    try{
      const id=foodEditing?.id??makeId(),now=Date.now();
      await write("food",id,{id,name,meal,date:day,calories:foodEditing?.calories??null,created:foodEditing?.created??now,updated:now,...(foodPhoto?{photo:foodPhoto}:{})},foodEditing?.version??null);
      foodDialog.close();
      location.hash=(route.view==="calendar"?"calendar/":"food/")+day;
      render();say("Η καταχώρηση αποθηκεύτηκε στη συσκευή ✓");
    }catch(error){formError("food-error",error.message);}
    finally{saving(foodForm,false);}
  });
  $("delete-food")?.addEventListener("click",async()=>{
    if(!foodEditing||foodForm.dataset.saving||foodPhotoBusy||!window.confirm("Να διαγραφεί αυτή η καταχώρηση φαγητού;"))return;
    formError("food-error"); saving(foodForm,true);
    try{await write("food",foodEditing.id,null,foodEditing.version);foodDialog.close();render();say("Η καταχώρηση διαγράφηκε.");}
    catch(error){formError("food-error",error.message);}
    finally{saving(foodForm,false);}
  });

  let renderedView = "", renderedTab = -1, renderedMarkup = "";
  let pageMotion, tabMotion, sectionMotions=[], renderedDayKey="";
  function cancelSectionMotions(){for(const motion of sectionMotions)motion.cancel();sectionMotions=[];}
  function animateSections(selector,limit=10,step=32){
    if(reducedMotion())return;
    cancelSectionMotions();
    const nodes=[...main.querySelectorAll(selector)].slice(0,limit);
    for(const [index,node] of nodes.entries()){
      if(typeof node.animate!=="function")continue;
      sectionMotions.push(node.animate([{opacity:.25,transform:"translate3d(0,15px,0) scale(.975)"},{opacity:1,transform:"translate3d(0,0,0) scale(1)"}],{duration:380,delay:Math.min(index*step,200),easing:"cubic-bezier(.16,1,.3,1)",fill:"backwards"}));
    }
  }
  function animateMealEntries(){
    if (reducedMotion()) return;
    const entries = [...main.querySelectorAll(".meal-entry")].slice(0, 8);
    for (const [index, entry] of entries.entries()) {
      if (typeof entry.animate !== "function") continue;
      sectionMotions.push(entry.animate([
        {opacity:.68, transform:"translateY(5px)"},
        {opacity:1, transform:"translateY(0)"}
      ], {duration:260, delay:index * 22, easing:"cubic-bezier(.16,1,.3,1)", fill:"backwards"}));
    }
  }
  const reducedMotion = () => window.matchMedia?.("(prefers-reduced-motion: reduce)")?.matches === true;
  function animateNavigation(viewKey, tabIndex, dayKey="") {
    const nav = $("glass-nav") || document.querySelector(".main-nav");
    const previousTab = renderedTab;
    if (nav) {nav.dataset.tab = String(tabIndex); nav.style.setProperty("--glass-index", String(Math.max(0,tabIndex))); nav.dataset.active = String(tabIndex >= 0); }
    if (renderedView !== viewKey) {
      pageMotion?.cancel();cancelSectionMotions();
      if (!reducedMotion() && typeof main.animate === "function") {
        const direction = previousTab < 0 || previousTab === tabIndex ? 0 : Math.sign(tabIndex-previousTab);
        pageMotion = main.animate([
          { opacity: .5, transform: "translate3d("+(direction*12)+"px,7px,0)" },
          { opacity: 1, transform: "translate3d(0,0,0)" }
        ],{ duration: 340, easing: "cubic-bezier(.16,1,.3,1)" });
      }
      animateSections(".book-cover,.note,.calendar-panel,.food-date-bar,.food-day-overview,.weight-stats-panel,.account-profile,.account-panel,.recipe-card",10,32);
      if (dayKey) animateMealEntries();
      renderedView = viewKey;
    } else if(dayKey && renderedDayKey!==dayKey){
      animateSections(".food-day-overview,.calendar-layout>section:not(.calendar-panel)",6,30);
      animateMealEntries();
    }
    renderedDayKey=dayKey;
    if (previousTab >= 0 && previousTab !== tabIndex) {
      tabMotion?.cancel();
      const svg = nav?.querySelector('[aria-current="page"] svg');
      if (!reducedMotion() && typeof svg?.animate === "function") {
        tabMotion = svg.animate([
          { transform: "scale(.86) translateY(1px)" },
          { transform: "scale(1.23) translateY(-3px)", offset:.55 },
          { transform: "scale(1) translateY(0)" }
        ],{duration:450,easing:"cubic-bezier(.2,.7,.25,1)"});
      }
    }
    renderedTab = tabIndex;
  }

  function renderRecipes(){
    const section=(title,value)=>value?`<section class="recipe-section"><h3>${title}</h3><p>${html(value)}</p></section>`:"";
    return `<div class="page-head"><div class="page-title-stack"><h1>Συνταγές</h1><p>${recipes.length} ${recipes.length===1?"συνταγή":"συνταγές"}</p></div><button type="button" class="primary" data-new-recipe>${icon("plus")} Νέα συνταγή</button></div>
      <div class="recipe-grid">${recipes.length?recipes.map(r=>`<article class="recipe-card"><div class="recipe-head"><h2>${html(r.title)}</h2><button type="button" class="icon-button" data-recipe-edit="${html(r.id)}" aria-label="Επεξεργασία: ${html(r.title)}">${icon("pencil")}</button></div><details><summary>Προβολή συνταγής</summary>${section("Υλικά",r.ingredients)}${section("Εκτέλεση",r.instructions)}${section("Σημειώσεις",r.notes)}</details></article>`).join(""):'<div class="pending-events-empty"><strong>Δεν έχεις προσθέσει συνταγές ακόμα.</strong><p>Πάτησε «Νέα συνταγή» για να ξεκινήσεις.</p></div>'}</div>`;
  }
  function openRecipeEditor(id){
    if(recipeDialog.open)return;
    const r=id?recipes.find(x=>x.id===id):null;
    if(id&&!r)return;
    recipeEditing=r?{record:r,version:versions.get("recipe:"+id)}:null;
    recipeForm.reset();
    $("recipe-heading").textContent=r?"Επεξεργασία συνταγής":"Νέα συνταγή";
    for(const key of ["title","ingredients","instructions","notes"])$("recipe-"+key).value=r?.[key]??"";
    $("delete-recipe").hidden=!r;
    formError("recipe-error");recipeDialog.showModal();
  }
  recipeForm.addEventListener("submit",async event=>{
    event.preventDefault();
    if(recipeForm.dataset.saving)return;
    const title=$("recipe-title").value.trim();
    if(!title){formError("recipe-error","Γράψε το όνομα της συνταγής.");return;}
    const now=Date.now(),id=recipeEditing?.record.id??makeId();
    const record={id,title,ingredients:$("recipe-ingredients").value.trim(),instructions:$("recipe-instructions").value.trim(),notes:$("recipe-notes").value.trim(),created:recipeEditing?.record.created??now,updated:now};
    formError("recipe-error");saving(recipeForm,true);
    try{await write("recipe",id,record,recipeEditing?.version??null);}
    catch(error){formError("recipe-error",error.message);return;}
    finally{saving(recipeForm,false);}
    recipeDialog.close();render();say("Η συνταγή αποθηκεύτηκε στη συσκευή ✓");
  });
  $("delete-recipe").addEventListener("click",async()=>{
    if(!recipeEditing||recipeForm.dataset.saving||!window.confirm("Να διαγραφεί η συνταγή;"))return;
    formError("recipe-error");saving(recipeForm,true);
    try{await write("recipe",recipeEditing.record.id,null,recipeEditing.version);}
    catch(error){formError("recipe-error",error.message);return;}
    finally{saving(recipeForm,false);}
    recipeDialog.close();render();say("Η συνταγή διαγράφηκε.");
  });
  function renderAccount() {
    const toggle = (key,title,description,symbol,disabled=false) => `<label class="account-toggle-row${disabled ? " is-disabled" : ""}"><span class="account-row-icon">${icon(symbol)}</span><span class="account-row-copy"><strong>${title}</strong><small>${description}</small></span><input type="checkbox" class="account-switch" data-visibility="${key}" ${visibility[key]?"checked":""} ${disabled||preferenceBusy?"disabled":""} aria-label="${title}"></label>`;
    return `<div class="page-head account-page-head"><h1>Account</h1><a class="back-link" href="#notes">${icon("back")} Επιστροφή</a></div>
      <div class="account-layout">
        <section class="account-profile"><div class="account-avatar">${html(username.charAt(0).toUpperCase())}</div><div><h2>${html(username)}</h2><p>Προσωπικός λογαριασμός</p></div></section>
        <section class="account-panel"><div class="account-panel-heading"><h2>Εμφάνιση εφαρμογής</h2><p>Διάλεξε τι θέλεις να φαίνεται.</p></div>
          ${toggle("calendar","Ημερολόγιο","Καρτέλα ημερολογίου","calendar")}
          ${toggle("food","Τι τρώω","Καρτέλα και ενδείξεις φαγητού","food")}
          ${toggle("miniCalendar","Μικρό ημερολόγιο","Στην αρχική των σημειώσεων","calendar",!visibility.calendar)}
          <p class="account-hint">${icon("check")} Οι εγγραφές σου διατηρούνται όταν κρύβεις μια ενότητα. Οι ρυθμίσεις συγχρονίζονται στον λογαριασμό σου.</p>
        </section>
        <section class="account-panel account-stats"><div><strong>${books.length}</strong><small>Τετράδια</small></div><div><strong>${notes.length}</strong><small>Σημειώσεις</small></div>${visibility.food?`<div><strong>${foods.length}</strong><small>Γεύματα</small></div>`:""}</section>
        <button type="button" class="account-logout" data-account-logout>${icon("logout")} Αποσύνδεση</button>
      </div>`;
  }

  function render() {
    route = readRoute();
    const today = localKey(new Date());
    const todayUrl = "#calendar/" + today;
    $("today-shortcut").href = todayUrl;
    $("today-shortcut").lastElementChild.textContent = headerFmt.format(parseDay(today));
    $("today-shortcut").setAttribute("aria-label", "Σήμερα, " + shortFmt.format(parseDay(today)));
    const tabs = ["notes", ...(visibility.calendar?["calendar"]:[]), ...(visibility.food?["food"]:[]), "recipes"];
    const activeTab = route.view === "book" ? "notes" : route.view;
    $("today-shortcut").hidden = !visibility.calendar;
    if(accountLink){if(route.view==="account")accountLink.setAttribute("aria-current","page");else accountLink.removeAttribute("aria-current");}
    const nav = $("glass-nav");
    if(nav){nav.dataset.count=String(tabs.length);nav.style.setProperty("--glass-count",String(tabs.length));}
    for (const tab of ["notes", "calendar", "food", "recipes"]) {
      const active = tab === (route.view === "book" ? "notes" : route.view);
      const link = $("nav-" + tab);
      if (!link) continue;
      link.hidden = !tabs.includes(tab);
      if (active) link.setAttribute("aria-current", "page");
      else link.removeAttribute("aria-current");
    }
    let page;
    if (route.view === "account") {
      page = renderAccount();
    } else if (route.view === "calendar") {
      const dated = notes.filter(n => n.date === selectedDay);
      page = `<div class="page-head"><h1>Ημερολόγιο</h1>${newNoteButton()}</div>
        <div class="calendar-layout">${calendarGrid(selectedDay)}
        <section><div class="section-head"><h2 class="selected-day-title">${dayFmt.format(parseDay(selectedDay))}</h2><a href="${todayUrl}" class="today-link">Σήμερα</a></div>
        ${noteList(dated, "Δεν έχεις συμβάντα για αυτή τη μέρα.", true)}
        ${visibility.food ? sweetCard(selectedDay,today)+foodList(selectedDay,true) : ""}</section></div>`;
    } else if (route.view === "food") {
      page = renderFood(today);
    } else if (route.view === "recipes") {
      page = renderRecipes();
    } else if (route.view === "book") {
      const b = route.book;
      page = `<section class="book-view"><div class="book-actions"><a href="#notes" class="back-link">${icon("back")}Όλα τα τετράδια</a>
        <button type="button" class="delete-button" data-delete-book>${icon("trash")}Διαγραφή τετραδίου</button></div>
        <div class="page-head"><div class="book-heading color-${b.color}">${icon(b.icon)}<h1>${html(b.name)}</h1></div>${newNoteButton()}</div>
        ${noteList(notes.filter(n => n.bookId === b.id), "Δεν έχεις γράψει ακόμα σε αυτό το τετράδιο.")}</section>`;
    } else {
      page = `<div class="page-head"><div class="page-title-stack"><h1>Σημειώσεις</h1><p>${dayFmt.format(parseDay(today))}</p></div>${newNoteButton()}</div>
        <section><div class="section-head"><h2>Τα τετράδιά μου</h2><button class="text-action" type="button" data-new-book>${icon("plus")}Τετράδιο</button></div>
        <div class="book-grid">${covers()}</div></section>
        <div class="home-lower${visibility.calendar&&visibility.miniCalendar?"":" no-mini-calendar"}"><section><div class="section-head"><h2>Πρόσφατες σημειώσεις</h2></div>${noteList(notes, "Οι σημειώσεις σου θα εμφανίζονται εδώ.")}</section>
        ${visibility.calendar&&visibility.miniCalendar ? `<aside class="mini-calendar"><div class="section-head"><h2>Ημερολόγιο</h2><a href="${todayUrl}" class="text-action" aria-label="Άνοιγμα ημερολογίου">${icon("arrow")}</a></div>${calendarGrid(today, true)}</aside>` : ""}</div>`;
    }
    const markup = (storageMessage ? `<p class="storage-error" role="alert">${html(storageMessage)}</p>` : "") + page;
    // Avoid replacing controls or replaying effects when a poll has no visual changes.
    if (renderedMarkup !== markup) {
      cancelSectionMotions();
      main.innerHTML = markup;
      renderedMarkup = markup;
    }
    if(pendingEventsDialog.open)refreshPendingEvents();
    if(monthSweetsDialog.open)refreshMonthSweets();
    document.title = (route.view === "book" ? route.book.name : route.view === "calendar" ? "Ημερολόγιο" : route.view === "food" ? "Τι τρώω" : route.view === "account" ? "Account" : route.view === "recipes" ? "Συνταγές" : "Σημειώσεις") + " · Planner";
    const viewKey = route.view === "book" ? "book:"+route.book.id : route.view;
    animateNavigation(viewKey, tabs.indexOf(activeTab),route.view==="food"?foodDay:route.view==="calendar"?selectedDay:"");
  }

  function formError(id, message = "") {
    const el = $(id);
    el.textContent = message;
    el.hidden = !message;
  }

  function updateBodyLabel() {
    const list = noteForm.elements.kind.value === "list";
    $("body-label").textContent = list ? "Στοιχεία λίστας · ένα ανά γραμμή" : "Σημείωση";
    $("note-body").placeholder = list ? "Ένα στοιχείο σε κάθε γραμμή…" : "Γράψε εδώ…";
  }

  function openEditor(id) {
    const n = id ? notes.find(note => note.id === id) : null;
    if (id && !n) { reload(); return; }
    const bookId = bookFor(n?.bookId ?? route.book?.id ?? "personal").id;
    editing = n ? { note: n, original: versions.get("note:" + id) } : null;
    kindChosen = !!n;
    noteForm.reset();
    $("note-heading").textContent = n ? "Επεξεργασία σημείωσης" : "Νέα σημείωση";
    $("note-book").replaceChildren(...[...books, unfiled].map(b => new Option(b.name, b.id)));
    $("note-book").value = bookId;
    noteForm.elements.kind.value = n?.kind ?? (bookId === "shopping" ? "list" : "text");
    updateBodyLabel();
    $("note-title").value = n?.title ?? "";
    $("note-body").value = n?.kind === "list" ? n.items.map(item => item.label).join("\n") : n?.text ?? "";
    $("note-date").value = n?.date ?? (route.view === "calendar" ? selectedDay : "");
    updateDateDisplay($("note-date"));
    $("delete-note").hidden = !n;
    formError("note-error");
    noteDialog.showModal();
    // Let the user open the soft keyboard when ready.
  }

  function checklistItems(body, oldItems) {
    // Preserve checkmarks when an existing list is edited, including repeated labels.
    const matching = new Map();
    for (const item of oldItems) {
      if (!matching.has(item.label)) matching.set(item.label, []);
      matching.get(item.label).push(item.done);
    }
    return body.split(/\r?\n/).map(line => line.trim()).filter(Boolean)
      .map(label => ({ label, done: matching.get(label)?.shift() ?? false }));
  }

  noteForm.addEventListener("submit", async event => {
    event.preventDefault();
    const title = $("note-title").value.trim();
    const body = $("note-body").value.trim();
    const kind = noteForm.elements.kind.value;
    const date = $("note-date").value;
    if (!title && !body) {
      formError("note-error", "Γράψε έναν τίτλο ή λίγα λόγια για τη σημείωσή σου.");
      $("note-body").focus(); return;
    }
    if (date && !validDay(date)) {
      formError("note-error", "Διάλεξε μια έγκυρη ημερομηνία."); return;
    }
    if (noteForm.dataset.saving) return;
    formError("note-error"); saving(noteForm,true);
    try {
      const id = editing?.note.id ?? makeId();
      const next = {
        id, title, kind, date, bookId: $("note-book").value, text: kind === "text" ? body : "",
        items: kind === "list" ? checklistItems(body, editing?.note.items ?? []) : [], completed: Boolean(date && editing?.note.completed), updated: Date.now()
      };
      await write("note", id, next, editing?.original ?? null);
    } catch (error) { formError("note-error", error.message); return; }
    finally { saving(noteForm,false); }
    noteDialog.close();
    render();
    say("Η σημείωση αποθηκεύτηκε στη συσκευή ✓");
  });

  $("delete-note").addEventListener("click", async () => {
    if (!editing || noteForm.dataset.saving || !window.confirm("Να διαγραφεί η σημείωση «" + titleOf(editing.note) + "»;")) return;
    saving(noteForm,true);
    try { await write("note", editing.note.id, null, editing.original); }
    catch (error) { formError("note-error", error.message); return; }
    finally { saving(noteForm,false); }
    noteDialog.close();
    render();
    say("Η σημείωση διαγράφηκε.");
  });

  noteForm.addEventListener("change", event => {
    if (event.target.name === "kind") { kindChosen = true; updateBodyLabel(); }
    if (event.target.id === "note-book" && !kindChosen && !$("note-body").value.trim()) {
      noteForm.elements.kind.value = event.target.value === "shopping" ? "list" : "text";
      updateBodyLabel();
    }
  });

  $("color-options").innerHTML = Object.entries(colors).map(([key, name], i) =>
    `<label class="swatch color-${key}" title="${name}"><input type="radio" name="color" value="${key}" aria-label="${name}" ${i === 0 ? "checked" : ""}><span>${icon("check")}</span></label>`
  ).join("");

  bookForm.addEventListener("submit", async event => {
    event.preventDefault();
    const name = $("book-name").value.trim();
    if (!name || books.some(b => b.name.localeCompare(name, "el", { sensitivity: "base" }) === 0)) {
      formError("book-error", name ? "Υπάρχει ήδη τετράδιο με αυτό το όνομα." : "Δώσε όνομα στο τετράδιο."); return;
    }
    if (bookForm.dataset.saving) return;
    formError("book-error"); saving(bookForm,true);
    try {
      const id = makeId();
      await write("book", id, { id, name, color: bookForm.elements.color.value, created: Date.now() }, null);
      bookDialog.close();
      location.hash = "book/" + id;
      say("Το τετράδιο δημιουργήθηκε στη συσκευή ✓");
    } catch (error) { formError("book-error", error.message); }
    finally { saving(bookForm,false); }
  });

  async function deleteBook() {
    if (route.view !== "book") return;
    const book = route.book;
    const hasNotes = notes.some(note => note.bookId === book.id);
    const message = "Να διαγραφεί το τετράδιο «" + book.name + "»;" +
      (hasNotes ? " Οι σημειώσεις του θα μείνουν στις Πρόσφατες ως «Χωρίς τετράδιο»." : "");
    if (!window.confirm(message)) return;
    try {
      await write("book", book.id, null, versions.get("book:" + book.id));
      location.hash = "notes";
      render();
      say("Το τετράδιο διαγράφηκε.");
    } catch (error) { say(error.message); }
  }

  main.addEventListener("click", event => {
    const button = event.target.closest("button");
    if (!button) return;
    if (button.hasAttribute("data-account-logout")) { signOut(); location.reload(); }
    else if (button.dataset.pendingEvents) openPendingEvents(button.dataset.pendingEvents);
    else if (button.dataset.monthSweets) openMonthSweets(button.dataset.monthSweets);
    else if (button.hasAttribute("data-new-recipe")) openRecipeEditor();
    else if (button.dataset.recipeEdit) openRecipeEditor(button.dataset.recipeEdit);
    else if (button.dataset.weightEdit) openWeightEditor(button.dataset.weightEdit);
    else if (button.hasAttribute("data-weight-stats")) {weightStatsOpen=!weightStatsOpen;render();if(weightStatsOpen)animateWeightChart();main.querySelector("[data-weight-stats]")?.focus({preventScroll:true});}
    else if (["30","90","all"].includes(button.dataset.weightRange)) {weightRange=button.dataset.weightRange;render();animateWeightChart();main.querySelector(`[data-weight-range="${weightRange}"]`)?.focus({preventScroll:true});}
    else if (button.dataset.sweetEdit) openSweetEditor(button.dataset.sweetEdit);
    else if (button.dataset.sweetStart) saveSweet(button.dataset.sweetStart,false);
    else if (button.dataset.foodAdd) openFoodEditor(button.dataset.foodAdd,undefined,button.dataset.foodMeal||"");
    else if (button.dataset.foodEdit) openFoodEditor("",button.dataset.foodEdit);
    else if (button.hasAttribute("data-new-note")) openEditor();
    else if (button.dataset.edit) openEditor(button.dataset.edit);
    else if (button.hasAttribute("data-delete-book")) deleteBook();
    else if (button.hasAttribute("data-new-book")) {
      bookForm.reset(); formError("book-error"); bookDialog.showModal();
    }
  });

  main.addEventListener("change", async event => {
    const box = event.target;
    if (box.matches("[data-sweet-day]")) {
      const day=box.dataset.sweetDay;
      if(box.checked){
        // Commit the checkbox and description together; cancel leaves it unchanged.
        box.checked=Boolean(sweets.get(day)?.ate);
        openSweetEditor(day);
      }else await saveSweet(day,false);
      return;
    }
    if (box.matches("[data-visibility]")) {
      const key=box.dataset.visibility;
      if(preferenceBusy||!["calendar","food","miniCalendar"].includes(key))return;
      const next={...visibility,[key]:box.checked};
      preferenceBusy=true; render();
      try { await write("pref","visibility",next,versions.get("pref:visibility")??null); say("Η εμφάνιση ενημερώθηκε."); }
      catch(error) { say(error.message); await loadData(); }
      finally {preferenceBusy=false;renderedMarkup="";render(); main.querySelector(`[data-visibility="${key}"]`)?.focus({preventScroll:true});}
      return;
    }
    if (box.id==="food-day") { if(validDay(box.value))location.hash="food/"+box.value; return; }
    if(box.matches("[data-event-complete]")){
      const n=notes.find(note=>note.id===box.dataset.eventComplete&&note.date);
      if(!n)return;
      const completed=box.checked;
      box.disabled=true;
      try{await write("note",n.id,{...n,completed,updated:Date.now()},versions.get("note:"+n.id)??null);}
      catch(error){say(error.message);await loadData().catch(()=>{});}
      finally{renderedMarkup="";render();[...main.querySelectorAll("[data-event-complete]")].find(el=>el.dataset.eventComplete===n.id)?.focus({preventScroll:true});}
      return;
    }
    if (!box.matches("[data-check]")) return;
    const n = notes.find(note => note.id === box.dataset.check);
    const index = Number(box.dataset.index);
    if (!n || !n.items[index]) return;
    const items = n.items.map((item, i) => i === index ? { ...item, done: box.checked } : item);
    try { await write("note", n.id, { ...n, items, updated: Date.now() }, versions.get("note:" + n.id)); }
    catch (error) { say(error.message); await loadData(); renderedMarkup = ""; }
    render();
    if (!reducedMotion()) {
      const card = main.querySelector(`[data-note-card="${n.id}"]`);
      card?.querySelector(".note-progress")?.animate?.([{opacity:.65,transform:"translateY(2px)"},{opacity:1,transform:"translateY(0)"}],{duration:240,easing:"ease-out"});
    }
    main.querySelector(`[data-check="${n.id}"][data-index="${index}"]`)?.focus({ preventScroll: true });
  });

  document.querySelectorAll("[data-close]").forEach(button => button.addEventListener("click", () => {
    const dialog=button.closest("dialog");
    if(!dialog.querySelector("form")?.dataset.saving)dialog.close();
  }));
  for (const dialog of [noteDialog,foodDialog,bookDialog,weightDialog,sweetDialog,recipeDialog]) {
    dialog?.addEventListener("cancel",event=>{
      if(dialog.querySelector("form")?.dataset.saving)event.preventDefault();
    });
  }
  // Android Chrome may resize only the visual viewport when the IME is open.
  // Keep the footer within the visible area rather than behind the keyboard.
  const viewport=window.visualViewport;
  function fitViewport(){
    const height=viewport?.height||window.innerHeight;
    const offset=Math.max(0,window.innerHeight-height-(viewport?.offsetTop||0));
    document.documentElement.style.setProperty("--planner-visible-height",Math.round(height)+"px");
    document.documentElement.style.setProperty("--planner-keyboard-offset",Math.round(offset)+"px");
  }
  viewport?.addEventListener("resize",fitViewport);
  viewport?.addEventListener("scroll",fitViewport);
  window.addEventListener("resize",fitViewport);
  fitViewport();
  document.querySelector(".skip").addEventListener("click", event => {
    event.preventDefault();
    main.focus();
  });
  window.addEventListener("hashchange", () => {
    const previous = route;
    // Fragment navigation inside the month should keep the grid in view.
    render();
    if (previous.view !== route.view || previous.book?.id !== route.book?.id) {
      window.scrollTo(0, 0);
      main.focus({ preventScroll: true });
    }
  });
  try { store = await openPlanner(session); }
  catch { storageMessage = "Ο browser δεν επέτρεψε την αποθήκευση στη συσκευή. Άνοιξε ξανά το Planner για να αποθηκεύσεις αλλαγές."; }
  await reload();
  store?.start(reload, syncStatus, say);
  const refreshButton = $("soft-refresh");
  if (refreshButton && typeof store?.refresh === "function") {
    refreshButton.disabled = false;
    refreshButton.addEventListener("click", async () => {
      if (refreshButton.disabled) return;
      refreshButton.disabled = true;
      refreshButton.setAttribute("aria-busy","true");
      try {
        const synced = await store.refresh();
        await reload();
        if (synced) {
          const time = new Intl.DateTimeFormat("el-GR",{hour:"2-digit",minute:"2-digit"}).format(new Date());
          refreshButton.title = "Τελευταία χειροκίνητη ανανέωση: " + time;
          // The sync status already confirms the completed refresh.
        } else {
          if (navigator.onLine === false) syncStatus("unavailable");
        }
      } catch {
        syncStatus("unavailable");
      } finally {
        refreshButton.removeAttribute("aria-busy");
        refreshButton.disabled = false;
      }
    });
  }
  if ("serviceWorker" in navigator && window.isSecureContext) {
    navigator.serviceWorker.register("./sw.js").catch(() => {});
  }
}

startPlanner().catch(() => {
  document.getElementById("content").textContent = "Το Planner δεν μπόρεσε να ανοίξει. Δοκίμασε ανανέωση της σελίδας.";
});
