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
  // crypto.randomUUID needs a secure context, which NavigateToString pages aren't.
  function uid() { return 'c' + Date.now().toString(36) + Math.random().toString(36).slice(2, 8); }

  // ---- text -> Range location -------------------------------------------------
  function textNodes(root) {
    var w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, null), out = [], n;
    while ((n = w.nextNode())) out.push(n);
    return out;
  }
  // First Range inside `root` whose concatenated text contains `text` (spans inline tags).
  function findRange(root, text) {
    if (!text) return null;
    var nodes = textNodes(root), full = '', map = [];
    for (var i = 0; i < nodes.length; i++) { map.push({ node: nodes[i], at: full.length }); full += nodes[i].nodeValue; }
    var idx = full.indexOf(text);
    if (idx < 0) return null;
    var a = locate(map, idx), b = locate(map, idx + text.length);
    if (!a || !b) return null;
    var r = document.createRange();
    r.setStart(a.node, a.offset); r.setEnd(b.node, b.offset);
    return r;
  }
  function locate(map, pos) {
    for (var i = map.length - 1; i >= 0; i--)
      if (pos >= map[i].at) return { node: map[i].node, offset: pos - map[i].at };
    return null;
  }
  // Prefer the block at the saved line, else search the whole article.
  function anchor(c) {
    var block = article.querySelector('[data-line="' + c.line + '"]');
    return (block && findRange(block, c.text)) || findRange(article, c.text);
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
  var gutter;
  function refresh() {
    var hl = hasHL ? new Highlight() : null;
    if (gutter) gutter.remove();
    gutter = document.createElement('div');
    gutter.id = 'comment-gutter';
    content.appendChild(gutter);
    var crect = content.getBoundingClientRect();
    var dirty = false;
    comments.forEach(function (c) {
      var r = anchor(c), top = 0;
      if (r) {
        var ln = nearestLine(r.startContainer, c.line);
        if (ln !== c.line) { c.line = ln; dirty = true; }
        if (hl) hl.add(r);
        top = r.getBoundingClientRect().top - crect.top + content.scrollTop;
      }
      var icon = document.createElement('div');
      icon.className = 'comment-icon' + (r ? '' : ' orphan');
      icon.style.top = top + 'px';
      icon.title = c.body;
      icon.dataset.id = c.id;
      icon.textContent = '💬'; // 💬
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
        { label: 'Copy all comments for this document', run: function () { vw.postMessage('copyall'); } }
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
