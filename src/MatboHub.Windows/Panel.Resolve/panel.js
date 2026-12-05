/*
 * Video Assets - DaVinci Resolve panel.
 * Reads the library the Hub writes into <plugin>/data/, and drives Resolve through the
 * bridge in the Electron main process. No network, and nothing native in this file.
 */

(function () {
  "use strict";

  // The preload script exposes this bridge; there is no UXP here, Resolve is driven
  // from the Electron main process where the WorkflowIntegration node module lives.
  var HOST = (typeof window !== "undefined" && window.matbo) ? window.matbo : null;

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

    var winButtons = document.querySelectorAll(".winbar button");
    for (var b = 0; b < winButtons.length; b++) {
      winButtons[b].addEventListener("click", function () {
        var what = this.getAttribute("data-win");
        if (HOST && HOST.windowControl) HOST.windowControl(what);
      });
    }

    load(false);
  }

  /* ---------- data ---------- */

  async function load(announce) {
    if (state.busy) return;
    state.busy = true;
    setState("جارٍ التحديث", false);

    try {
      if (HOST) {
        var payload = await HOST.getLibrary();
        state.library = payload && payload.library ? payload.library : null;
        state.tokens = (payload && payload.thumbs) ? payload.thumbs : {};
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

  function loadThumb(relative) {
    // The main process already sent every thumbnail as a data URL with the library.
    return state.tokens[relative] || relative || "";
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

  /* ---------- Resolve ---------- */

  async function importOnly(scene, button) {
    var images = sceneImages(scene);
    if (!images.length) return;
    setBusy(button, true);
    try {
      var result = await HOST.importToProject(images.map(function (image) { return image.path; }));
      if (!result || !result.ok) throw new Error((result && result.error) || "import-failed");
      markUsed(scene, images.map(function (image) { return image.name; }));
      toast("تمت إضافة " + images.length + " عنصر إلى المشروع.");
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
      var first = images[0];
      var result = await HOST.insertAtPlayhead(first.path);
      if (!result || !result.ok) throw new Error((result && result.error) || "insert-failed");
      markUsed(scene, [first.name]);
      toast("تم الإدراج عند مؤشر التشغيل.");
    } catch (err) {
      toast(failureText(err), true);
    } finally {
      setBusy(button, false);
    }
  }

  function failureText(err) {
    var code = err && err.message ? err.message : String(err);
    if (code === "no-project") return "افتح مشروعًا في ريزولف أولًا.";
    if (code === "no-timeline") return "افتح تايم لاين في ريزولف أولًا.";
    if (code === "no-item") return "لم أجد الملف في المشروع بعد الاستيراد.";
    if (code === "bridge") return "البانل مش متصل بريزولف. اقفل ريزولف وافتحه تاني.";
    if (code === "no-host") return "دي معاينة بس، مفيش ريزولف هنا.";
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

  function markUsed(scene, names) {
    scene.used = true;
    queueAction({ type: "used", scene: scene.key, value: true, images: names || [] });
    render();
  }

  /* ---------- what the Hub reads back ---------- */

  function queueAction(record) {
    if (!HOST || !HOST.logAction) return;
    record.at = new Date().toISOString();
    record.project = state.library && state.library.project ? state.library.project.id : "";
    try { HOST.logAction(record); } catch (err) { /* the outbox is best effort */ }
  }

  /* ---------- boot ---------- */

  document.addEventListener("DOMContentLoaded", ready);
})();
