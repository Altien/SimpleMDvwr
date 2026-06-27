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
})();
