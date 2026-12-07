# Monaco Editor

The editor used by the `CodeEditor` component (e.g. for git hooks) and the `DiffEditor` component (for file diffs),
loaded by `wwwroot/js/monaco.js`, and copied from the
[`monaco-editor`](https://www.npmjs.com/package/monaco-editor) npm package, version 0.58.0.

Only the files the editor loads for a shell script are copied from the package's `min/vs` folder, keeping their paths,
so the repository doesn't carry every language and its workers (`min/vs` is 18 MB, these files 5.3 MB):

| Files | What they are |
|-------|---------------|
| `loader.js`, `nls.messages-loader.js` | The AMD loader, and its plugin for (English) messages |
| `editor/editor.main.js`, `editor/editor.main.css`, `editor-*.js`, `index-*.js`, `toggleHighContrast-*.js` | The editor |
| `assets/editor.worker-*.js`, `assets/editorWebWorkerMain-*.js` | The editor's web worker |
| `basic-languages/monaco.contribution.js`, `shell-*.js` | The registry of basic languages, and the shell language |
| `monaco.contribution-*.js`, `css.worker-*.js`, `html.worker-*.js`, `json.worker-*.js`, `ts.worker-*.js` | The CSS, HTML, JSON and TypeScript languages' registrations, which `editor.main.js` loads. Their language services and workers only load for a file in one of those languages, so they're left out. |

The editor is the package's AMD build, loaded with its own loader, because the ESM build needs a bundler. To find the
files for a new version, serve the whole `min/vs` folder over HTTP with a page that creates an editor and a diff
editor (as `CodeEditor.razor.js` and `DiffEditor.razor.js` do), log the requests (e.g. `python3 -m http.server`), and copy the files requested, plus the
`editorWebWorkerMain-*.js` asset. Check the result loads without a 404.

Monaco is MIT licensed by Microsoft (see `LICENSE`). It bundles DOMPurify and marked, which are listed on the About
page with their own licenses. Update `Licenses/monaco-editor.txt` (the package's `LICENSE` and `ThirdPartyNotices.txt`)
with the files.
