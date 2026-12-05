/*
 * A fake Premiere for the panel smoke test. Loaded before panel.js so the panel takes its
 * real UXP branch and talks to this instead of the host. Everything the panel does is
 * recorded on window.__calls so the test can check it.
 */
(function () {
  window.__calls = { importFiles: [], inserts: [], transactions: [], written: {} };

  var LIBRARY = {
    schema: 1,
    updatedAt: "2026-12-05T07:40:00+02:00",
    project: { id: "p-demo", name: "رحلة الصحراء" },
    scenes: [
      { key: "sc01", number: 1, heading: "افتتاحية الصحراء", script: "رمال وقت الفجر.", note: "",
        favourite: true, used: true,
        images: [
          { name: "a1.jpg", path: "C:\\Media\\a1.jpg", thumb: "", video: false, used: true },
          { name: "a2.jpg", path: "C:\\Media\\a2.jpg", thumb: "", video: false, used: false }
        ] },
      { key: "sc02", number: 2, heading: "المدينة القديمة", script: "سوق واسع.", note: "",
        favourite: false, used: false,
        images: [ { name: "b1.jpg", path: "C:\\Media\\b1.jpg", thumb: "", video: false, used: false } ] }
    ]
  };

  function fileEntry(name, text) {
    return { name: name, read: function () { return Promise.resolve(text); } };
  }

  var dataFolder = {
    getEntry: function (name) {
      if (name === "library.json") return Promise.resolve(fileEntry(name, JSON.stringify(LIBRARY)));
      return Promise.reject(new Error("not found: " + name));
    },
    createFile: function (name) {
      return Promise.resolve({
        write: function (text) { window.__calls.written[name] = text; return Promise.resolve(); }
      });
    }
  };

  var pluginFolder = {
    getEntry: function (name) {
      if (name === "data") return Promise.resolve(dataFolder);
      return Promise.reject(new Error("not found: " + name));
    }
  };

  var uxp = {
    host: { version: "25.6.0" },
    storage: {
      localFileSystem: {
        getPluginFolder: function () { return Promise.resolve(pluginFolder); },
        getDataFolder: function () { return Promise.resolve(dataFolder); },
        createSessionToken: function (entry) { return "token:" + entry.name; }
      }
    },
    entrypoints: {
      setup: function (config) {
        window.__panelSetup = Object.keys(config.panels || {});
        var panel = config.panels && config.panels.videoAssets;
        if (panel && panel.show) panel.show();
      }
    }
  };

  // The project: one bin holding one clip, so both the direct lookup and the bin walk work.
  var clip = { name: "a1.jpg", isFolder: false };
  var bin = { name: "Media", isFolder: true, getItems: function () { return Promise.resolve([clip]); } };

  var sequence = {
    getPlayerPosition: function () { return Promise.resolve({ ticks: 9000 }); }
  };

  var project = {
    importFiles: function (paths, suppressUI, targetBin, asNumberedStills) {
      window.__calls.importFiles.push({ paths: paths, suppressUI: suppressUI, targetBin: targetBin, asNumberedStills: asNumberedStills });
      return Promise.resolve(true);
    },
    getActiveSequence: function () { return Promise.resolve(window.__noSequence ? null : sequence); },
    getRootItem: function () { return Promise.resolve({ name: "root", isFolder: true, getItems: function () { return Promise.resolve([bin]); } }); },
    lockedAccess: function (callback) { callback(); },
    executeTransaction: function (callback, label) {
      var recorded = [];
      callback({ addAction: function (action) { recorded.push(action); } });
      window.__calls.transactions.push({ label: label, actions: recorded });
      window.__calls.inserts = window.__calls.inserts.concat(recorded);
      return true;
    }
  };

  var premierepro = {
    Project: { getActiveProject: function () { return Promise.resolve(window.__noProject ? null : project); } },
    SequenceEditor: {
      getEditor: function (seq) {
        return {
          createInsertProjectItemAction: function (item, time, videoTrack, audioTrack, limitShift) {
            return { kind: "insert", item: item && item.name, ticks: time && time.ticks, video: videoTrack, audio: audioTrack, limitShift: limitShift };
          }
        };
      }
    },
    ClipProjectItem: {
      findItemsMatchingMediaPath: function (path) {
        if (window.__noMediaPathLookup) throw new Error("unsupported");
        return Promise.resolve(path && path.indexOf("a1.jpg") >= 0 ? [clip] : []);
      }
    },
    FolderItem: { cast: function (item) { return item && item.isFolder ? item : null; } }
  };

  window.require = function (name) {
    if (name === "uxp") return uxp;
    if (name === "premierepro") return premierepro;
    throw new Error("module not available: " + name);
  };
})();
