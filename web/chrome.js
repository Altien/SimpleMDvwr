// Sidebar chrome: Home button -> host, reveal current file.
(function () {
  var vw = window.chrome && window.chrome.webview;
  var home = document.getElementById('homeBtn');
  if (home && vw) home.addEventListener('click', function () { vw.postMessage('home'); });
  var theme = document.getElementById('themeBtn');
  if (theme && vw) theme.addEventListener('click', function () { vw.postMessage('theme:toggle'); });
  var cur = document.querySelector('a.file.current');
  if (cur) cur.scrollIntoView({ block: 'center' });

  // "Open with default app" buttons (binary/unknown files) -> host opens externally.
  document.querySelectorAll('button.open-external').forEach(function (b) {
    if (vw) b.addEventListener('click', function () { vw.postMessage('open:' + b.dataset.path); });
  });

  // HTML "View source" toggle: swap between the rendered iframe and the highlighted source.
  document.querySelectorAll('.view-source-btn').forEach(function (b) {
    b.addEventListener('click', function () {
      var box = b.closest('.htmlview');
      var frame = box.querySelector('.htmlframe');
      var source = box.querySelector('.htmlsource');
      var showSource = source.hasAttribute('hidden');
      source.toggleAttribute('hidden', !showSource);
      frame.toggleAttribute('hidden', showSource);
      b.textContent = showSource ? 'View rendered' : 'View source';
    });
  });
})();
