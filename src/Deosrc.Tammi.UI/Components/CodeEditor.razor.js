// The browser side of the CodeEditor component: a Monaco editor that sends its text to .NET as it's edited.
// Monaco is the package's AMD build (see lib/monaco/README.md), loaded once with its own loader.

const base = new URL('../lib/monaco/vs', import.meta.url).href;
let loading;

function loadMonaco() {
  loading ??= new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = `${base}/loader.js`;
    script.onerror = () => reject(new Error('The Monaco Editor could not be loaded.'));
    script.onload = () => {
      window.require.config({ paths: { vs: base } });
      window.require(['vs/editor/editor.main'], () => resolve(window.monaco), reject);
    };
    document.head.appendChild(script);
  });
  return loading;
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
 * Creates an editor in an element, sized to fill it.
 * @param {HTMLElement} element The element to show the editor in.
 * @param {DotNet.DotNetObject} dotNet The component, which receives OnChange and OnSave.
 * @param {{ value: string, language: string, readOnly: boolean, ariaLabel: string }} options
 */
export async function create(element, dotNet, options) {
  const monaco = await loadMonaco();
  applyTheme(monaco);

  const editor = monaco.editor.create(element, {
    value: options.value,
    language: options.language,
    readOnly: options.readOnly,
    ariaLabel: options.ariaLabel,
    automaticLayout: true,
    fontFamily: '"Cascadia Mono", Consolas, "DejaVu Sans Mono", "Liberation Mono", "Ubuntu Mono", monospace',
    fontSize: 14,
    minimap: { enabled: false },
    scrollBeyondLastLine: false,
    renderWhitespace: 'selection',
    tabSize: 4,
    insertSpaces: true,
    // A clicked link would open in the web view, away from Tammi.
    links: false,
  });

  // Text set from .NET isn't sent back.
  let settingValue = false;
  editor.onDidChangeModelContent(() => {
    if (!settingValue) {
      dotNet.invokeMethodAsync('OnChange', editor.getValue());
    }
  });
  editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => dotNet.invokeMethodAsync('OnSave'));

  // Follows the app's theme as it changes.
  const onThemeChanged = () => applyTheme(monaco);
  const observer = new MutationObserver(onThemeChanged);
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
  darkQuery.addEventListener('change', onThemeChanged);

  return {
    setValue(value) {
      if (editor.getValue() === value) {
        return;
      }

      settingValue = true;
      try {
        // An edit, rather than setValue, so the user can undo it.
        editor.executeEdits('tammi', [{ range: editor.getModel().getFullModelRange(), text: value }]);
        editor.pushUndoStop();
      } finally {
        settingValue = false;
      }
    },
    setReadOnly(readOnly) {
      editor.updateOptions({ readOnly });
    },
    focus() {
      editor.focus();
    },
    dispose() {
      observer.disconnect();
      darkQuery.removeEventListener('change', onThemeChanged);
      editor.dispose();
    },
  };
}
