// The browser side of the CodeEditor component: a Monaco editor that sends its text to .NET as it's edited.

import { editorOptions, followTheme, loadMonaco } from '../js/monaco.js';

/**
 * Creates an editor in an element, sized to fill it.
 * @param {HTMLElement} element The element to show the editor in.
 * @param {DotNet.DotNetObject} dotNet The component, which receives OnChange and OnSave.
 * @param {{ value: string, language: string, readOnly: boolean, wordWrap: boolean, ariaLabel: string }} options
 */
export async function create(element, dotNet, options) {
  const monaco = await loadMonaco();
  const stopFollowingTheme = followTheme(monaco);

  const editor = monaco.editor.create(element, {
    value: options.value,
    language: options.language,
    readOnly: options.readOnly,
    ariaLabel: options.ariaLabel,
    ...editorOptions,
    wordWrap: options.wordWrap ? 'on' : 'off',
    renderWhitespace: 'selection',
    tabSize: 4,
    insertSpaces: true,
  });

  // Text set from .NET isn't sent back.
  let settingValue = false;
  editor.onDidChangeModelContent(() => {
    if (!settingValue) {
      dotNet.invokeMethodAsync('OnChange', editor.getValue());
    }
  });
  editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyS, () => dotNet.invokeMethodAsync('OnSave'));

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
      stopFollowingTheme();
      editor.dispose();
    },
  };
}
