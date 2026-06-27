// Offline mermaid bundle. Renders every <pre class="mermaid"> on the page.
import mermaid from 'mermaid';

const dark = document.documentElement.dataset.theme === 'dark';
mermaid.initialize({ startOnLoad: false, theme: dark ? 'dark' : 'default' });

window.SimpleMermaid = { run: () => mermaid.run({ querySelector: '.mermaid' }) };

if (document.readyState === 'loading')
  document.addEventListener('DOMContentLoaded', () => window.SimpleMermaid.run());
else
  window.SimpleMermaid.run();
