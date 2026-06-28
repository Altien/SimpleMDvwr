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
  function sendAll() { vw.postMessage('comments:' + JSON.stringify(comments)); }
  function remove(id) { comments = comments.filter(function (c) { return c.id !== id; }); refresh(); sendAll(); }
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
  var gutter, missingIds = {};   // ids that couldn't be anchored this render
  function refresh() {
    var hl = hasHL ? new Highlight() : null;
    if (gutter) gutter.remove();
    gutter = document.createElement('div');
    gutter.id = 'comment-gutter';
    content.appendChild(gutter);
    var crect = content.getBoundingClientRect();
    var dirty = false;
    missingIds = {};
    comments.forEach(function (c) {
      var r = anchor(c), top = 0, missing = !r;
      if (missing) missingIds[c.id] = true;
      if (r) {
        var ln = nearestLine(r.startContainer, c.line);
        if (ln !== c.line) { c.line = ln; dirty = true; }
        if (hl) hl.add(r);
        top = r.getBoundingClientRect().top - crect.top + content.scrollTop;
      }
      var icon = document.createElement('div');
      icon.className = 'comment-icon' + (missing ? ' missing' : '');
      icon.style.top = top + 'px';
      icon.title = missing
        ? 'MISSING — was line ' + c.line + ': “' + c.text + '”\n\n' + c.body
        : c.body;
      icon.dataset.id = c.id;
      icon.textContent = missing ? '⚠' : '💬'; // ⚠ / 💬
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

  // ---- comment editor ---------------------------------------------------------
  function openEditor(range, text) {
    setPending(range);
    var box = document.createElement('div');
    box.id = 'cmt-box';
    var ta = document.createElement('textarea');
    ta.placeholder = 'Your comment…';
    var row = document.createElement('div');
    row.className = 'cmt-row';
    var save = document.createElement('button'); save.textContent = 'Save'; save.className = 'primary';
    var cancel = document.createElement('button'); cancel.textContent = 'Cancel';
    row.appendChild(cancel); row.appendChild(save);
    box.appendChild(ta); box.appendChild(row);
    document.body.appendChild(box);
    var rect = range.getBoundingClientRect();
    box.style.top = Math.min(rect.bottom + 6, window.innerHeight - box.offsetHeight - 10) + 'px';
    box.style.left = Math.min(rect.left, window.innerWidth - box.offsetWidth - 10) + 'px';
    ta.focus();
    function close() { box.remove(); setPending(null); }
    cancel.addEventListener('click', close);
    ta.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') close();
      if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) commit();
    });
    save.addEventListener('click', commit);
    function commit() {
      var body = ta.value.trim();
      if (!body) { close(); return; }
      comments.push({ id: uid(), line: nearestLine(range.startContainer, 0), text: text, body: body });
      close();
      refresh();
      sendAll();
    }
  }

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
      showMenu(e.clientX, e.clientY, [{ label: 'Comment', run: function () { openEditor(range, text); } }]);
    }
    // otherwise: leave the native menu alone
  });

  refresh();
  // Re-anchor after layout changes (window resize, late Shiki/KaTeX/mermaid reflow).
  window.addEventListener('resize', refresh);
  setTimeout(refresh, 400);
})();
