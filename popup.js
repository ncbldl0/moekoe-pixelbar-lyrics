// popup.js — 设置页。不依赖 Electron preload：
// 直接跟插件自带的本地程序（PixelBarHost.exe）的 HTTP 控制口说话。
const HOST_PORTS = [7788, 7789, 7790, 7791, 7792, 7793, 7794, 7795, 7796, 7797];
let BASE = null;
let lastStatus = null;
let saveTimer = null;

const $ = (id) => document.getElementById(id);

function logLine(text) {
  const el = $("log");
  if (!el) return;
  const stamp = new Date().toLocaleTimeString("zh-CN", { hour12: false });
  el.textContent = (stamp + "  " + text + "\n" + el.textContent).slice(0, 4000);
}

function hexToRgb(hex) {
  const m = /^#?([0-9a-f]{6})$/i.exec((hex || "").trim());
  if (!m) return null;
  const n = parseInt(m[1], 16);
  return { r: (n >> 16) & 255, g: (n >> 8) & 255, b: n & 255 };
}

function rgbToHex(c) {
  const p = (v) => Math.max(0, Math.min(255, v | 0)).toString(16).padStart(2, "0");
  return "#" + p(c.r) + p(c.g) + p(c.b);
}

async function api(path, opts = {}, port = null) {
  const base = port ? "http://127.0.0.1:" + port : BASE;
  if (!base) throw new Error("本地程序未运行");
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(), opts.timeout || 2500);
  try {
    const res = await fetch(base + path, {
      method: opts.method || "GET",
      headers: opts.body ? { "Content-Type": "application/json" } : undefined,
      body: opts.body ? JSON.stringify(opts.body) : undefined,
      signal: ctrl.signal
    });
    const text = await res.text();
    try {
      return JSON.parse(text);
    } catch (e) {
      throw new Error("返回不是 JSON：" + text.slice(0, 80));
    }
  } catch (e) {
    if (e && (e.name === "AbortError" || /abort/i.test(String(e.message)))) {
      throw new Error("本地程序 " + (opts.timeout || 2500) + " 毫秒没回应");
    }
    throw e;
  } finally {
    clearTimeout(timer);
  }
}

async function findPort() {
  if (BASE) {
    try {
      await api("/status", { timeout: 800 });
      return BASE;
    } catch (e) {
      BASE = null;
    }
  }
  const results = await Promise.all(HOST_PORTS.map(async (port) => {
    try {
      const st = await api("/status", { timeout: 700 }, port);
      if (st && st.ok) return port;
    } catch (e) { }
    return null;
  }));
  const hit = results.find((p) => p !== null);
  if (hit) {
    BASE = "http://127.0.0.1:" + hit;
    return BASE;
  }
  return null;
}

function setHint(text, level) {
  const el = $("hint");
  el.textContent = text || "";
  el.className = "hint" + (text ? " show " + (level || "info") : "");
  el.hidden = !text;
}

const IS_WIN = /Win/i.test(navigator.platform || navigator.userAgent || "");

function hintFor(st) {
  if (!IS_WIN) {
    return ["当前系统不是 Windows。PixelBar 的 USB 控制组件仅提供 Windows 版本，请在 Windows 系统上使用。", "warn"];
  }
  if (!st) {
    return ["本地程序未运行。请在 MoeKoe「设置 → 插件」中确认本插件已启用；首次使用需点击「允许本地程序」。",
      "warn"];
  }
  if (st.hint === "disabled") return ["歌词推送已关闭。请开启上方开关并保存。", "info"];
  if (st.hint === "no-api") {
    return ["未连接到 MoeKoe 接口。请在「设置 → 接口」中将 API 模式设为「开」（不能设为「自动」或「关」），然后重启 MoeKoe。", "warn"];
  }
  if (st.hint === "no-device") {
    return ["未检测到音箱。请检查以下三项：① USB 数据线已连接电脑（仅接电源不算）；② 已退出 EDIFIER TempoHub 及其它 PixelBar 歌词程序；③ 更换 USB 接口，避免使用 USB Hub。", "warn"];
  }
  if (st.hint === "unverified") {
    return ["音箱通道能打开，但设备没有回应握手——几乎都是被别的程序占用（EDIFIER TempoHub、官方歌词组件、其它 PixelBar 歌词插件）。请全部退出后点「重连」。", "warn"];
  }
  if (st.hint === "no-lyrics") return ["接口已连接，但尚未收到歌词数据。请播放一首带歌词的歌曲。", "info"];
  if (st.hint === "idle") return ["接口处于静默状态：音乐已停止，或 MoeKoe 当前未在播放。", "info"];
  return ["", "ok"];
}

function render(st) {
  lastStatus = st;
  if (!st) {
    $("st-host").textContent = "未运行";
    $("st-host").className = "bad";
    $("st-device").textContent = "—";
    $("st-ws").textContent = "—";
    $("st-line").textContent = "—";
    $("st-port").textContent = "—";
    setHint(hintFor(null)[0], "warn");
    return;
  }
  $("st-host").textContent = "运行中 · v" + (st.version || "?") + " · pid " + st.pid;
  $("st-host").className = "good";

  $("st-device").textContent = st.device && st.device.connected
    ? (st.device.product || "已连接")
    : "未连接";
  $("st-device").className = st.device && st.device.connected ? "good" : "bad";

  const ws = st.ws || {};
  if (ws.state === "open") {
    $("st-ws").textContent = "已连接" + (ws.lyrics ? " · 有歌词" : "");
    $("st-ws").className = "good";
  } else {
    $("st-ws").textContent = ws.state === "retry" ? "重连中" : "连接中";
    $("st-ws").className = "bad";
  }

  const eng = st.engine || {};
  const line = eng.last && eng.last !== "\u0000" ? eng.last : "";
  $("st-line").textContent = line || (eng.lines ? "（前奏）" : "—");

  $("st-port").textContent = "127.0.0.1:" + st.httpPort;
  const h = hintFor(st);
  setHint(h[0], h[1]);
}

function fillForm(cfg) {
  if (!cfg) return;
  $("enabled").checked = !!cfg.enabled;
  const c = cfg.color || { r: 0, g: 200, b: 255 };
  $("color").value = rgbToHex(c);
  $("color-hex").value = rgbToHex(c);
  $("animation").value = String(cfg.animation == null ? -1 : cfg.animation);
  $("dual").value = String(cfg.dual == null ? 0 : cfg.dual);
  $("dualSep").value = cfg.dualSep == null ? "\n" : cfg.dualSep;
  if (!$("dualSep").value) $("dualSep").value = "\n";
  $("offset").value = cfg.offsetMs || 0;
  $("maxChars").value = cfg.maxChars || 0;
  $("prefix").value = cfg.prefix || "";
  $("idleText").value = cfg.idleText || "";
  $("showTitle").checked = cfg.showTitle !== false;
  $("titleMs").value = cfg.titleMs || 4000;
}

function readForm() {
  const rgb = hexToRgb($("color-hex").value) || hexToRgb($("color").value) || { r: 0, g: 200, b: 255 };
  return {
    enabled: $("enabled").checked,
    color: rgb,
    animation: parseInt($("animation").value, 10),
    dual: parseInt($("dual").value, 10) || 0,
    dualSep: $("dualSep").value,
    offsetMs: parseInt($("offset").value, 10) || 0,
    maxChars: parseInt($("maxChars").value, 10) || 0,
    prefix: $("prefix").value,
    idleText: $("idleText").value,
    showTitle: $("showTitle").checked,
    titleMs: parseInt($("titleMs").value, 10) || 4000
  };
}

async function refresh() {
  try {
    const base = await findPort();
    if (!base) {
      render(null);
      return;
    }
    const st = await api("/status", { timeout: 1500 });
    render(st);
    if (!$("log").dataset.touched) {
      const cfgJson = JSON.stringify(st.config);
      if ($("log").dataset.cfg !== cfgJson) {
        $("log").dataset.cfg = cfgJson;
        fillForm(st.config);
      }
    }
  } catch (e) {
    render(null);
  }
}

async function save(silent) {
  try {
    if (!(await findPort())) throw new Error("本地程序未运行");
    const cfg = readForm();
    const res = await api("/config", { method: "POST", body: cfg });
    if (!res.ok) throw new Error(res.error || "保存失败");
    $("log").dataset.touched = "";
    $("log").dataset.cfg = JSON.stringify(res.config || cfg);
    if (!silent) logLine("设置已保存");
    fillForm(res.config || cfg);
    await refresh();
  } catch (e) {
    logLine("保存失败：" + e.message);
  }
}

function bind() {
  const syncHex = (from) => {
    if (from === "picker") $("color-hex").value = $("color").value;
    else {
      const rgb = hexToRgb($("color-hex").value);
      if (rgb) $("color").value = rgbToHex(rgb);
    }
  };
  $("color").addEventListener("input", () => syncHex("picker"));
  $("color-hex").addEventListener("change", () => syncHex("hex"));

  document.querySelectorAll(".step").forEach((btn) => {
    btn.addEventListener("click", () => {
      const delta = parseInt(btn.dataset.delta, 10) || 0;
      const el = $("offset");
      let v = (parseInt(el.value, 10) || 0) + delta;
      v = Math.max(-3000, Math.min(3000, v));
      el.value = v;
    });
  });

  $("btn-save").addEventListener("click", () => save(false));

  $("btn-test").addEventListener("click", () => {
    const box = $("test-box");
    box.hidden = !box.hidden;
  });

  $("btn-test-send").addEventListener("click", async () => {
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const text = $("test-text").value || "PixelBar OK";
      const res = await api("/test", { method: "POST", body: { text }, timeout: 15000 });
      if (res.ok) {
        let m = "已推送：" + text + "（" + res.packets + " 包";
        if (res.connectMs > 0) m += "，连设备花了 " + res.connectMs + "ms";
        if (typeof res.sendMs === "number") m += "，写设备 " + res.sendMs + "ms";
        m += "）";
        if (res.readback) m += "；设备回读：" + String(res.readback).slice(0, 60);
        logLine(m);
        if (!res.verified) logLine("注意：设备没回应握手，屏幕大概率不会变——先关掉 TempoHub / 其它歌词程序再点重连");
      } else {
        logLine("推送失败：" + (res.error || res.message) + (res.errorDetail ? "（" + res.errorDetail + "）" : ""));
      }
    } catch (e) {
      logLine("推送失败：" + e.message);
    }
  });

  $("btn-copy").addEventListener("click", async () => {
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const st = await api("/status", { timeout: 2000 });
      let dg = null;
      try { dg = await api("/diagnose", { timeout: 6000 }); } catch (e) { dg = { error: e.message }; }
      const lines = ($("log").textContent || "").split("\n").filter(Boolean).slice(-25);
      const dump = [
        "[PixelBar 歌词 诊断] " + new Date().toISOString(),
        "status: " + JSON.stringify(st),
        "diagnose: " + JSON.stringify(dg),
        "log:",
        lines.join("\n")
      ].join("\n");
      try {
        await navigator.clipboard.writeText(dump);
        logLine("诊断信息已复制，直接粘给作者就行");
      } catch (e) {
        logLine("复制失败，请手动选中下面的日志：");
        ($("log").textContent = dump);
      }
    } catch (e) {
      logLine("诊断失败：" + e.message);
    }
  });

  $("btn-reconnect").addEventListener("click", async () => {
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const res = await api("/open", { method: "POST", body: {} });
      logLine(res.ok ? "音箱：" + (res.message || "已连接") : "连接失败：" + (res.message || ""));
      await refresh();
    } catch (e) {
      logLine("重连失败：" + e.message);
    }
  });

  $("btn-update").addEventListener("click", async () => {
    const file = $("update-file").files[0];
    const note = $("update-note");
    if (!file) {
      note.textContent = "先挑一个 zip。";
      return;
    }
    if (!/\.zip$/i.test(file.name)) {
      note.textContent = "要的是 .zip，不是别的。";
      return;
    }
    note.textContent = "正在上传 " + Math.round(file.size / 1024) + " KB…";
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const buf = await file.arrayBuffer();
      const ctrl = new AbortController();
      const timer = setTimeout(() => ctrl.abort(), 60000);
      let res;
      try {
        res = await fetch(BASE + "/update", {
          method: "POST",
          headers: { "Content-Type": "application/octet-stream" },
          body: buf,
          signal: ctrl.signal
        });
      } finally {
        clearTimeout(timer);
      }
      const j = await res.json();
      if (j && j.ok) {
        note.textContent = "换文件去了，MoeKoe 待会儿自己开回来。";
        logLine("更新开始：" + j.size + " 字节 → " + j.pluginDir);
      } else {
        note.textContent = "没换成：" + ((j && j.error) || "未知原因") + "（旧版本没动）";
        logLine("更新失败：" + ((j && j.error) || "未知原因"));
      }
    } catch (e) {
      note.textContent = "没换成：" + e.message + "（旧版本没动）";
      logLine("更新失败：" + e.message);
    }
  });

  $("btn-diagnose").addEventListener("click", async () => {
    const box = $("diag");
    const list = $("diag-list");
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const d = await api("/diagnose", { timeout: 4000 });
      list.textContent = "";
      (d.checks || []).forEach((c) => {
        const li = document.createElement("li");
        li.className = c.ok ? "good" : "bad";
        li.textContent = (c.ok ? "✓ " : "✗ ") + c.name + "：" + (c.detail || "");
        list.appendChild(li);
      });
      box.hidden = false;
      if (!(d.checks || []).every((c) => c.ok)) logLine("自检存在未通过的项，详见上方结果");
    } catch (e) {
      box.hidden = false;
      list.textContent = "";
      const li = document.createElement("li");
      li.className = "bad";
      li.textContent = "✗ 本地程序：" + e.message + "（请确认插件已启用，并已允许本地程序）";
      list.appendChild(li);
    }
  });

  $("btn-query").addEventListener("click", async () => {
    try {
      if (!(await findPort())) throw new Error("本地程序未运行");
      const res = await api("/query", { method: "POST", body: {} });
      logLine(res.ok ? "屏幕回读：" + (res.hex || "（空）") : "回读失败");
    } catch (e) {
      logLine("回读失败：" + e.message);
    }
  });

  ["enabled", "color", "animation", "dual", "dualSep", "offset", "maxChars", "prefix", "idleText", "showTitle", "titleMs"].forEach((id) => {
    const el = $(id);
    if (!el) return;
    el.addEventListener("change", () => {
      $("log").dataset.touched = "1";
      clearTimeout(saveTimer);
      saveTimer = setTimeout(() => save(true), 400);
    });
  });
}

document.addEventListener("DOMContentLoaded", async () => {
  bind();
  await refresh();
  setInterval(refresh, 1200);
});
