// The browser side of the DiffEditor component: a read-only Monaco diff editor.

import { editorOptions, followTheme, loadMonaco } from '../js/monaco.js';

// The narrowest a diff editor can be and still show two columns.
const sideBySideMinimum = 700;

// File extensions Monaco doesn't know that are written in a language it does.
const extraLanguages = {
  '.fsproj': 'xml',
  '.jsonc': 'json',
  '.razor': 'razor',
  '.slnx': 'xml',
  '.vbproj': 'xml',
};

// Models are named so that Monaco can tell their language from the file's name. Each name is only used once.
let modelCount = 0;

function createModel(monaco, text, path) {
  const extension = path.slice(path.lastIndexOf('.')).toLowerCase();
  const uri = monaco.Uri.from({ scheme: 'tammi-diff', path: `/${++modelCount}/${path}` });
  // Without a language, Monaco chooses one from the name or the first line, or else plain text.
  return monaco.editor.createModel(text, extraLanguages[extension], uri);
}

function viewOptions(options) {
  return {
    renderSideBySide: options.sideBySide,
    ignoreTrimWhitespace: options.ignoreTrimWhitespace,
    hideUnchangedRegions: { enabled: true, contextLineCount: options.contextLines },
  };
}

/**
 * Creates a diff editor in an element, sized to fill it.
 * @param {HTMLElement} element The element to show the editor in.
 * @param {{ path: string, original: string, modified: string, sideBySide: boolean, ignoreTrimWhitespace: boolean,
 *   tabSize: number, contextLines: number }} options
 */
export async function create(element, options) {
  const monaco = await loadMonaco();
  const stopFollowingTheme = followTheme(monaco);

  const editor = monaco.editor.createDiffEditor(element, {
    ...editorOptions,
    ...viewOptions(options),
    readOnly: true,
    domReadOnly: true,
    originalEditable: false,
    renderMarginRevertIcon: false,
    renderGutterMenu: false,
    useInlineViewWhenSpaceIsLimited: true,
    renderSideBySideInlineBreakpoint: sideBySideMinimum,
    originalAriaLabel: 'Old version',
    modifiedAriaLabel: 'New version',
  });

  let models;
  let shown;

  // New texts get new models, so nothing of the last file's scrolling or revealed lines carries over.
  function show(next) {
    const textChanged = !shown || next.path !== shown.path
      || next.original !== shown.original || next.modified !== shown.modified;
    // Set first, as the models' option listeners read it.
    shown = next;
    if (textChanged) {
      const old = models;
      models = {
        original: createModel(monaco, next.original, next.path),
        modified: createModel(monaco, next.modified, next.path),
      };
      // Monaco puts every model back to its default tab width when another editor is created.
      for (const model of [models.original, models.modified]) {
        model.onDidChangeOptions(() => model.updateOptions({ tabSize: shown.tabSize }));
      }

      editor.setModel(models);
      old?.original.dispose();
      old?.modified.dispose();
    }

    models.original.updateOptions({ tabSize: next.tabSize });
    models.modified.updateOptions({ tabSize: next.tabSize });
    editor.updateOptions(viewOptions(next));
  }

  show(options);

  return {
    update: show,
    dispose() {
      stopFollowingTheme();
      editor.dispose();
      models.original.dispose();
      models.modified.dispose();
    },
  };
}
