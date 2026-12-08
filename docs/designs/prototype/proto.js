// SPARK prototype interactions: state toggles, season theme, simple widgets. No network, no dependencies.
(function () {
  'use strict';
  var body = document.body;
  var q = function (s, c) { return (c || document).querySelector(s); };
  var qa = function (s, c) { return Array.prototype.slice.call((c || document).querySelectorAll(s)); };

  // ---- state switcher: sections carry data-state="..."; buttons carry data-set-state="..."
  var sections = qa('main [data-state]');
  var buttons = qa('[data-set-state]');
  function setState(name) {
    var found = false;
    sections.forEach(function (s) {
      var on = s.getAttribute('data-state') === name;
      if (on) found = true;
      s.hidden = !on;
    });
    if (!found) { return; }
    buttons.forEach(function (b) { b.setAttribute('aria-pressed', b.getAttribute('data-set-state') === name ? 'true' : 'false'); });
    var live = q('#state-live');
    if (live) { live.textContent = 'Showing state: ' + name; }
  }
  buttons.forEach(function (b) { b.addEventListener('click', function () { setState(b.getAttribute('data-set-state')); }); });
  var params = new URLSearchParams(location.search);
  var first = sections.length ? sections[0].getAttribute('data-state') : null;
  if (sections.length) { setState(params.get('state') || first); }

  // ---- seasonal theme (storefront only): remember choice between pages
  var themeSel = q('#theme-select');
  if (themeSel && body.getAttribute('data-theme') !== 'admin') {
    var saved = null;
    try { saved = localStorage.getItem('spark-theme'); } catch (e) { saved = null; }
    var fromUrl = params.get('theme');
    var pick = fromUrl || saved;
    if (pick && qa('option', themeSel).some(function (o) { return o.value === pick; })) { body.setAttribute('data-theme', pick); themeSel.value = pick; }
    themeSel.addEventListener('change', function () {
      body.setAttribute('data-theme', themeSel.value);
      try { localStorage.setItem('spark-theme', themeSel.value); } catch (e) { /* ignore */ }
    });
  }

  // ---- toggle chips / pressed buttons
  qa('[data-toggle]').forEach(function (el) {
    el.addEventListener('click', function (ev) {
      ev.preventDefault();
      var on = el.getAttribute('aria-pressed') === 'true';
      el.setAttribute('aria-pressed', on ? 'false' : 'true');
      var tgt = el.getAttribute('data-toggle');
      if (tgt && tgt !== 'self') { var t = q(tgt); if (t) { t.hidden = on; } }
    });
  });

  // ---- radio-like groups of chips: data-single-group
  qa('[data-single-group]').forEach(function (g) {
    qa('[aria-pressed]', g).forEach(function (c) {
      c.addEventListener('click', function (ev) {
        ev.preventDefault();
        qa('[aria-pressed]', g).forEach(function (o) { o.setAttribute('aria-pressed', 'false'); });
        c.setAttribute('aria-pressed', 'true');
        var out = q(g.getAttribute('data-single-group'));
        if (out) { out.textContent = c.getAttribute('data-value') || c.textContent; }
      });
    });
  });

  // ---- steppers (room counts): <button data-step="1|-1" data-target="#id">
  qa('[data-step]').forEach(function (b) {
    b.addEventListener('click', function () {
      var t = q(b.getAttribute('data-target'));
      if (!t) { return; }
      var v = Math.max(parseInt(t.getAttribute('data-min') || '0', 10), Math.min(parseInt(t.getAttribute('data-max') || '9', 10), (parseInt(t.textContent, 10) || 0) + parseInt(b.getAttribute('data-step'), 10)));
      t.textContent = String(v);
      recalc();
    });
  });

  // ---- live price: elements with data-unit-price and a counter; data-total sums them
  function money(n) { return '$' + n.toFixed(2).replace(/\B(?=(\d{3})+(?!\d))/g, ','); }
  function pkgRecalc() {
    var root = q('[data-pkg]'); if (!root) { return; }
    var scopeEl = q('input[name=scope]:checked', root) || q('input[name=scope]:checked'); var scope = scopeEl ? scopeEl.value : 'both';
    var tierEl = q('input[name=tier]:checked', root) || q('input[name=tier]:checked'); var ti = ['essential', 'signature', 'premium'].indexOf(tierEl ? tierEl.value : 'signature');
    var num = function (a) { return a.split(',').map(Number); };
    var itot = num(root.getAttribute('data-int'))[ti], etot = num(root.getAttribute('data-ext'))[ti], xrp = num(root.getAttribute('data-xr'))[ti];
    var def = parseInt(root.getAttribute('data-rooms'), 10); var rc = q('[data-min]'); var rooms = rc ? parseInt(rc.textContent, 10) : def;
    var extra = Math.max(0, rooms - def); var add = 0;
    qa('[data-addon-price]').forEach(function (c) { if (c.checked) { add += parseFloat(c.getAttribute('data-addon-price')); } });
    var useInt = scope !== 'ext', useExt = scope !== 'int';
    var xr = useInt ? extra * xrp : 0; var total = (useInt ? itot : 0) + xr + (useExt ? etot : 0) + add;
    var set = function (k, v) { qa('[data-out=' + k + ']').forEach(function (e) { e.textContent = v; }); };
    set('int', money(itot)); set('ext', money(etot)); set('xr', money(xr)); set('add', money(add)); set('total', money(total)); set('extra', String(extra)); set('roomsn', String(rooms)); set('xrp', money(xrp));
    qa('[data-part=int]').forEach(function (e) { e.hidden = !useInt; }); qa('[data-part=ext]').forEach(function (e) { e.hidden = !useExt; });
    var live = q('#price-live'); if (live) { live.textContent = 'Total updated to ' + money(total); }
  }
  function recalc() {
    pkgRecalc();
    var total = 0; var add = 0;
    qa('[data-price-row]').forEach(function (r) {
      var c = q('[data-count]', r); var u = parseFloat(r.getAttribute('data-price-row'));
      var n = c ? (parseInt(c.textContent, 10) || 0) : (q('input[type=checkbox]', r) && q('input[type=checkbox]', r).checked ? 1 : 0);
      var sub = q('[data-line]', r); if (sub) { sub.textContent = money(n * u); }
      if (r.hasAttribute('data-addon')) { add += n * u; } else { total += n * u; }
    });
    var tier = q('[data-tier-factor]');
    qa('[data-tier-select]').forEach(function (r) { if (r.checked) { tier = r; } });
    var f = tier && tier.getAttribute('data-tier-factor') ? parseFloat(tier.getAttribute('data-tier-factor')) : 1;
    var out = q('[data-total]');
    if (out) { out.textContent = money(total * f + add); }
    var live = q('#price-live'); if (live && out) { live.textContent = 'Total updated to ' + out.textContent; }
  }
  qa('[data-price-row] input, [data-tier-select]').forEach(function (i) { i.addEventListener('change', recalc); });
  if (q('[data-total]') || q('[data-pkg]')) { recalc(); }
  qa('[data-pkg] input, [data-addon-price]').forEach(function (i) { i.addEventListener('change', recalc); });

  // ---- show/hide panels via radio choice: <input type=radio data-show="#panel">
  qa('input[type=radio][data-show]').forEach(function (r) {
    r.addEventListener('change', function () {
      qa('input[type=radio][name="' + r.name + '"]').forEach(function (o) { var p = q(o.getAttribute('data-show')); if (p) { p.hidden = !o.checked; } });
    });
  });

  // ---- tabs: [data-tabs] > [role=tab][aria-controls]
  qa('[data-tabs]').forEach(function (tabs) {
    var ts = qa('[role=tab]', tabs);
    ts.forEach(function (t) {
      t.addEventListener('click', function () {
        ts.forEach(function (o) { o.setAttribute('aria-selected', o === t ? 'true' : 'false'); var p = q('#' + o.getAttribute('aria-controls')); if (p) { p.hidden = o !== t; } });
      });
    });
  });

  // ---- fake submit: forms with data-demo show the confirmation target and never leave the page
  qa('form[data-demo]').forEach(function (f) {
    f.addEventListener('submit', function (ev) {
      ev.preventDefault();
      var go = f.getAttribute('data-goto');
      if (go) { location.href = go; return; }
      var msg = q(f.getAttribute('data-demo'));
      if (msg) { msg.hidden = false; msg.focus && msg.focus(); }
    });
  });

  // ---- chat demo: append the typed message and a canned reply
  var chat = q('#chat-form');
  if (chat) {
    chat.addEventListener('submit', function (ev) {
      ev.preventDefault();
      var inp = q('input', chat); var log = q('#chat-log');
      if (!inp.value.trim()) { return; }
      var me = document.createElement('div'); me.className = 'bubble me'; me.textContent = inp.value; log.appendChild(me);
      var bot = document.createElement('div'); bot.className = 'bubble';
      bot.textContent = 'Thanks! (prototype reply) I would search the live catalog and show matching packages with prices here.';
      log.appendChild(bot); inp.value = ''; bot.scrollIntoView({ block: 'nearest' });
    });
  }
})();
