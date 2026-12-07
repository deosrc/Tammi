// The browser side of the DiffEditor component: a read-only Monaco diff editor.

import { editorOptions, followTheme, loadMonaco } from '../js/monaco.js';

// The narrowest a diff editor can be and still show two columns.
const sideBySideMinimum = 700;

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
 * @param {{ original: string, modified: string, sideBySide: boolean, ignoreTrimWhitespace: boolean,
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
    const textChanged = !shown || next.original !== shown.original || next.modified !== shown.modified;
    // Set first, as the models' option listeners read it.
    shown = next;
    if (textChanged) {
      const old = models;
      models = {
        original: monaco.editor.createModel(next.original, 'plaintext'),
        modified: monaco.editor.createModel(next.modified, 'plaintext'),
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
