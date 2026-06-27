// Sidebar chrome: Home button -> host, reveal current file.
(function () {
  var vw = window.chrome && window.chrome.webview;
  var home = document.getElementById('homeBtn');
  if (home && vw) home.addEventListener('click', function () { vw.postMessage('home'); });
  var cur = document.querySelector('a.file.current');
  if (cur) cur.scrollIntoView({ block: 'center' });
})();
