// What the Monaco components share. Monaco is the package's AMD build (see lib/monaco/README.md), loaded once with its
// own loader.

const base = new URL('../lib/monaco/vs', import.meta.url).href;
let loading;

export function loadMonaco() {
  loading ??= new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = `${base}/loader.js`;
    script.onerror = () => reject(new Error('The Monaco Editor could not be loaded.'));
    script.onload = () => {
      window.require.config({ paths: { vs: base } });
      window.require(['vs/editor/editor.main'], () => {
        highlightOnly(window.monaco);
        resolve(window.monaco);
      }, reject);
    };
    document.head.appendChild(script);
  });
  return loading;
}

// For these languages Monaco also checks the code and offers help with writing it, using web workers that aren't
// shipped. Tammi only wants their highlighting: a diff mustn't underline what looks wrong in half a project. JSON's
// highlighting is one of those features, so it's the one left on.
function highlightOnly(monaco) {
  const { css, html, json, typescript } = monaco;
  for (const defaults of [
    css.cssDefaults, css.lessDefaults, css.scssDefaults,
    html.handlebarDefaults, html.htmlDefaults, html.razorDefaults,
    typescript.javascriptDefaults, typescript.typescriptDefaults,
  ]) {
    defaults.setModeConfiguration({});
  }

  json.jsonDefaults.setModeConfiguration({ tokens: true });
}

// The app's theme, as ThemeSynchroniser sets it on the root element, or the system's when it's left to the browser.
const darkQuery = window.matchMedia('(prefers-color-scheme: dark)');
function isDark() {
  const theme = document.documentElement.dataset.theme;
  return theme ? theme === 'dark' : darkQuery.matches;
}

// Monaco's light and dark themes, on the app's background so the editor sits in the page. Monaco only reads hex colours.
function applyTheme(monaco) {
  const dark = isDark();
  const background = getComputedStyle(document.documentElement).getPropertyValue('--colorNeutralBackground1').trim();
  monaco.editor.defineTheme('tammi', {
    base: dark ? 'vs-dark' : 'vs',
    inherit: true,
    rules: [],
    colors: /^#[0-9a-f]{6}$/i.test(background) ? { 'editor.background': background } : {},
  });
  monaco.editor.setTheme('tammi');
}

/**
 * Applies the app's theme to Monaco and follows it as it changes.
 * @returns {() => void} Stops following it.
 */
export function followTheme(monaco) {
  const onThemeChanged = () => applyTheme(monaco);
  onThemeChanged();
  const observer = new MutationObserver(onThemeChanged);
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
  darkQuery.addEventListener('change', onThemeChanged);
  return () => {
    observer.disconnect();
    darkQuery.removeEventListener('change', onThemeChanged);
  };
}

// The options every Monaco editor in Tammi has.
export const editorOptions = {
  automaticLayout: true,
  fontFamily: '"Cascadia Mono", Consolas, "DejaVu Sans Mono", "Liberation Mono", "Ubuntu Mono", monospace',
  fontSize: 14,
  minimap: { enabled: false },
  scrollBeyondLastLine: false,
  // A clicked link would open in the web view, away from Tammi.
  links: false,
};
