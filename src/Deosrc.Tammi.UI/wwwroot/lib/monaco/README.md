# Monaco Editor

The editor used by the `CodeEditor` component (e.g. for git hooks) and the `DiffEditor` component (for file diffs),
loaded by `wwwroot/js/monaco.js`, and copied from the
[`monaco-editor`](https://www.npmjs.com/package/monaco-editor) npm package, version 0.58.0.

Only the files the editors load are copied from the package's `min/vs` folder, keeping their paths, so the repository
doesn't carry the language services' workers (`min/vs` is 18 MB, these files 5.9 MB):

| Files | What they are |
|-------|---------------|
| `loader.js`, `nls.messages-loader.js` | The AMD loader, and its plugin for (English) messages |
| `editor/editor.main.js`, `editor/editor.main.css`, `editor-*.js`, `index-*.js`, `toggleHighContrast-*.js` | The editor |
| `assets/editor.worker-*.js`, `assets/editorWebWorkerMain-*.js` | The editor's web worker, which also compares the texts of a diff |
| `basic-languages/monaco.contribution.js`, and a `<language>-*.js` for each | The registry of basic languages, and their highlighting |
| `monaco.contribution-*.js`, `*Mode-*.js`, `lspLanguageFeatures-*.js`, `workers-*.js`, `*.worker-*.js` | The CSS, HTML, JSON and TypeScript languages (JavaScript, Less, SCSS, Razor and Handlebars use them too). JSON's highlighting is here |

Those four languages' services check code and offer help with writing it, in web workers under `assets/` that are left
out. `wwwroot/js/monaco.js` turns the services off, apart from JSON's highlighting, so the workers are never asked for.

The editor is the package's AMD build, loaded with its own loader, because the ESM build needs a bundler. To find the
files for a new version, serve the whole `min/vs` folder over HTTP with a page that creates an editor, and a diff
editor for a file of every language `monaco.languages.getLanguages()` lists (as `CodeEditor.razor.js` and
`DiffEditor.razor.js` do), log the requests (e.g. `python3 -m http.server`), and copy the files requested, plus the
`editorWebWorkerMain-*.js` asset. Check the result loads without a 404.

Monaco is MIT licensed by Microsoft (see `LICENSE`). It bundles DOMPurify, jsonc-parser, marked and
vscode-languageserver-types, which are listed on the About page with their own licenses. Update `Licenses/monaco-editor.txt` (the package's `LICENSE` and `ThirdPartyNotices.txt`)
with the files.
