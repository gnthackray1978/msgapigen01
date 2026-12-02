// Run from MSGAPI: node Mayflower.Tests/DuplicatePreviewUiChecks.cjs
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const website = path.resolve(__dirname, '../../MayflowerMewsings');
const webRequire = Module.createRequire(path.join(website, 'package.json'));
const { JSDOM } = webRequire('jsdom');
const dom = new JSDOM('<!doctype html><html><head></head><body><div id="root"></div></body></html>', { url: 'http://localhost:1234/controlpanel' });
for (const name of ['window', 'document', 'navigator', 'HTMLElement', 'Element', 'Node', 'DocumentFragment']) global[name] = dom.window[name];
global.getComputedStyle = dom.window.getComputedStyle.bind(dom.window);
global.IS_REACT_ACT_ENVIRONMENT = true;
Object.defineProperty(window, 'crypto', { value: { randomUUID: require('node:crypto').randomUUID } });
const React = webRequire('react');
const { createRoot } = webRequire('react-dom/client');
const { act } = React;
const source = path.join(website, 'src/pages/controlpanel/DuplicateSuggestions.jsx');
const component = new Module(source, module);
component.filename = source;
component.paths = Module._nodeModulePaths(path.dirname(source));
component._compile(webRequire('@swc/core').transformSync(fs.readFileSync(source, 'utf8'), {
  jsc: { target: 'es2020', parser: { syntax: 'ecmascript', jsx: true }, transform: { react: { runtime: 'classic' } } },
  module: { type: 'commonjs' }
}).code, source);
const Suggestions = component.exports.default;
const connection = { connected: true, connectionId: 'connection-version' };
const text = () => document.body.textContent;
const button = label => [...document.querySelectorAll('button')].find(element => element.textContent === label);
async function click(label) { const element = button(label); assert.ok(element); await act(async () => { element.click(); await new Promise(resolve => setTimeout(resolve, 0)); }); }
async function enterFile(value) {
  await act(async () => {
    const input = document.querySelector('input');
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

(async () => {
  const root = createRoot(document.getElementById('root'));
  const calls = [];
  let failures = 1;
  let reportType = 'sample';
  let importFailures = 1;
  let staleImport = false;
  let emptyReport = false;
  let importedCallbacks = 0;
  const request = async (route, options) => {
    const body = JSON.parse(options.body); calls.push({ route, body });
    if (route === '/duplicates/results') {
      if (failures-- > 0) throw new Error('Temporary network interruption');
      return { id: 'sample-file', url: 'https://drive.google.com/file/d/sample-file/view' };
    }
    if (route === '/duplicates/import') {
      if (staleImport) throw Object.assign(new Error('CSV changed. Preview again.'), { status: 409 });
      if (importFailures-- > 0) throw new Error('Import response interrupted');
      return { previousEntries: 12, importedEntries: 2, groups: 1, alreadyApplied: false };
    }
    assert.equal(route, '/duplicates/preview');
    return { fileId: body.fileId, readOnly: true, reportType, existingEntries: reportType === 'complete' ? 12 : null,
      importToken: reportType === 'complete' ? 'preview-token' : null, personCount: emptyReport ? 0 : 2,
      groups: emptyReport ? [] : [{ groupId: 'match-1', people: [
      { id: 11, firstName: 'Anne', surname: 'Example', origin: 'Tree A', yearStart: 1850, yearEnd: 1850, location: 'Lincoln' },
      { id: 12, firstName: 'Anne', surname: 'Example', origin: 'Tree B', yearStart: 1850, yearEnd: 1850, location: 'Lincoln' }
    ] }] };
  };
  const render = async value => act(async () => { root.render(React.createElement(Suggestions,
    { connection: value, request, onImported: () => { importedCallbacks++; } })); await new Promise(resolve => setTimeout(resolve, 0)); });
  await render(connection);
  assert.equal(document.querySelector('input').value, '1LAgwCt4ogxhyE31fJrC9plMayyrCyp8_');
  assert.equal(button('Preview duplicate CSV').disabled, false);
  await click('Create results CSV');
  assert.match(text(), /Temporary network interruption/);
  await click('Create results CSV');
  assert.equal(calls[0].body.requestId, calls[1].body.requestId);
  assert.equal(calls[1].body.connectionId, 'connection-version');
  assert.equal(document.querySelector('input').value, 'sample-file');
  assert.ok(document.querySelector('a[href="https://drive.google.com/file/d/sample-file/view"]'));
  await enterFile('https://drive.google.com/file/d/pasted-file/view?usp=drivesdk');
  await click('Preview duplicate CSV');
  assert.deepEqual(calls[2].body, { fileId: 'pasted-file', connectionId: 'connection-version' });
  assert.match(text(), /Previewed 1 match group \(2 person records\)/);
  assert.match(text(), /Tree A/); assert.match(text(), /Tree B/);
  assert.equal(document.querySelectorAll('tbody tr').length, 2);
  assert.equal(button('Replace duplicate list'), undefined);
  await render({ ...connection, connectionId: 'new-version' });
  assert.doesNotMatch(text(), /Previewed/);
  reportType = 'complete';
  await click('Preview duplicate CSV');
  assert.equal(calls.at(-1).body.connectionId, 'new-version');
  assert.match(text(), /replace your 12 existing duplicate entries with 2 entries/);
  assert.ok(button('Replace duplicate list'));
  if (process.env.DUPLICATE_UI_PREVIEW) {
    const css = [...document.styleSheets].map(sheet => [...sheet.cssRules].map(rule => rule.cssText).join('\n')).join('\n');
    const style = document.createElement('style');
    style.textContent = css + '\nbody { font-family: Arial, sans-serif; margin: 24px; }';
    document.head.appendChild(style);
    fs.writeFileSync(process.env.DUPLICATE_UI_PREVIEW, dom.serialize());
  }
  await click('Replace duplicate list');
  assert.match(text(), /Import response interrupted/);
  const firstImport = calls.at(-1).body;
  await click('Replace duplicate list');
  assert.deepEqual(calls.at(-1).body, firstImport);
  assert.deepEqual(firstImport, { fileId: 'pasted-file', connectionId: 'new-version', previewToken: 'preview-token' });
  assert.equal(importedCallbacks, 1);
  assert.equal(button('Replace duplicate list'), undefined);
  assert.match(text(), /Duplicate list replaced: 2 person entries in 1 match group\./);
  await click('Preview duplicate CSV');
  staleImport = true;
  await click('Replace duplicate list');
  assert.match(text(), /CSV changed/);
  assert.doesNotMatch(text(), /Previewed/);
  assert.equal(button('Replace duplicate list'), undefined);
  const beforeInvalid = calls.length;
  await enterFile('https://untrusted.example/file');
  assert.doesNotMatch(text(), /Previewed/);
  await click('Preview duplicate CSV');
  assert.equal(calls.length, beforeInvalid);
  assert.match(text(), /Enter a Google Drive CSV link or file ID/);
  emptyReport = true;
  await enterFile('empty-file');
  await click('Preview duplicate CSV');
  assert.match(text(), /contains no matches/);
  assert.match(text(), /clear your 12 existing duplicate entries/);
  await act(async () => root.unmount());
  console.log('Duplicate import UI checks passed: result creation, sample-only preview, complete replacement counts, token-bound retry, stale data, empty report and refresh callback.');
  dom.window.close();
})().catch(error => { console.error(error); process.exitCode = 1; dom.window.close(); });
