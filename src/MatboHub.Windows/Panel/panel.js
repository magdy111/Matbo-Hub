/*
 * Video Assets - Premiere Pro panel.
 * Reads the library the Hub writes into <plugin>/data/, and drives Premiere
 * through the UXP DOM API. No network, no Node, no native code.
 */

(function () {
  "use strict";

  var UXP = null;
  try {
    UXP = { uxp: require("uxp"), ppro: require("premierepro") };
  } catch (err) {
    UXP = null; // plain browser: layout preview only
  }

  var state = { library: null, filter: "all", search: "", tokens: {}, busy: false };
  var el = {};

  function byId(id) { return document.getElementById(id); }

  function ready() {
    el.projectName = byId("projectName");
    el.stateText = byId("stateText");
    el.statePill = byId("statePill");
    el.searchInput = byId("searchInput");
    el.filters = byId("filters");
    el.cards = byId("cards");
    el.empty = byId("empty");
    el.stamp = byId("stamp");
    el.toast = byId("toast");
    el.countAll = byId("countAll");

    byId("reloadBtn").addEventListener("click", function () { load(true); });
    byId("syncBtn").addEventListener("click", function () { load(true); });

    el.searchInput.addEventListener("input", function () {
      state.search = this.value.trim();
      render();
    });

    el.filters.addEventListener("click", function (event) {
      var chip = event.target.closest(".chip");
      if (!chip) return;
      state.filter = chip.getAttribute("data-filter");
      var chips = el.filters.querySelectorAll(".chip");
      for (var i = 0; i < chips.length; i++) chips[i].classList.toggle("on", chips[i] === chip);
      render();
    });

    load(false);
  }

  /* ---------- data ---------- */

  async function pluginFolder() {
    if (!UXP) return null;
    var fs = UXP.uxp.storage.localFileSystem;
    var plugin = await fs.getPluginFolder();
    return await plugin.getEntry("data");
  }

  async function load(announce) {
    if (state.busy) return;
    state.busy = true;
    setState("جارٍ التحديث", false);

    try {
      if (UXP) {
        var data = await pluginFolder();
        var file = await data.getEntry("library.json");
        var text = await file.read();
        state.library = JSON.parse(text);
        state.tokens = {};
      } else if (window.__VA_MOCK__) {
        state.library = window.__VA_MOCK__;
      }

      render();
      setState("متزامن", false);
      writeHeartbeat();
      if (announce) toast("تم التحديث.");
    } catch (err) {
      render();
      setState("لا يوجد كتالوج", true);
      toast("لم أجد كتالوج المشاهد. افتح تطبيق الأصول مرة واحدة ثم أعد المحاولة.", true);
    } finally {
      state.busy = false;
    }
  }

  function scenes() {
    if (!state.library || !state.library.scenes) return [];
    return state.library.scenes;
  }

  function sceneImages(scene) {
    return (scene && scene.images) ? scene.images : [];
  }

  function matches(scene) {
    if (state.filter === "fav" && !scene.favourite) return false;
    if (state.filter === "used" && !scene.used) return false;
    if (!state.search) return true;
    var needle = state.search.toLowerCase();
    var hay = (scene.heading || "") + " " + (scene.script || "") + " " + (scene.note || "");
    return hay.toLowerCase().indexOf(needle) >= 0;
  }

  /* ---------- rendering ---------- */

  function render() {
    var all = scenes();
    el.countAll.textContent = String(all.length);
    el.projectName.textContent = (state.library && state.library.project && state.library.project.name)
      ? state.library.project.name : "لا يوجد مشروع";

    var shown = all.filter(matches);
    el.cards.innerHTML = "";

    if (all.length === 0) {
      el.empty.hidden = false;
      el.stamp.textContent = "—";
      return;
    }

    el.empty.hidden = true;
    for (var i = 0; i < shown.length; i++) el.cards.appendChild(card(shown[i]));

    if (shown.length === 0) {
      var note = document.createElement("div");
      note.className = "emptyBody";
      note.style.padding = "18px 4px";
      note.style.textAlign = "center";
      note.textContent = "لا توجد مشاهد مطابقة.";
      el.cards.appendChild(note);
    }

    el.stamp.textContent = stampText(state.library && state.library.updatedAt);
  }

  function card(scene) {
    var images = sceneImages(scene);

    var node = document.createElement("div");
    node.className = "card";

    var top = document.createElement("div");
    top.className = "top";

    var num = document.createElement("span");
    num.className = "num";
    num.textContent = scene.number ? ("مشهد " + scene.number) : (scene.key || "مشهد");
    top.appendChild(num);

    var heading = document.createElement("span");
    heading.className = "h";
    heading.textContent = scene.heading || scene.key || "";
    heading.title = heading.textContent;
    top.appendChild(heading);

    var count = document.createElement("span");
    count.className = "count";
    count.textContent = images.length + " عنصر";
    top.appendChild(count);

    var star = document.createElement("span");
    star.className = "star" + (scene.favourite ? " on" : "");
    star.textContent = scene.favourite ? "★" : "☆";
    star.title = "مفضلة";
    star.addEventListener("click", function () { toggleFavourite(scene, star); });
    top.appendChild(star);
    node.appendChild(top);

    if (scene.script) {
      var script = document.createElement("div");
      script.className = "script";
      script.textContent = scene.script;
      node.appendChild(script);
    }

    if (images.length) {
      var grid = document.createElement("div");
      grid.className = "thumbs";
      var show = Math.min(3, images.length);
      for (var i = 0; i < show; i++) {
        grid.appendChild(thumb(scene, images[i], i === 2 && images.length > 3 ? images.length - 2 : 0));
      }
      node.appendChild(grid);
    }

    var acts = document.createElement("div");
    acts.className = "acts";

    var insert = document.createElement("button");
    insert.className = "btn pri";
    insert.textContent = "+ التايم لاين";
    insert.disabled = images.length === 0;
    insert.addEventListener("click", function () { insertAtPlayhead(scene, insert); });
    acts.appendChild(insert);

    var bin = document.createElement("button");
    bin.className = "btn gho";
    bin.textContent = "إضافة إلى المشروع";
    bin.disabled = images.length === 0;
    bin.addEventListener("click", function () { importOnly(scene, bin); });
    acts.appendChild(bin);

    node.appendChild(acts);
    return node;
  }

  function thumb(scene, image, more) {
    var box = document.createElement("div");
    box.className = "th";
    box.title = image.name || "";

    if (image.thumb) {
      // Created up front so the badges below paint above the image.
      var img = document.createElement("img");
      var known = state.tokens[image.thumb];
      if (known) {
        img.src = known;
      } else {
        loadThumb(image.thumb).then(function (src) { if (src) img.src = src; });
      }
      box.appendChild(img);
    } else {
      var none = document.createElement("div");
      none.className = "none";
      none.textContent = "بدون معاينة";
      box.appendChild(none);
    }

    if (image.used) {
      var used = document.createElement("div");
      used.className = "used";
      used.textContent = "✓";
      box.appendChild(used);
    }

    if (more > 0) {
      var badge = document.createElement("div");
      badge.className = "more";
      badge.textContent = "+" + more;
      box.appendChild(badge);
    }

    box.addEventListener("click", function () { importOnly(scene, box); });
    return box;
  }

  async function loadThumb(relative) {
    if (!UXP) return relative || ""; // preview build: plain <img src>
    try {
      var data = await pluginFolder();
      var entry = await data.getEntry(relative);
      var token = UXP.uxp.storage.localFileSystem.createSessionToken(entry);
      state.tokens[relative] = token;
      return token;
    } catch (err) {
      return "";
    }
  }

  function stampText(iso) {
    if (!iso) return "—";
    try {
      var when = new Date(iso);
      var pad = function (n) { return n < 10 ? "0" + n : String(n); };
      return "آخر تحديث " + pad(when.getHours()) + ":" + pad(when.getMinutes());
    } catch (err) {
      return "—";
    }
  }

  function setState(text, bad) {
    el.stateText.textContent = text;
    el.statePill.classList.toggle("bad", !!bad);
  }

  var toastTimer = null;
  function toast(text, bad) {
    el.toast.textContent = text;
    el.toast.classList.toggle("bad", !!bad);
    el.toast.hidden = false;
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { el.toast.hidden = true; }, 4200);
  }

  function toggleFavourite(scene, star) {
    scene.favourite = !scene.favourite;
    star.className = "star" + (scene.favourite ? " on" : "");
    star.textContent = scene.favourite ? "★" : "☆";
    queueAction({ type: "favourite", scene: scene.key, value: scene.favourite });

    // Under المفضلة or استُخدمت the card no longer belongs in the list once it changes.
    if (state.filter !== "all") render();
  }

  /* ---------- Premiere ---------- */

  async function activeProject() {
    if (!UXP) throw new Error("no-host");
    var project = null;
    try { project = await UXP.ppro.Project.getActiveProject(); } catch (err) { project = null; }
    if (!project) throw new Error("no-project");
    return project;
  }

  async function activeSequence(project) {
    var sequence = null;
    try { sequence = await project.getActiveSequence(); } catch (err) { sequence = null; }
    if (!sequence) throw new Error("no-sequence");
    return sequence;
  }

  async function importOnly(scene, button) {
    var images = sceneImages(scene);
    if (!images.length) return;
    setBusy(button, true);
    try {
      var project = await activeProject();
      var paths = images.map(function (image) { return image.path; });
      await project.importFiles(paths, true, null, false);
      markUsed(scene, images.map(function (image) { return image.name; }));
      toast("تمت إضافة " + paths.length + " عنصر إلى المشروع.");
    } catch (err) {
      toast(failureText(err), true);
    } finally {
      setBusy(button, false);
    }
  }

  async function insertAtPlayhead(scene, button) {
    var images = sceneImages(scene);
    if (!images.length) return;
    setBusy(button, true);
    try {
      var project = await activeProject();
      var sequence = await activeSequence(project);

      var first = images[0];
      await project.importFiles([first.path], true, null, false);
      var item = await findItem(project, first.path, first.name);
      if (!item) throw new Error("no-item");

      var time = await sequence.getPlayerPosition();
      var editor = UXP.ppro.SequenceEditor.getEditor(sequence);
      var ok = tryInsert(project, editor, item, time);
      if (!ok) throw new Error("insert-failed");

      markUsed(scene, [first.name]);
      toast("تم الإدراج عند مؤشر التشغيل.");
    } catch (err) {
      toast(failureText(err), true);
    } finally {
      setBusy(button, false);
    }
  }

  // A still has no audio stream, so the audio track index is not always valid: the
  // documented call is tried first, then the audio-less variant. executeTransaction is
  // treated as done unless it says otherwise, since its return value is not documented.
  function tryInsert(project, editor, item, time) {
    var attempts = [[0, 0], [0, -1]];
    for (var i = 0; i < attempts.length; i++) {
      var video = attempts[i][0];
      var audio = attempts[i][1];
      try {
        project.lockedAccess(function () {
          var result = project.executeTransaction(function (compound) {
            compound.addAction(editor.createInsertProjectItemAction(item, time, video, audio, false));
          }, "إدراج من الأصول");
          if (result === false) throw new Error("insert-refused");
        });
        return true;
      } catch (err) {
        // try the next track shape
      }
    }
    return false;
  }

  function failureText(err) {
    var code = err && err.message ? err.message : String(err);
    if (code === "no-project") return "افتح مشروعًا في بريمير أولًا.";
    if (code === "no-sequence") return "افتح تايم لاين في بريمير أولًا.";
    if (code === "no-item") return "لم أجد الملف داخل المشروع بعد الاستيراد.";
    if (code === "no-host") return "هذه معاينة فقط، لا يوجد بريمير هنا.";
    return "تعذّر تنفيذ العملية: " + code;
  }

  function setBusy(button, busy) {
    if (!button) return;
    if (busy) {
      button.dataset.label = button.textContent;
      button.disabled = true;
      button.textContent = "جارٍ…";
    } else {
      button.disabled = false;
      if (button.dataset.label) button.textContent = button.dataset.label;
    }
  }

  async function findItem(project, path, name) {
    try {
      var finder = UXP.ppro.ClipProjectItem && UXP.ppro.ClipProjectItem.findItemsMatchingMediaPath;
      if (finder) {
        var hits = await finder.call(UXP.ppro.ClipProjectItem, path, true);
        if (hits && hits.length) return hits[0];
      }
    } catch (err) {
      // fall through to walking the bins
    }

    var root = await project.getRootItem();
    var queue = [root];
    var guard = 0;
    while (queue.length && guard++ < 2000) {
      var folder = queue.shift();
      var items = [];
      try { items = await folder.getItems(); } catch (err) { items = []; }
      for (var i = 0; i < items.length; i++) {
        var item = items[i];
        if (item && item.name === name) return item;
        var sub = null;
        try { sub = UXP.ppro.FolderItem.cast(item); } catch (err) { sub = null; }
        if (sub) queue.push(sub);
      }
    }
    return null;
  }

  function markUsed(scene, names) {
    scene.used = true;
    queueAction({ type: "used", scene: scene.key, value: true, images: names || [] });
    render();
  }

  /* ---------- files the Hub reads back ---------- */

  async function pluginData() {
    if (!UXP) return null;
    return await UXP.uxp.storage.localFileSystem.getDataFolder();
  }

  async function appendLine(name, record) {
    if (!UXP) return;
    try {
      var folder = await pluginData();
      var existing = "";
      try {
        var file = await folder.getEntry(name);
        existing = await file.read();
      } catch (err) {
        existing = "";
      }
      var out = await folder.createFile(name, { overwrite: true });
      await out.write(existing + JSON.stringify(record) + "\n");
    } catch (err) {
      // the outbox is best effort; the panel still works without it
    }
  }

  function queueAction(record) {
    record.at = new Date().toISOString();
    record.project = state.library && state.library.project ? state.library.project.id : "";
    appendLine("actions.jsonl", record);
  }

  function writeHeartbeat() {
    if (!UXP) return;
    var host = "unknown";
    try {
      if (UXP.uxp.host && UXP.uxp.host.version) host = String(UXP.uxp.host.version);
    } catch (err) { host = "unknown"; }
    appendLine("heartbeat.jsonl", {
      at: new Date().toISOString(),
      version: "0.1.0",
      host: host,
      project: state.library && state.library.project ? state.library.project.name : ""
    });
  }

  /* ---------- boot ---------- */

  if (UXP && UXP.uxp && UXP.uxp.entrypoints) {
    UXP.uxp.entrypoints.setup({
      panels: {
        videoAssets: { show: function () { ready(); } }
      }
    });
  } else {
    document.addEventListener("DOMContentLoaded", ready);
  }
})();
