// Offline Shiki bundle. Fine-grained: only the curated languages + two GitHub themes,
// using the pure-JS regex engine so there's no oniguruma .wasm to ship.
// Exposes window.SimpleShiki.highlight() which upgrades every <pre><code> on the page.
import { createHighlighterCore } from 'shiki/core';
import { createJavaScriptRegexEngine } from 'shiki/engine/javascript';

import githubLight from 'shiki/themes/github-light.mjs';
import githubDark from 'shiki/themes/github-dark.mjs';

import javascript from 'shiki/langs/javascript.mjs';
import typescript from 'shiki/langs/typescript.mjs';
import jsx from 'shiki/langs/jsx.mjs';
import tsx from 'shiki/langs/tsx.mjs';
import json from 'shiki/langs/json.mjs';
import python from 'shiki/langs/python.mjs';
import csharp from 'shiki/langs/csharp.mjs';
import html from 'shiki/langs/html.mjs';
import css from 'shiki/langs/css.mjs';
import scss from 'shiki/langs/scss.mjs';
import markdown from 'shiki/langs/markdown.mjs';
import bash from 'shiki/langs/bash.mjs';
import powershell from 'shiki/langs/powershell.mjs';
import yaml from 'shiki/langs/yaml.mjs';
import xml from 'shiki/langs/xml.mjs';
import sql from 'shiki/langs/sql.mjs';
import go from 'shiki/langs/go.mjs';
import rust from 'shiki/langs/rust.mjs';
import java from 'shiki/langs/java.mjs';
import c from 'shiki/langs/c.mjs';
import cpp from 'shiki/langs/cpp.mjs';
import ruby from 'shiki/langs/ruby.mjs';
import php from 'shiki/langs/php.mjs';
import toml from 'shiki/langs/toml.mjs';
import diff from 'shiki/langs/diff.mjs';
import docker from 'shiki/langs/docker.mjs';
import ini from 'shiki/langs/ini.mjs';
import kotlin from 'shiki/langs/kotlin.mjs';
import swift from 'shiki/langs/swift.mjs';

const langs = [
  javascript, typescript, jsx, tsx, json, python, csharp, html, css, scss,
  markdown, bash, powershell, yaml, xml, sql, go, rust, java, c, cpp, ruby,
  php, toml, diff, docker, ini, kotlin, swift,
];

const highlighterPromise = createHighlighterCore({
  themes: [githubLight, githubDark],
  langs,
  engine: createJavaScriptRegexEngine(),
});

function langOf(code) {
  const cls = [...code.classList].find((c) => c.startsWith('language-'));
  return cls ? cls.slice('language-'.length) : 'text';
}

window.SimpleShiki = {
  highlight: async function () {
    const h = await highlighterPromise;
    const loaded = new Set(h.getLoadedLanguages());
    const theme = document.documentElement.dataset.theme === 'dark' ? 'github-dark' : 'github-light';
    document.querySelectorAll('pre > code').forEach((code) => {
      let lang = langOf(code);
      if (!loaded.has(lang)) lang = 'text';
      try {
        const out = h.codeToHtml(code.textContent, { lang, theme });
        const tmp = document.createElement('div');
        tmp.innerHTML = out;
        code.parentElement.replaceWith(tmp.firstElementChild);
      } catch (e) { /* leave the plain <pre> as-is */ }
    });
  },
};

if (document.readyState === 'loading')
  document.addEventListener('DOMContentLoaded', () => window.SimpleShiki.highlight());
else
  window.SimpleShiki.highlight();
