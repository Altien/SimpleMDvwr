// Commenting: highlight selected text (yellow), pin a margin note, copy notes out.
// Highlights use the CSS Custom Highlight API so the document DOM is never mutated;
// they are re-anchored from saved (line + text) on every render.
(function () {
  var vw = window.chrome && window.chrome.webview;
  if (!vw) return;
  var content = document.getElementById('content');
  if (!content) return;
  var article = content.querySelector('.markdown-body') || content;
  var hasHL = typeof Highlight !== 'undefined' && window.CSS && CSS.highlights;

  var comments = Array.isArray(window.__comments) ? window.__comments : [];
  var deleted = [];   // session-only: soft-deleted comments, restorable via the recycle icon
  function sendAll() { vw.postMessage('comments:' + JSON.stringify(comments)); }
  function remove(id) { comments = comments.filter(function (c) { return c.id !== id; }); refresh(); sendAll(); }
  function softDelete(c) { comments = comments.filter(function (x) { return x.id !== c.id; }); deleted.push(c); closePopup(); refresh(); sendAll(); }
  function restore(c) { deleted = deleted.filter(function (x) { return x.id !== c.id; }); comments.push(c); refresh(); sendAll(); }
  // Copy all, but only the comments that actually anchored (skip MISSING ones).
  function copyAll() {
    var ids = comments.filter(function (c) { return !missingIds[c.id]; }).map(function (c) { return c.id; });
    vw.postMessage('copyall:' + ids.join(','));
  }
  // crypto.randomUUID needs a secure context, which NavigateToString pages aren't.
  function uid() { return 'c' + Date.now().toString(36) + Math.random().toString(36).slice(2, 8); }

  // ---- text -> Range location -------------------------------------------------
  function textNodes(root) {
    var w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, null), out = [], n;
    while ((n = w.nextNode())) out.push(n);
    return out;
  }
  // First Range inside `root` matching `text`, tolerant of whitespace differences.
  // Selection.toString() collapses whitespace (e.g. a markdown soft line-break becomes a
  // space), so we match against a whitespace-collapsed copy and map back to raw offsets.
  function findRange(root, text) {
    var needle = (text || '').replace(/\s+/g, ' ').trim();
    if (!needle) return null;
    var nodes = textNodes(root);
    var raw = '', owner = [];                 // owner[i] = {node, offset} for raw char i
    for (var i = 0; i < nodes.length; i++) {
      var v = nodes[i].nodeValue;
      for (var j = 0; j < v.length; j++) owner.push({ node: nodes[i], offset: j });
      raw += v;
    }
    var norm = '', n2r = [];                  // norm[k] -> raw index n2r[k]
    for (var k = 0; k < raw.length; k++) {
      if (/\s/.test(raw[k])) {
        if (norm.length && norm[norm.length - 1] === ' ') continue; // collapse runs
        norm += ' ';
      } else norm += raw[k];
      n2r.push(k);
    }
    var pos = norm.indexOf(needle);
    if (pos < 0) return null;
    var s = owner[n2r[pos]], e = owner[n2r[pos + needle.length - 1]];
    var r = document.createRange();
    r.setStart(s.node, s.offset);
    r.setEnd(e.node, e.offset + 1);           // needle is trimmed -> last char is non-space
    return r;
  }
  // Locate the comment by text, degrading through increasingly fuzzy matches as the
  // document is edited. Line number is only a fallback label, never the anchor — so
  // edits that shift lines don't break highlighting. null => can't be placed (MISSING).
  function anchor(c) {
    var r = findRange(article, c.text);          // 1. exact (whitespace-tolerant)
    if (r) return r;
    var words = (c.text || '').replace(/\s+/g, ' ').trim().split(' ');
    for (var n = words.length - 1; n >= 2; n--) {       // 2. shrink from the end
      r = findRange(article, words.slice(0, n).join(' '));
      if (r) return r;
    }
    for (var m = words.length - 1; m >= 2; m--) {       // 3. shrink from the start
      r = findRange(article, words.slice(words.length - m).join(' '));
      if (r) return r;
    }
    return null;
  }
  function nearestLine(node, fallback) {
    var el = node.nodeType === 1 ? node : node.parentElement;
    while (el && el !== article && el !== document.body) {
      if (el.dataset && el.dataset.line) return parseInt(el.dataset.line, 10);
      el = el.parentElement;
    }
    return fallback;
  }

  // ---- highlight + margin icons ----------------------------------------------
  var gutter, missingIds = {}, placed = [];   // placed: {c, range} for anchored comments
  function refresh() {
    var hl = hasHL ? new Highlight() : null;
    if (gutter) gutter.remove();
    gutter = document.createElement('div');
    gutter.id = 'comment-gutter';
    content.appendChild(gutter);
    var crect = content.getBoundingClientRect();
    var dirty = false;
    missingIds = {};
    placed = [];
    comments.forEach(function (c) {
      var r = anchor(c), top = 0, missing = !r;
      if (missing) missingIds[c.id] = true;
      if (r) {
        var ln = nearestLine(r.startContainer, c.line);
        if (ln !== c.line) { c.line = ln; dirty = true; }
        if (hl) hl.add(r);
        placed.push({ c: c, range: r });
        top = r.getBoundingClientRect().top - crect.top + content.scrollTop;
      }
      var icon = document.createElement('div');
      icon.className = 'comment-icon' + (missing ? ' missing' : '');
      icon.style.top = top + 'px';
      icon.title = missing ? 'MISSING — was line ' + c.line + ': “' + c.text + '”' : 'Click to view comment';
      icon.dataset.id = c.id;
      icon.textContent = missing ? '⚠' : '💬'; // ⚠ / 💬
      icon.addEventListener('click', function () {
        if (popEditing) return;
        showPopup(c, icon.getBoundingClientRect(), { range: r });
      });
      gutter.appendChild(icon);
    });
    deleted.forEach(function (c) {
      var r = anchor(c), top = r ? r.getBoundingClientRect().top - crect.top + content.scrollTop : 0;
      var icon = document.createElement('div');
      icon.className = 'comment-icon deleted';
      icon.style.top = top + 'px';
      icon.title = 'Deleted — click to restore';
      icon.textContent = '♻';
      icon.addEventListener('click', function () { restore(c); });
      gutter.appendChild(icon);
    });
    if (hasHL) CSS.highlights.set('mdcomment', hl);
    if (dirty) sendAll();
  }

  function setPending(r) {
    if (!hasHL) return;
    var hl = new Highlight();
    if (r) hl.add(r);
    CSS.highlights.set('mdpending', hl);
  }

  // ---- floating menu ----------------------------------------------------------
  function hideMenu() { var m = document.getElementById('cmt-menu'); if (m) m.remove(); }
  document.addEventListener('mousedown', function (e) { if (!e.target.closest('#cmt-menu')) hideMenu(); });
  content.addEventListener('scroll', hideMenu);
  function showMenu(x, y, items) {
    hideMenu();
    var m = document.createElement('div');
    m.id = 'cmt-menu';
    items.forEach(function (it) {
      var b = document.createElement('button');
      b.textContent = it.label;
      b.addEventListener('click', function () { hideMenu(); it.run(); });
      m.appendChild(b);
    });
    document.body.appendChild(m);
    m.style.left = Math.min(x, window.innerWidth - m.offsetWidth - 8) + 'px';
    m.style.top = Math.min(y, window.innerHeight - m.offsetHeight - 8) + 'px';
  }

  // ---- minimal markdown for the note body ------------------------------------
  function esc(s) { return s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;'); }
  function inline(s) {
    return s
      .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')   // **bold**
      .replace(/\*([^*]+)\*/g, '<strong>$1</strong>')       // *bold*
      .replace(/_([^_]+)_/g, '<em>$1</em>')                 // _italic_
      .replace(/`([^`]+)`/g, '<code>$1</code>');            // `code`
  }
  function mdMini(src) {
    var html = '', inList = false;
    esc(src || '').split(/\r?\n/).forEach(function (ln) {
      if (/^---+\s*$/.test(ln)) { if (inList) { html += '</ul>'; inList = false; } html += '<hr>'; return; }
      var head = ln.match(/^(#{1,3})\s+(.*)$/);
      if (head) { if (inList) { html += '</ul>'; inList = false; } var n = head[1].length; html += '<h' + n + '>' + inline(head[2]) + '</h' + n + '>'; return; }
      var item = ln.match(/^\s*[-*]\s+(.*)$/);
      if (item) { if (!inList) { html += '<ul>'; inList = true; } html += '<li>' + inline(item[1]) + '</li>'; return; }
      if (inList) { html += '</ul>'; inList = false; }
      if (ln.trim() === '') return;
      html += '<p>' + inline(ln) + '</p>';
    });
    if (inList) html += '</ul>';
    return html || '<p class="cmt-empty">(empty)</p>';
  }

  // ---- dictation (host runs Windows speech; we just collect text) -------------
  // Vintage 1940s ribbon/broadcast mic, monochrome (inherits button colour).
  var MIC_SVG = '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round">'
    + '<rect x="7" y="1.5" width="10" height="14.5" rx="5"/>'
    + '<line x1="9.2" y1="6" x2="14.8" y2="6"/><line x1="9.2" y1="9" x2="14.8" y2="9"/><line x1="9.2" y1="12" x2="14.8" y2="12"/>'
    + '<line x1="12" y1="16" x2="12" y2="19"/><ellipse cx="12" cy="20.3" rx="4" ry="1.3"/></svg>';
  var TRASH_SVG = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">'
    + '<line x1="4" y1="6" x2="20" y2="6"/><path d="M7 6V4h10v2"/><path d="M6 6l1 14h10l1-14"/>'
    + '<line x1="10" y1="10" x2="10" y2="16"/><line x1="14" y1="10" x2="14" y2="16"/></svg>';
  var activeTa = null, micBtn = null, micOn = false;
  function stopDictation() { if (micOn) { micOn = false; vw.postMessage('dictate:stop'); } }
  window.__dictation = function (t) {           // called by host with recognized text
    if (!activeTa) return;
    var sep = activeTa.value && !/\s$/.test(activeTa.value) ? ' ' : '';
    activeTa.value += sep + t;
  };
  window.__dictationOff = function () { micOn = false; if (micBtn) micBtn.classList.remove('on'); };
  window.__dictationError = function (m) {
    micOn = false;
    if (micBtn) { micBtn.classList.remove('on'); micBtn.classList.add('err'); micBtn.title = 'Dictation unavailable: ' + m; }
  };

  // ---- popup (retro Mac window): view / edit a note --------------------------
  var popEl = null, popId = null, popEditing = false, hideTimer = null;
  function closePopup() {
    stopDictation(); activeTa = null; micBtn = null;
    if (popEl) popEl.remove(); popEl = null; popId = null; popEditing = false; setPending(null);
  }
  function scheduleHide() { if (popEditing) return; clearTimeout(hideTimer); hideTimer = setTimeout(closePopup, 300); }

  // opts: {edit, isNew, range}
  function showPopup(c, rect, opts) {
    opts = opts || {};
    closePopup();
    popId = c.id;
    popEl = document.createElement('div');
    popEl.className = 'cmt-pop';
    var bar = document.createElement('div'); bar.className = 'cmt-title';
    var close = document.createElement('button'); close.className = 'cmt-close'; close.title = 'Close';
    var ttl = document.createElement('span'); ttl.className = 'cmt-ttl'; ttl.textContent = opts.isNew ? 'New comment' : 'Comment';
    bar.appendChild(close); bar.appendChild(ttl);
    var body = document.createElement('div'); body.className = 'cmt-body';
    popEl.appendChild(bar); popEl.appendChild(body);
    document.body.appendChild(popEl);

    function place() {
      var r = rect || article.getBoundingClientRect();
      popEl.style.top = Math.max(8, Math.min(r.bottom + 8, window.innerHeight - popEl.offsetHeight - 12)) + 'px';
      popEl.style.left = Math.max(8, Math.min(r.left, window.innerWidth - popEl.offsetWidth - 12)) + 'px';
    }
    function view() {
      popEditing = false;
      stopDictation(); activeTa = null; micBtn = null;
      setPending(null);
      body.innerHTML = '<div class="cmt-md">' + mdMini(c.body) + '</div>' +
        '<div class="cmt-actions"><button class="cmt-del" title="Delete comment">' + TRASH_SVG + '</button><button class="cmt-edit">Edit</button></div>';
      body.querySelector('.cmt-edit').addEventListener('click', edit);
      body.querySelector('.cmt-del').addEventListener('click', function () { softDelete(c); });
      place();
    }
    function edit() {
      popEditing = true;
      setPending(opts.range || null);
      body.innerHTML = '';
      var ta = document.createElement('textarea');
      ta.className = 'cmt-ta';
      ta.value = c.body || '';
      ta.placeholder = 'Comment…  **bold**  *bold*  _italic_  `code`\n- bullet\n---';
      activeTa = ta;
      var row = document.createElement('div'); row.className = 'cmt-actions';
      micBtn = document.createElement('button'); micBtn.type = 'button'; micBtn.className = 'cmt-mic';
      micBtn.title = 'Dictate (speak your comment)'; micBtn.innerHTML = MIC_SVG;
      micOn = false;
      micBtn.addEventListener('click', function () {
        micOn = !micOn;
        micBtn.classList.toggle('on', micOn);
        micBtn.classList.remove('err');
        vw.postMessage(micOn ? 'dictate:start' : 'dictate:stop');
        ta.focus();
      });
      var save = document.createElement('button'); save.className = 'cmt-save'; save.textContent = 'Save';
      var cancel = document.createElement('button'); cancel.textContent = 'Cancel';
      row.appendChild(micBtn); row.appendChild(cancel); row.appendChild(save);
      body.appendChild(ta); body.appendChild(row);
      place(); ta.focus();
      ta.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') doCancel();
        if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) doSave();
      });
      save.addEventListener('click', doSave);
      cancel.addEventListener('click', doCancel);
      function doSave() {
        var v = ta.value.trim();
        if (!v) { if (opts.isNew) closePopup(); else view(); return; }
        c.body = v;
        if (opts.isNew) { comments.push(c); deleted = deleted.filter(function (x) { return x.line !== c.line; }); opts.isNew = false; }
        popEditing = false;
        refresh(); sendAll();
        view();
      }
      function doCancel() { if (opts.isNew) closePopup(); else view(); }
    }

    close.addEventListener('click', closePopup);
    popEl.addEventListener('mouseenter', function () { clearTimeout(hideTimer); });
    popEl.addEventListener('mouseleave', scheduleHide);
    if (opts.edit) edit(); else view();
  }

  // Hover a highlight -> show its note. (CSS highlights aren't hoverable, so hit-test rects.)
  content.addEventListener('mousemove', function (e) {
    if (popEditing) return;
    var hit = null;
    for (var i = 0; i < placed.length && !hit; i++) {
      var rects = placed[i].range.getClientRects();
      for (var k = 0; k < rects.length; k++) {
        var b = rects[k];
        if (e.clientX >= b.left && e.clientX <= b.right && e.clientY >= b.top && e.clientY <= b.bottom) { hit = placed[i]; break; }
      }
    }
    if (hit) {
      clearTimeout(hideTimer);
      if (popId !== hit.c.id) showPopup(hit.c, hit.range.getBoundingClientRect(), { range: hit.range });
    } else if (popEl) scheduleHide();
  });

  // ---- context menu wiring ----------------------------------------------------
  document.addEventListener('contextmenu', function (e) {
    var icon = e.target.closest ? e.target.closest('.comment-icon') : null;
    if (icon) {
      e.preventDefault();
      var id = icon.dataset.id;
      showMenu(e.clientX, e.clientY, [
        { label: 'Copy comment text', run: function () { vw.postMessage('copyone:' + id); } },
        { label: 'Copy all comments for this document', run: copyAll },
        { label: 'Delete comment', run: function () { remove(id); } },
        { label: 'Delete all comments', run: function () { comments = []; refresh(); sendAll(); } }
      ]);
      return;
    }
    var sel = window.getSelection();
    if (sel && !sel.isCollapsed && content.contains(sel.anchorNode)) {
      e.preventDefault();
      var range = sel.getRangeAt(0).cloneRange();
      var text = sel.toString();
      showMenu(e.clientX, e.clientY, [{
        label: 'Comment', run: function () {
          var c = { id: uid(), line: nearestLine(range.startContainer, 0), text: text, body: '' };
          showPopup(c, range.getBoundingClientRect(), { edit: true, isNew: true, range: range });
        }
      }]);
    }
    // otherwise: leave the native menu alone
  });

  refresh();
  // Re-anchor after layout changes (window resize, late Shiki/KaTeX/mermaid reflow).
  window.addEventListener('resize', refresh);
  setTimeout(refresh, 400);
})();
